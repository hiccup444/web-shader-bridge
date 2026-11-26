import argparse
from hashlib import sha256
import json
from pathlib import Path
import shutil
import subprocess
import tarfile
import xml.etree.ElementTree as ET

parser = argparse.ArgumentParser(description="Run the same focused shader regressions against an installed release tarball.")
for option in ("editor", "package", "project"):
    parser.add_argument("--" + option, required=True, type=Path)
args = parser.parse_args()
project = args.project.resolve()
if project.exists() and any(project.iterdir()):
    parser.error("Use an empty project directory.")
archive = args.package.resolve()
with tarfile.open(archive) as package:
    manifest = json.load(package.extractfile("package/package.json"))
    tests = Path(__file__).resolve().parents[1] / "Packages" / manifest["name"] / "Tests"
    fixture = tests / "Editor/ReviewRegressionTests.cs"
    fixture_files = [fixture, tests / "URP/BridgeShaderConsumer.cs", tests / "URP/Fieldwork.WebShaderBridge.URP.Tests.asmdef"]
    members = set(package.getnames())
    def same_fixture(path):
        member = "package/Tests/" + path.relative_to(tests).as_posix()
        return member in members and package.extractfile(member).read() == path.read_bytes()
    packaged = all(same_fixture(path) for path in fixture_files)

assets = project / "Assets"
assets.mkdir(parents=True)
setup = project / "Assets/Editor"
setup.mkdir()
shutil.copy2(Path(__file__).resolve().parent / "Review~/Editor/ReviewProject.cs", setup)
dependencies = {manifest["name"]: "file:" + archive.name, "com.unity.test-framework": "1.6.0",
                "com.unity.render-pipelines.universal": "17.0.4", "com.unity.modules.physics": "1.0.0"}
project_manifest = {"dependencies": dependencies}
if packaged:
    project_manifest["testables"] = [manifest["name"]]
else:
    assets = assets / "Regression"
    optional = assets / "URP"
    optional.mkdir(parents=True)
    shutil.copy2(fixture, assets)
    shutil.copy2(fixture_files[1], optional)
    definition = json.loads(fixture_files[2].read_text())
    definition["name"] = "Fieldwork.WebShaderBridge.Verification.URP"
    (optional / "Feature.asmdef").write_text(json.dumps(definition))
    definition = json.loads((tests / "Editor/Fieldwork.WebShaderBridge.Editor.Tests.asmdef").read_text())
    definition["name"] = "Fieldwork.WebShaderBridge.Verification"
    (assets / "Regression.asmdef").write_text(json.dumps(definition))
packages = project / "Packages"
packages.mkdir()
shutil.copy2(archive, packages / archive.name)
(packages / "manifest.json").write_text(json.dumps(project_manifest))
settings = project / "ProjectSettings"
settings.mkdir()
(settings / "ProjectVersion.txt").write_text("m_EditorVersion: 6000.0.65f1\n")
report = project / "tests.xml"
flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
command = [args.editor, "-batchmode", "-buildTarget", "WebGL", "-job-worker-count", "2", "-projectPath", project]
# Initialize URP's project resources before the tests swap renderer assets.
subprocess.run([*command, "-quit", "-executeMethod", "Fieldwork.WebShaderBridge.Verification.ReviewProject.Configure",
                "-logFile", project / "import.log"], check=True, creationflags=flags)
import_log = (project / "import.log").read_text(encoding="utf-8-sig", errors="replace")
if any("DirectoryNotFoundException" in line and "TraceRenderingLayerMask.urtshader" in line for line in import_log.splitlines()):
    raise SystemExit("Unity could not import URP's rendering layer resource. Use a shorter project path on Windows.")
result = subprocess.run([*command, "-runTests", "-testPlatform", "EditMode", "-testFilter",
    "Fieldwork.WebShaderBridge.Tests.ReviewRegressionTests", "-testResults", report,
    "-logFile", project / "tests.log"], creationflags=flags)
if not report.exists():
    raise SystemExit("Unity did not write the Edit Mode results. See " + str(project / "tests.log"))
cases = {case.get("fullname"): case.get("result") for case in ET.parse(report).iter("test-case")}
receipt = {"version": manifest["version"], "archive_sha256": sha256((packages / archive.name).read_bytes()).hexdigest(),
           "fixture": "package" if packaged else "checkout", "editor_exit": result.returncode, "cases": cases}
(project / "review-regressions.json").write_text(json.dumps(receipt, indent=2) + "\n")
passed = sum(outcome == "Passed" for outcome in cases.values())
print(f"{manifest['version']}: {passed}/{len(cases)} focused cases passed. {report}")
raise SystemExit(result.returncode or int(len(cases) != 13 or passed != len(cases)))
