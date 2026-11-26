import argparse
from hashlib import sha256
import json
from pathlib import Path
import re
import shutil
import subprocess
import tarfile

parser = argparse.ArgumentParser(description="Compare stock URP projector and depth draws in real WebGL players.")
for name in ("editor", "package", "project"):
    parser.add_argument("--" + name, type=Path, required=True)
parser.add_argument("--editor-version", default="6000.0.65f1")
parser.add_argument("--urp", default="17.0.4")
args = parser.parse_args()
editor = args.editor.resolve()
project = args.project.resolve()
archive = args.package.resolve()
fixtures = Path(__file__).resolve().parent
source = fixtures / "Decals~"
if project.exists() and any(project.iterdir()):
    parser.error("Choose an empty project directory.")
packages = project / "Packages"
packages.mkdir(parents=True, exist_ok=True)
settings = project / "ProjectSettings"
settings.mkdir()
(settings / "ProjectVersion.txt").write_text("m_EditorVersion: " + args.editor_version + "\n")
dependencies = {"com.unity.render-pipelines.universal": args.urp, "com.unity.modules.physics": "1.0.0"}
manifest = packages / "manifest.json"
manifest.write_text(json.dumps({"dependencies": dependencies}, indent=2))
assets = project / "Assets/DecalFixture"
scripts = assets / "Editor"
scripts.mkdir(parents=True)
refs = ["Unity.RenderPipelines.Universal.Runtime", "Unity.RenderPipelines.Core.Runtime"]
player_assembly = "Fieldwork.DecalVerification.Player"
editor_assembly = "Fieldwork.DecalVerification.Editor"
(assets / "Player.asmdef").write_text(json.dumps({"name": player_assembly, "references": refs}))
(scripts / "Editor.asmdef").write_text(json.dumps({"name": editor_assembly, "references": refs + [player_assembly],
                                                   "includePlatforms": ["Editor"]}))
for path in [*source.glob("*.cs"), *source.glob("*.shader")]:
    shutil.copy2(path, assets)
for path in (source / "Editor").glob("*.cs"):
    shutil.copy2(path, scripts)
digest = sha256(archive.read_bytes()).hexdigest()
with tarfile.open(archive) as tar:
    package = json.load(tar.extractfile("package/package.json"))
report = dict(sha256=digest, package=package["version"], editor=args.editor_version, urp=args.urp, players={})

def run(*command):
    subprocess.run(command, check=True, cwd=project, timeout=1800, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))

def unity(method):
    print(method, flush=True)
    run(editor, "-batchmode", "-quit", "-buildTarget", "WebGL", "-projectPath", project, "-job-worker-count", "3",
        "-executeMethod", "Fieldwork.WebShaderBridge.Verification." + method, "-logFile", project / (method + ".log"))

def browsers(stage, marker):
    observations = {}
    for browser, script, filename in (("chrome", "smoke.mjs", "browser.log"), ("firefox", "firefox.mjs", "firefox.log")):
        run("node", fixtures / "Browser~" / script, project, marker)
        destination = project / (stage + "-" + browser + ".log")
        shutil.copy2(project / filename, destination)
        lines = destination.read_text(encoding="utf-8-sig", errors="replace").splitlines()
        if not any(marker + " PASS OpenGLES3" in line for line in lines):
            raise ValueError(stage + " " + browser + " did not render on OpenGLES3")
        rows = [line.strip() for line in lines if line.strip().startswith(("DECAL_PIXELS ", "DECAL_VARIANT_PIXELS ", "DEPTH_SOURCE "))]
        if len(rows) != (1 if marker == "DECAL_PROJECTOR" else 2 if marker == "DECAL_VARIANTS" else 6):
            raise ValueError("Incomplete pixel observations in " + str(destination))
        observations[browser] = rows
    report["players"][stage] = observations
    return observations

def originals():
    paths = ("Projector.unity", "Receiver.mat", "Mark.mat", "Paint.asset", "Forward.asset", "Pipeline.asset")
    return {name: sha256((project / "Assets" / name).read_bytes()).hexdigest() for name in paths}

unity("DecalScene.Prepare")
unity("DecalScene.Build")
native = browsers("native", "DECAL_PROJECTOR")
before = originals()
shutil.copy2(archive, packages)
dependencies[package["name"]] = "file:" + archive.name
manifest.write_text(json.dumps({"dependencies": dependencies}, indent=2))
audit = project / "Assets/DecalAudit"
audit.mkdir()
(audit / "DecalChecks.cs").write_text("#define WSB_DECAL_CASES\n" + (source / "Bridge~/DecalChecks.cs").read_text())
(audit / "Editor.asmdef").write_text(json.dumps({"name": "Fieldwork.WebShaderBridge.Verification", "includePlatforms": ["Editor"],
                                                 "references": refs + [editor_assembly, "Fieldwork.WebShaderBridge.Editor"]}))
unity("DecalChecks.Cases")
unity("DecalChecks.Build")
with_package = browsers("package", "DECAL_PROJECTOR")
for browser in native:
    for value in (native[browser][0], with_package[browser][0]):
        if not re.search(r"colored=[1-9][0-9]+ .*changedAfterHide=0 ", value):
            raise ValueError("Expected a visible decal and a clean frame after the projector was hidden.")
    if native[browser] != with_package[browser]:
        raise ValueError("The package changed the " + browser + " readback.")
if before != originals():
    raise ValueError("The projector build changed an original asset.")
report["source_sha256"] = before
unity("DepthScene.Build")
browsers("depth", "DEPTH_SOURCES")
unity("DecalChecks.DepthAudit")
unity("DepthScene.BuildCompatibility")
browsers("compatibility-depth", "DEPTH_SOURCES")
unity("DecalChecks.DepthCompatibilityAudit")
unity("DecalScene.PrepareVariants")
unity("DecalChecks.ReplaceVariant")
browsers("shared-projectors", "DECAL_VARIANTS")
unity("DecalChecks.QualityRepair")
lock = json.loads((packages / "packages-lock.json").read_text())["dependencies"]
if lock[package["name"]]["source"] != "local-tarball" or lock[package["name"]]["version"] != dependencies[package["name"]] or lock["com.unity.render-pipelines.universal"]["version"] != args.urp:
    raise ValueError("Unexpected UPM install in the comparison project.")
report["cases"] = []
for method in ("Cases", "DepthAudit", "DepthCompatibilityAudit", "ReplaceVariant", "QualityRepair"):
    log = (project / ("DecalChecks." + method + ".log")).read_text(errors="replace")
    report["cases"].extend(line.strip() for line in log.splitlines() if line.strip().startswith("DECAL_CASE "))
if not report["cases"]:
    raise ValueError("Missing projector regression results.")
(project / "decals.json").write_text(json.dumps(report, indent=2) + "\n")
print(json.dumps(report))
