import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tarfile
import xml.etree.ElementTree as ET


parser = argparse.ArgumentParser(description="Check the stock URP material inspectors in an installed Windows Unity Editor.")
parser.add_argument("--editor", type=Path, required=True)
parser.add_argument("--editor-version", required=True)
parser.add_argument("--package", type=Path, required=True)
parser.add_argument("--project", type=Path, required=True)
parser.add_argument("--workers", type=int, help="Limit Unity job, import, and build workers for this run.")
parser.add_argument("--timeout", type=int, default=1800, help="Time limit in seconds for the Editor test run.")
reuse = parser.add_mutually_exclusive_group()
reuse.add_argument("--retry", action="store_true", help="Reuse the project created for this Editor and tarball.")
reuse.add_argument("--collect-completed", action="store_true", help="Collect written results from a test run interrupted during Editor shutdown.")
args = parser.parse_args()
if args.workers is not None and args.workers < 1:
    parser.error("--workers must be at least one.")

editor = args.editor.resolve(strict=True)
archive = args.package.resolve(strict=True)
project = args.project.resolve()
bundled = editor.parent / "Data/Resources/PackageManager/BuiltInPackages"
urp = "com.unity.render-pipelines.universal"
test_framework = "com.unity.test-framework"
versions = {p: json.loads((bundled / p / "package.json").read_text())["version"] for p in (urp, test_framework)}
with tarfile.open(archive) as package:
    manifest = json.load(package.extractfile("package/package.json"))
name = manifest["name"]
digest = hashlib.sha256(archive.read_bytes()).hexdigest()
local = name + "-" + digest[:12] + ".tgz"
packages = project / "Packages"
settings = project / "ProjectSettings"
config = {"dependencies": {**versions, name: "file:" + local, "com.unity.modules.physics": "1.0.0"}, "testables": [name]}
if project.exists() and any(project.iterdir()):
    if not (args.retry or args.collect_completed) or json.loads((packages / "manifest.json").read_text()) != config:
        parser.error("Choose an empty project or use --retry with the same Editor and package.")
    if hashlib.sha256((packages / local).read_bytes()).hexdigest() != digest:
        parser.error("The installed archive differs.")
else:
    if args.collect_completed:
        parser.error("A completed run in the same project is required.")
    packages.mkdir(parents=True)
    settings.mkdir()
    (project / "Assets").mkdir()
    shutil.copyfile(archive, packages / local)
    (packages / "manifest.json").write_text(json.dumps(config, indent=2))
    (settings / "ProjectVersion.txt").write_text("m_EditorVersion: " + args.editor_version + "\n")

methods = {
    "QueueComesFromTheWebSubshader": 1,
    "StandardReplacementUsesTheUrpSurfaceState": 4,
    "StandardGlossMapsAndCustomQueueSurviveReplacement": 2,
    "UpgradeReplacesOldSurfaceMappingsAndKeepsAuthoredOverrides": 1,
    "StandardDetailTilingKeepsUv0AndIdentifiesUv1": 1,
    "TransparentStandardCanUseAlbedoAlphaForSmoothness": 1,
    "LegacyDiffuseUsesTheSourceOpacityAndTextureTransform": 2,
    "LegacyDiffuseUpgradeKeepsCompatibleOverridesAndLeavesTheEarlierRuleAlone": 1,
    "VertexLitParticleReplacementKeepsTransparencyAndTexturedEmission": 2,
    "BrowserRiskRequiresForwardPlusAndAdditionalShadows": 4,
}
suite = "Fieldwork.WebShaderBridge.Tests.WorkflowTests."
xml = project / "material-tests.xml"
log = project / "material-tests.log"
receipt = project / "material-results.json"
if not args.collect_completed:
    worker_args = ["-job-worker-count", str(args.workers), "-desiredWorkerCount", str(args.workers)] if args.workers else []
    environment = {**os.environ, "BEE_BUILD_THREADS": str(args.workers)} if args.workers else None
    for previous in (xml, receipt):
        previous.unlink(missing_ok=True)
    subprocess.run([editor, "-batchmode", "-projectPath", project, "-buildTarget", "Win64",
                    *worker_args,
                    "-runTests", "-testPlatform", "EditMode",
                    "-testFilter", ";".join(suite + method for method in methods),
                    "-testResults", xml, "-logFile", log], check=True, timeout=args.timeout,
                   env=environment)
run_log = log.read_text(errors="replace")
tests = ET.parse(xml).getroot()
if args.collect_completed:
    if (tests.get("result") != "Passed" or "Test run completed. Exiting with code 0 (Ok). Run completed." not in run_log
            or local not in run_log or str(project).replace("\\", "/").lower() not in run_log.replace("\\", "/").lower()):
        parser.error("The log and XML must identify a successful run in this project with this tarball.")
rows = list(tests.iter("test-case"))
counts = {method: 0 for method in methods}
for row in rows:
    method = row.get("methodname")
    if method not in counts or row.get("result") != "Passed":
        raise RuntimeError("Unexpected result: " + str(row.attrib))
    counts[method] += 1
if counts != methods or len({r.get("fullname") for r in rows}) != len(rows):
    raise RuntimeError("Missing or duplicate test cases: " + str(counts))
lock = json.loads((packages / "packages-lock.json").read_text())["dependencies"]
if lock[name]["source"] != "local-tarball" or lock[name]["version"] != config["dependencies"][name]:
    raise RuntimeError("The Editor did not install the expected local tarball.")
if hashlib.sha256((packages / local).read_bytes()).hexdigest() != digest:
    raise RuntimeError("The project's package archive changed during the run.")
if any(lock[p]["version"] != v for p, v in versions.items()):
    raise RuntimeError("Unexpected URP or Unity Test Framework version.")
version = re.search(r"Version is '([^ ']+)", run_log)
if not version or version[1] != args.editor_version:
    raise RuntimeError("The running Editor differs from --editor-version.")
result = {"editor": args.editor_version, "urp": versions[urp], "test_framework": versions[test_framework],
          "package_version": manifest["version"], "archive_sha256": digest,
          "xml_sha256": hashlib.sha256(xml.read_bytes()).hexdigest(),
          "log_sha256": hashlib.sha256(log.read_bytes()).hexdigest(),
          "target": "Win64 Edit Mode", "tests": {r.get("fullname"): r.get("result") for r in rows}}
if args.collect_completed:
    result["editor_process_exit"] = "Collected from saved results. The test runner reported code 0. Process exit was not observed."
receipt.write_text(json.dumps(result, indent=2) + "\n")
print(f"{args.editor_version}, URP {versions[urp]}: {len(rows)}/{len(rows)} passed")
