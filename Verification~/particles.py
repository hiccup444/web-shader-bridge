import argparse
from particle_results import check_camera, check_results, check_states, check_windows
import csv
from hashlib import sha256
import json
from pathlib import Path
import shutil
import subprocess
import tarfile

fixtures = Path(__file__).resolve().parent
parser = argparse.ArgumentParser(description="Build particle replacements from a UPM tarball and compare them with stock URP materials.")
parser.add_argument("--editor", required=True, type=Path)
parser.add_argument("--editor-version", choices=("6000.0.65f1", "6000.3.17f1"), default="6000.0.65f1")
parser.add_argument("--project", required=True, type=Path)
parser.add_argument("--color-space", choices=("Gamma", "Linear"), default="Gamma")
parser.add_argument("--package", required=True, type=Path)
parser.add_argument("--expect-regression", action="store_true", help="Reproduce the original opaque Fade mapping on preview.3.")
args = parser.parse_args()
project = args.project.resolve()
archive = args.package.resolve()
if project.exists() and any(project.iterdir()):
    parser.error("Choose an empty directory for the comparison project.")
with tarfile.open(archive) as tar:
    manifest = json.load(tar.extractfile("package/package.json"))
name = manifest["name"]
digest = sha256(archive.read_bytes()).hexdigest()
if args.expect_regression and manifest["version"] != "0.3.0-preview.3":
    parser.error("Use preview.3 to reproduce the published behavior.")
urp = "17.3.0" if args.editor_version == "6000.3.17f1" else "17.0.4"
packages = project / "Packages"
packages.mkdir(parents=True)
shutil.copy2(archive, packages / archive.name)
def write(path, data):
    path.write_text(json.dumps(data, indent=2) + "\n")
write(packages / "manifest.json", {"dependencies": {name: "file:" + archive.name, "com.unity.render-pipelines.universal": urp,
      "com.unity.modules.particlesystem": "1.0.0", "com.unity.modules.imageconversion": "1.0.0", "com.unity.modules.physics": "1.0.0"}})
settings = project / "ProjectSettings"
settings.mkdir()
(settings / "ProjectVersion.txt").write_text("m_EditorVersion: " + args.editor_version + "\n")
scripts = project / "Assets/ParticleQA"
shutil.copytree(fixtures / "Particles~", scripts)
refs = ["Unity.RenderPipelines.Core.Runtime", "Unity.RenderPipelines.Universal.Runtime"]
write(scripts / "Player.asmdef", {"name": "ParticleQA", "references": refs})
write(scripts / "Editor/Verification.asmdef", {"name": "Fieldwork.WebShaderBridge.Verification", "includePlatforms": ["Editor"],
      "references": refs + ["ParticleQA", "Fieldwork.WebShaderBridge", "Fieldwork.WebShaderBridge.Editor"]})
def run(*command):
    subprocess.run(command, cwd=project, check=True, timeout=1800, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
def unity(method, target="WebGL"):
    print(method, flush=True)
    run(args.editor.resolve(), "-batchmode", "-quit", "-buildTarget", target, "-projectPath", project, "-job-worker-count", "3",
        "-logFile", project / (method + ".log"), "-executeMethod", "Fieldwork.WebShaderBridge.Verification.ParticleBuild." + method)
def fixture_hashes():
    return {f.relative_to(project).as_posix(): sha256(f.read_bytes()).hexdigest() for f in sorted(scripts.rglob("*.cs"))}

def source_hashes():
    folder = project / "Assets/ParticlePairs"
    files = [f for f in folder.iterdir() if f.is_file()] + [project / "Assets/ParticlePairs.unity"]
    return {f.relative_to(project).as_posix(): sha256(f.read_bytes()).hexdigest() for f in files}
def browser(script, marker, outcome):
    run("node", fixtures / "Browser~" / script, project, marker, outcome)
    path = project / ("browser.log" if script == "smoke.mjs" else "firefox.log")
    lines = path.read_text(encoding="utf-8-sig", errors="replace").splitlines()
    cases, controls = check_results(lines, outcome)
    return {"cases": cases, "controls": controls, "log_sha256": sha256(path.read_bytes()).hexdigest()}

if args.color_space == "Linear":
    unity("UseLinearColor")
unity("Prepare")
if (project / "particle-color-space.txt").read_text() != args.color_space:
    raise RuntimeError("Unity did not prepare the requested color space.")
before = source_hashes()
pipeline = project / "Assets/ParticlePairs/Pipeline.asset"
def authored_pipeline():
    return [line for line in pipeline.read_text().splitlines() if not line.lstrip().startswith("m_Prefilter")]
authored = authored_pipeline()
web_fixture = fixture_hashes()
unity("Web")
if fixture_hashes() != web_fixture:
    raise RuntimeError("The Web particle fixture changed during the build.")
after = source_hashes()
changed = {k for k in before.keys() | after.keys() if before.get(k) != after.get(k)}
if changed - {"Assets/ParticlePairs/Pipeline.asset"} or authored != authored_pipeline():
    raise RuntimeError("The build changed a source asset: " + str(changed))
with (project / "particle-states.tsv").open(encoding="utf-8-sig") as table:
    states = list(csv.DictReader(table, delimiter="\t"))
different = check_states(states)
if args.expect_regression:
    if not any(s["case"] == "Unlit Fade" and s["property"] == "_Surface" and s["converted"] == "0" for s in different):
        raise RuntimeError("The earlier opaque Fade state was not reproduced.")
elif different:
    raise RuntimeError("Unexpected generated material state: " + str(different[:5]))
evidence = {"version": manifest["version"], "sha256": digest, "editor": args.editor_version, "urp": urp,
            "web_fixture": web_fixture, "color_space": args.color_space, "source_before": before, "source_after": after, "state_comparisons": len(states), "state_differences": different}
outcome = "FAIL" if args.expect_regression else "PASS"
evidence["chrome"] = browser("smoke.mjs", "PARTICLE_PAIRS", outcome)
if not args.expect_regression:
    evidence["firefox"] = browser("firefox.mjs", "PARTICLE_PAIRS", "PASS")
    unity("CameraTextures")
    for method, marker in (("Variants", "PARTICLE_VARIANT PASS"), ("NestedParents", "PARTICLE_PARENTS PASS")):
        unity(method)
        log = (project / (method + ".log")).read_text(encoding="utf-8-sig", errors="replace")
        if marker not in log:
            raise RuntimeError("Missing material variant result: " + method)
        evidence[method] = next(line for line in log.splitlines() if line.startswith(marker))
    evidence["camera_checks"] = (project / "particle-camera.tsv").read_text().splitlines()[1:]
    with (project / "particle-camera.tsv").open(encoding="utf-8-sig") as table:
        check_camera(list(csv.DictReader(table, delimiter="\t")))
    desktop_fixture = fixture_hashes()
    unity("Windows", "Win64")
    if desktop_fixture != fixture_hashes():
        raise RuntimeError("The particle fixture changed during the Windows build.")
    evidence["windows_fixture"] = desktop_fixture
    run(project / "Players/Desktop/Particles.exe", "-batchmode", "-force-d3d11", "-logFile", project / "desktop.log")
    lines = (project / "desktop.log").read_text(errors="replace").splitlines()
    evidence["windows_originals"] = check_windows(lines)
    desktop_sources = source_hashes()
    if {k for k in before.keys() | desktop_sources.keys() if before.get(k) != desktop_sources.get(k)} - {"Assets/ParticlePairs/Pipeline.asset"} or authored_pipeline() != authored:
        raise RuntimeError("The Windows build changed a particle source asset.")
    evidence["source_after_windows"] = desktop_sources
lock = json.loads((packages / "packages-lock.json").read_text())["dependencies"]
if lock[name]["source"] != "local-tarball" or lock[name]["version"] != "file:" + archive.name or lock["com.unity.render-pipelines.universal"]["version"] != urp:
    raise RuntimeError("Unexpected player package dependencies.")
write(project / "particles.json", evidence)
print("Completed particle comparisons for " + digest)
