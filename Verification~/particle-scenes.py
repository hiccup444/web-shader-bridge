import argparse
from hashlib import sha256
import json
from pathlib import Path
import re
import shutil
import subprocess
import tarfile

from PIL import Image, ImageChops


parser = argparse.ArgumentParser(description="Measure legacy particle alpha, fog and lighting in a WebGL 2 scene.")
parser.add_argument("--editor", required=True, type=Path)
parser.add_argument("--project", required=True, type=Path, help="An empty project directory.")
parser.add_argument("--pipeline", required=True, choices=["builtin", "urp"])
parser.add_argument("--package", type=Path, help="Release tarball for the URP replacement run.")
args = parser.parse_args()
urp = args.pipeline == "urp"
if urp != bool(args.package):
    parser.error("Pass --package only for the URP project.")
project = args.project.resolve()
fixtures = Path(__file__).resolve().parent
if project.exists() and any(project.iterdir()):
    parser.error("Use an empty project directory for each pipeline.")


def write(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def run(*command):
    subprocess.run(command, cwd=project, check=True, timeout=3600,
                   creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def check_scene(samples, urp):
    def require(condition, case):
        if not condition:
            raise ValueError(f"{case}: {samples}")

    require(max(samples["clear"][:3]) <= 2 and abs(samples["clear"][3] - 64) <= 2, "clear target")
    for label in ("legacy", "mobile"):
        def at(case):
            return samples[label + "." + case]
        air, near, far = at("clearAir"), at("nearFog"), at("farFog")
        require(air[0] > 40 and air[0] > air[1] + 30, label + " emissive visibility")
        expected_alpha = 160 if urp else 64 if label == "legacy" else 96
        require(abs(air[3] - expected_alpha) <= 3, label + " destination alpha")
        require(max(abs(a - b) for a, b in zip(air, near)) <= 5, label + " near fog")
        require(far[1] > near[1] + 35 and far[0] < near[0] - 30, label + " green fog")
        dark, coarse, dense = at("unlit")[0], at("coarse")[0], at("dense")[0]
        require(dense - dark > 30, label + " tessellated lighting control")
        if urp:
            require(coarse - dark > 30 and abs(dense - coarse) <= 6, label + " per-pixel light")
        else:
            require(abs(coarse - dark) <= 6, label + " per-vertex light")
    if urp:
        for label in ("legacy", "mobile"):
            for case in cases:
                actual, reference = samples[label + "." + case], samples["reference." + case]
                require(max(abs(a - b) for a, b in zip(actual, reference)) <= 4, label + "." + case)


settings = project / "ProjectSettings"
settings.mkdir(parents=True)
(settings / "ProjectVersion.txt").write_text("m_EditorVersion: 6000.0.65f1\n")
scripts = project / "Assets/Probe"
shutil.copytree(fixtures / "ParticleScenes~", scripts)
packages = project / "Packages"
packages.mkdir()
deps = {"com.unity.modules.particlesystem": "1.0.0", "com.unity.modules.imageconversion": "1.0.0",
        "com.unity.modules.physics": "1.0.0"}
refs = ["ParticleScenePlayer"]
editor_asm = {"name": "Fieldwork.WebShaderBridge.Verification", "includePlatforms": ["Editor"], "references": refs}
report = {"pipeline": args.pipeline, "editor": "6000.0.65f1", "browsers": {}}
if urp:
    archive = args.package.resolve()
    with tarfile.open(archive) as tar:
        manifest = json.load(tar.extractfile("package/package.json"))
    deps[manifest["name"]] = "file:" + archive.name
    deps["com.unity.render-pipelines.universal"] = "17.0.4"
    shutil.copyfile(archive, packages / archive.name)
    refs.extend(["Fieldwork.WebShaderBridge", "Fieldwork.WebShaderBridge.Editor",
                 "Unity.RenderPipelines.Core.Runtime", "Unity.RenderPipelines.Universal.Runtime"])
    editor_asm["versionDefines"] = [{"name": "com.unity.render-pipelines.universal", "expression": "17.0.4",
                                      "define": "PARTICLE_SCENE_URP"}]
    report.update(package_version=manifest["version"], package_sha256=digest(archive), urp="17.0.4")
write(packages / "manifest.json", {"dependencies": deps})
write(scripts / "Player.asmdef", {"name": "ParticleScenePlayer"})
write(scripts / "Editor/Editor.asmdef", editor_asm)
run(args.editor.resolve(), "-batchmode", "-quit", "-projectPath", project, "-buildTarget", "WebGL",
    "-logFile", project / "build.log", "-executeMethod", "Fieldwork.WebShaderBridge.Verification.ParticleSceneBuild.Web")
lock = json.loads((packages / "packages-lock.json").read_bytes())["dependencies"]
if urp:
    resolved = lock[manifest["name"]]
    if (resolved["source"] != "local-tarball" or resolved["version"] != "file:" + archive.name
            or lock["com.unity.render-pipelines.universal"]["version"] != "17.0.4"
            or digest(packages / archive.name) != report["package_sha256"]):
        raise ValueError("Unexpected package resolution.")
elif "com.unity.render-pipelines.universal" in lock or "com.fieldwork.web-shader-bridge" in lock:
    raise ValueError("The Built-in control needs to use the original shaders without the bridge.")

cases = ["clearAir", "nearFog", "farFog", "unlit", "coarse", "dense"]
materials = ["legacy", "mobile"] + (["reference"] if urp else [])
labels = ["clear"] + [material + "." + case for material in materials for case in cases]
failures = []
for browser, runner, log, extra in [
        ("chrome", "smoke.mjs", "browser.log", ["PASS", "--frames"]),
        ("firefox", "firefox.mjs", "firefox.log", [])]:
    run("node", fixtures / "Browser~" / runner, project, "PARTICLE_CAPTURE", *extra)
    lines = (project / log).read_text(encoding="utf-8", errors="replace").splitlines()
    if not any(line.startswith("Initialize engine version: 6000.0.65f1 (") for line in lines):
        raise ValueError("Expected a Unity 6000.0.65f1 player in " + log)
    expected = "UniversalRenderPipeline" if urp else "BuiltIn"
    if lines.count(f"PARTICLE_CAPTURE PASS OpenGLES3 {expected} frames={len(labels)}") != 1:
        raise ValueError("Missing pipeline or frame receipt in " + log)
    samples = {}
    for line in lines:
        match = re.fullmatch(r"PARTICLE_SCENE (\d+) ([\w.]+) (\d+) (\d+) (\d+) (\d+)", line)
        if not match:
            continue
        index, label, *rgba = match.groups()
        if int(index) != len(samples) or labels[int(index)] != label:
            raise ValueError(line)
        samples[label] = list(map(int, rgba))
    if list(samples) != labels:
        raise ValueError("Incomplete scene observations in " + log)
    if browser == "chrome":
        frames = {}
        for i, label in enumerate(labels):
            with Image.open(project / f"frame-{i}.png") as png:
                if png.mode != "RGBA" or png.size != (64, 64):
                    raise ValueError(f"Missing RGBA capture for {label}")
                frames[label] = png.copy()
                if list(png.getpixel((32, 31))) != samples[label]:
                    raise ValueError("Center sample differs from the player: " + label)
        if urp:
            for case in cases:
                for material in ("legacy", "mobile"):
                    diff = ImageChops.difference(frames[material + "." + case], frames["reference." + case])
                    if max(channel[1] for channel in diff.getextrema()) > 4:
                        failures.append("Chrome RGBA reference differs: " + material + "." + case)
    report["browsers"][browser] = {"center_rgba": samples, "log_sha256": digest(project / log)}
    try:
        check_scene(samples, urp)
    except ValueError as error:
        failures.append(f"{browser}: {error}")
report["failures"] = failures
write(project / "particle-scenes.json", report)
if failures:
    raise ValueError("\n".join(failures))
