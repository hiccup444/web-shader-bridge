import argparse
from hashlib import sha256
import json
from pathlib import Path
import re
import shutil
import subprocess
import tarfile
from PIL import Image, ImageChops

parser = argparse.ArgumentParser(description="Compare the suggested VertexLit particle replacements in a clean Unity project.")
parser.add_argument("--editor", type=Path, required=True)
parser.add_argument("--editor-version", choices=("6000.0.65f1", "6000.3.17f1"), default="6000.0.65f1")
parser.add_argument("--package", type=Path, required=True)
parser.add_argument("--project", type=Path, required=True)
parser.add_argument("--previous", action="store_true", help="Check the opaque suggestions shipped in preview.4.")
args = parser.parse_args()
project, archive, editor = args.project.resolve(), args.package.resolve(), args.editor.resolve()
fixtures = Path(__file__).resolve().parent
urp = "17.0.4" if args.editor_version == "6000.0.65f1" else "17.3.0"
with tarfile.open(archive) as package:
    manifest = json.load(package.extractfile("package/package.json"))
name = manifest["name"]
if args.previous and manifest["version"] != "0.3.0-preview.4":
    parser.error("Use the published preview.4 tarball for the historical comparison.")
if project.exists() and any(project.iterdir()):
    parser.error("Choose an empty directory for the comparison.")

def write(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")

def digest(path):
    return sha256(path.read_bytes()).hexdigest()

def run(*args):
    subprocess.run(args, cwd=project, check=True, timeout=1500, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))

def unity(method, target="WebGL"):
    print(method, flush=True)
    log = project / (method + ".log")
    run(editor, "-batchmode", "-quit", "-projectPath", project, "-buildTarget", target, "-job-worker-count", "2",
        "-logFile", log, "-executeMethod", "Fieldwork.WebShaderBridge.Verification." + method)
    return log

def lines(path):
    return path.read_text(encoding="utf-8-sig", errors="replace").splitlines()

packages = project / "Packages"
packages.mkdir(parents=True)
shutil.copy2(archive, packages / archive.name)
write(packages / "manifest.json", {"dependencies": {name: "file:" + archive.name, "com.unity.render-pipelines.universal": urp,
      "com.unity.modules.particlesystem": "1.0.0", "com.unity.modules.imageconversion": "1.0.0", "com.unity.modules.physics": "1.0.0"}})
settings = project / "ProjectSettings"
settings.mkdir()
(settings / "ProjectVersion.txt").write_text("m_EditorVersion: " + args.editor_version + "\n")
scripts = project / "Assets/ParticleQA"
shutil.copytree(fixtures / "Particles~", scripts)
for source in ("VertexLitAudit.cs", "LegacyScene.cs"):
    shutil.copy2(fixtures / "LegacyParticles~" / source, scripts / "Editor")
shutil.copy2(fixtures / "LegacyParticles~/LegacyPipelineProbe.cs", scripts)
refs = ["Unity.RenderPipelines.Core.Runtime", "Unity.RenderPipelines.Universal.Runtime"]
write(scripts / "Player.asmdef", {"name": "ParticleQA", "references": refs})
write(scripts / "Editor/Verification.asmdef", {"name": "Fieldwork.WebShaderBridge.Verification", "includePlatforms": ["Editor"],
      "references": refs + ["ParticleQA", "Fieldwork.WebShaderBridge", "Fieldwork.WebShaderBridge.Editor"]})
unity("ParticleBuild.Prepare")
build = unity("VertexLitAudit.Previous" if args.previous else "VertexLitAudit.Web")
queue = 2000 if args.previous else 3000
if "VERTEXLIT_QUEUES PASS legacy=" + str(queue) + " mobile=3109" not in lines(build) or not any(s.startswith("VERTEXLIT_BUILD PASS ") for s in lines(build)):
    raise ValueError("Missing reviewed replacement or source preservation receipt.")
outcome = "FAIL" if args.previous else "PASS"
browsers = ("chrome",) if args.previous else ("chrome", "firefox")
report = {"version": manifest["version"], "sha256": digest(archive), "editor": args.editor_version, "urp": urp,
          "web_log_sha256": digest(build), "legacy_queue": queue, "mobile_queue": 3109, "browsers": {}}
for browser in browsers:
    if browser == "chrome":
        run("node", fixtures / "Browser~/smoke.mjs", project, "VERTEXLIT_PAIRS", outcome, "--frames")
        log = project / "browser.log"
    else:
        run("node", fixtures / "Browser~/firefox.mjs", project, "VERTEXLIT_PAIRS")
        log = project / "firefox.log"
    result = [s for s in lines(log) if s.startswith("VERTEXLIT_PAIRS ")]
    if len(result) != 1 or not result[0].startswith("VERTEXLIT_PAIRS " + outcome + " OpenGLES3 "):
        raise ValueError(result)
    values = {k: int(v) for k, v in re.findall(r"(\w+)=(\d+)", result[0])}
    if set(values) != {"legacy", "mobile", "visible", "opaque", "emission"} or min(values["visible"], values["opaque"], values["emission"]) <= 100:
        raise ValueError("Missing native control: " + result[0])
    for shader in ("legacy", "mobile"):
        if args.previous and values[shader] <= 100 or not args.previous and values[shader] > 16:
            raise ValueError(result[0])
    report["browsers"][browser] = {"results": values, "terminal": result[0], "log_sha256": digest(log)}
images = []
for i in range(7):
    with Image.open(project / ("frame-" + str(i) + ".png")) as image:
        if image.size != (112, 112):
            raise ValueError(image.size)
        images.append(image.convert("RGB"))
def count(a, b, threshold):
    return sum(max(pixel) > threshold for pixel in ImageChops.difference(images[a], images[b]).getdata())
actual = {"legacy": count(1, 2, 4), "mobile": count(3, 4, 4), "visible": min(count(2, 0, 8), count(4, 0, 8)),
          "opaque": count(2, 5, 4), "emission": count(2, 6, 4)}
if actual != report["browsers"]["chrome"]["results"]:
    raise ValueError("Chrome's captured frames differ from the player's counts.")
report["frames"] = {str(i): digest(project / ("frame-" + str(i) + ".png")) for i in range(7)}
report["fixture_sha256"] = {f.relative_to(scripts).as_posix(): digest(f) for f in sorted(scripts.rglob("*.cs"))}
if not args.previous:
    def originals():
        return {p.name: digest(p) for p in sorted((project / "Assets/VertexLitControls").glob("* source.mat"))}
    before = originals()
    if len(before) != 2:
        raise ValueError("Expected two source materials.")
    unity("VertexLitAudit.Windows", "Win64")
    desktop = project / "vertexlit-windows.log"
    run(project / "Players/VertexLitWindows/VertexLit.exe", "-batchmode", "-force-d3d11", "-logFile", desktop)
    if before != originals() or lines(desktop).count("VERTEXLIT_ORIGINALS PASS Direct3D11") != 1:
        raise ValueError("Windows did not preserve both original materials.")
    report["windows"] = {"source_sha256": before, "terminal": "VERTEXLIT_ORIGINALS PASS Direct3D11", "log_sha256": digest(desktop)}
lock = json.loads((packages / "packages-lock.json").read_text())["dependencies"]
if lock[name]["source"] != "local-tarball" or lock[name]["version"] != "file:" + archive.name or lock["com.unity.render-pipelines.universal"]["version"] != urp:
    raise ValueError("The project resolved a different package or render pipeline.")
write(project / "vertexlit.json", report)
print("Completed", manifest["version"], args.editor_version, actual)
