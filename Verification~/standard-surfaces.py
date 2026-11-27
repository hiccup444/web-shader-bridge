import argparse
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tarfile

fixtures = Path(__file__).resolve().parent
parser = argparse.ArgumentParser(description="Check Standard replacements or Web quality assignments in a fresh Unity project.")
parser.add_argument("--editor", type=Path, required=True)
parser.add_argument("--editor-version", default="6000.0.65f1")
parser.add_argument("--package", type=Path, required=True)
parser.add_argument("--project", type=Path, required=True)
parser.add_argument("--workers", type=int, help="Limit Unity job, import, and build workers for this run.")
parser.add_argument("--timeout", type=int, default=1800, help="Time limit in seconds for each verification step.")
parser.add_argument("--suite", choices=("materials", "profile"), required=True)
parser.add_argument("--from-mapping", action="store_true", help="Continue in a completed standard-mapping.py project.")
args = parser.parse_args()
if args.workers is not None and args.workers < 1:
    parser.error("--workers must be at least one.")
project = args.project.resolve()
archive = args.package.resolve()
editor = args.editor.resolve()
if not args.from_mapping and project.exists() and any(project.iterdir()):
    parser.error("Choose an empty directory for this fixture.")
project.mkdir(parents=True, exist_ok=True)
digest = sha256(archive.read_bytes()).hexdigest()
with tarfile.open(archive) as tar:
    manifest = json.load(tar.extractfile("package/package.json"))
packages = project / "Packages"
name = manifest["name"]
modern = tuple(map(int, args.editor_version.split(".")[:2])) >= (6000, 3)
bundled = editor.parent / "Data/Resources/PackageManager/BuiltInPackages"
urp = json.loads((bundled / "com.unity.render-pipelines.universal/package.json").read_text())["version"]
if args.from_mapping:
    previous = json.loads((project / "material-results.json").read_text())
    local = name + "-" + digest[:12] + ".tgz"
    dependencies = json.loads((packages / "manifest.json").read_text())["dependencies"]
    locked = json.loads((packages / "packages-lock.json").read_text())["dependencies"]
    pipeline = "com.unity.render-pipelines.universal"
    if (args.suite != "materials" or previous["archive_sha256"] != digest
            or previous["editor"] != args.editor_version or previous["urp"] != urp
            or dependencies.get(pipeline) != urp or locked[pipeline]["version"] != urp
            or dependencies.get(name) != "file:" + local or locked[name]["source"] != "local-tarball"
            or locked[name]["version"] != dependencies[name] or sha256((packages / local).read_bytes()).hexdigest() != digest
            or previous["xml_sha256"] != sha256((project / "material-tests.xml").read_bytes()).hexdigest()
            or previous["log_sha256"] != sha256((project / "material-tests.log").read_bytes()).hexdigest()):
        parser.error("Use the material suite with the same verified mapping project, Editor and tarball.")
    if (project / "Assets/Verification").exists():
        parser.error("This mapping project already contains the player fixture. Use an empty project without --from-mapping for a fresh run.")
else:
    local = name + "-" + digest[:10] + ".tgz"
    packages.mkdir()
    shutil.copy2(archive, packages / local)
    dependencies = {name: "file:" + local, "com.unity.render-pipelines.universal": urp, "com.unity.modules.physics": "1.0.0"}
    (packages / "manifest.json").write_text(json.dumps({"dependencies": dependencies}, indent=2))
    settings = project / "ProjectSettings"
    settings.mkdir()
    (settings / "ProjectVersion.txt").write_text("m_EditorVersion: " + args.editor_version + "\n")
code = project / "Assets" / "Verification"
shutil.copytree(fixtures / "StandardLit~", code)
shutil.copy2(fixtures / "Review~/Editor/ReviewProject.cs", code / "Editor")
(code / "Editor/Fieldwork.WebShaderBridge.Verification.asmdef").write_text(json.dumps({
    "name": "Fieldwork.WebShaderBridge.Verification",
    "references": ["Fieldwork.StandardVerification.Player", "Fieldwork.WebShaderBridge.Editor",
                   "Unity.RenderPipelines.Universal.Runtime", "Unity.RenderPipelines.Core.Runtime"],
    "includePlatforms": ["Editor"],
    "versionDefines": [{"name": name, "expression": "0.3.0-preview.2", "define": "FIELDWORK_PROFILE_LIGHTING"}],
}, indent=2))

def run(*command):
    subprocess.run(command, cwd=project, check=True, timeout=args.timeout,
                   env={**os.environ, "BEE_BUILD_THREADS": str(args.workers)} if args.workers else None,
                   creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))

def unity(method, target="WebGL"):
    print(method, flush=True)
    log = project / (method + ".log")
    worker_args = ["-job-worker-count", str(args.workers), "-desiredWorkerCount", str(args.workers)] if args.workers else []
    run(editor, "-batchmode", "-quit", "-buildTarget", target, "-projectPath", project,
        *worker_args, "-logFile", log,
        "-executeMethod", "Fieldwork.WebShaderBridge.Verification." + method)
    version = re.search(r"Version is '([^ ']+)", log.read_text(errors="replace"))
    if not version or version[1] != args.editor_version:
        raise RuntimeError("The running Editor differs from --editor-version.")

def browser(script, marker):
    run("node", fixtures / "Browser~" / script, project, marker)

if args.suite == "profile":
    unity("ProfileQualityBuild.Prepare")
    unity("ProfileQualityBuild.Repair")
    unity("ProfileQualityBuild.Reopen")
    if modern:
        unity("ProfileQualityBuild.Build")
        browser("smoke.mjs", "PROFILE_QUALITY")
        unity("ProfileQualityBuild.Edges")
    if manifest["version"] != "0.3.0-preview.1":
        unity("ProfileQualityBuild.Lighting")
else:
    unity("StandardSurfaceBuild.Prepare")
    unity("StandardSurfaceBuild.Web")
    browser("smoke.mjs", "STANDARD_SURFACES")
    browser("firefox.mjs", "STANDARD_SURFACES")
    unity("StandardSurfaceBuild.Windows", "Win64")
    run(project / "Players/Desktop/StandardSurfaces.exe", "-batchmode", "-logFile", project / "desktop.log")
    desktop = (project / "desktop.log").read_text(errors="replace")
    windows = re.findall(r"^STANDARD_ORIGINALS (.+)$", desktop, re.M)
    if windows not in (["PASS Direct3D11"], ["PASS Direct3D12"]):
        raise RuntimeError("The Windows player did not confirm the source shaders.")

lock = json.loads((packages / "packages-lock.json").read_text())["dependencies"]
if lock[name]["source"] != "local-tarball" or lock[name]["version"] != dependencies[name]:
    raise RuntimeError("Unity did not install the selected tarball.")
if lock["com.unity.render-pipelines.universal"]["version"] != urp:
    raise RuntimeError("Unity resolved a different URP version from this Editor's bundled version.")
receipt = dict(version=manifest["version"], sha256=digest, suite=args.suite, editor=args.editor_version,
               urp=lock["com.unity.render-pipelines.universal"]["version"])
if args.suite == "materials":
    receipt["windows_api"] = windows[0].split()[1]
(project / "verification.json").write_text(json.dumps(receipt, indent=2) + "\n")
print(json.dumps(receipt))
