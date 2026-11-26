import argparse
import csv
from hashlib import sha256
import json
from pathlib import Path
import shutil
import subprocess

parser = argparse.ArgumentParser(description="Check the Web material workflow in Unity's Shader Graph samples.")
for arg in ("editor", "package", "project"):
    parser.add_argument("--" + arg, type=Path, required=True)
args = parser.parse_args()
root = Path(__file__).resolve().parent
project = args.project.resolve()
archive = args.package.resolve()
if project.exists() and any(project.iterdir()):
    parser.error("Use an empty project directory.")
packages = project / "Packages"
packages.mkdir(parents=True)
installed = packages / archive.name
shutil.copy2(archive, installed)
(packages / "manifest.json").write_text(json.dumps({"dependencies": {
    "com.fieldwork.web-shader-bridge": "file:" + archive.name, "com.unity.render-pipelines.universal": "17.0.4",
    "com.unity.modules.physics": "1.0.0", "com.unity.modules.particlesystem": "1.0.0", "com.unity.modules.ui": "1.0.0"}}))
settings = project / "ProjectSettings"
settings.mkdir()
(settings / "ProjectVersion.txt").write_text("m_EditorVersion: 6000.0.65f1\n")
editor = project / "Assets/Workflow/Editor"
shutil.copytree(root / "Editor", editor)
shutil.copy2(root.parent / "Review~/Editor/ReviewProject.cs", editor)
(editor / "Workflow.asmdef").write_text(json.dumps({"name":"Fieldwork.WebShaderBridge.Verification",
    "references":["Fieldwork.WebShaderBridge.Editor", "Unity.RenderPipelines.Core.Runtime", "Unity.RenderPipelines.Universal.Runtime"],
    "includePlatforms":["Editor"]}))

def run(action, method):
    subprocess.run([args.editor.resolve(), "-batchmode", "-quit", "-buildTarget", "WebGL", "-job-worker-count", "3",
        "-projectPath", project, "-executeMethod", "Fieldwork.WebShaderBridge.Verification." + method,
        "-logFile", project / (action + ".log")], cwd=project, check=True,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))

def cases():
    with (project / "graph-samples.tsv").open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream, delimiter="\t"))
    if len({row["graph"] for row in rows}) != len(rows) or len(rows) != 58:
        raise ValueError("Expected a result for every sample graph.")
    return rows

run("prepare", "WorkflowProject.Prepare")
run("missing", "WorkflowChecks.GraphSamples")
before = cases()
water = next(row for row in before if row["graph"].endswith("/WaterLake.shadergraph"))
if "Could not find Sub Graph asset" not in water["diagnostic"]:
    raise ValueError("The missing subgraph should be reported before the shared sample dependencies are imported.")
shutil.copy2(project / "graph-samples.tsv", project / "graph-missing-shared.tsv")
graph_package = Path((project / "shadergraph-path.txt").read_text())
sample_manifest = json.loads((graph_package / "package.json").read_text())
deps = {dep for sample in sample_manifest["samples"] if sample["displayName"] in ("Feature Examples", "Production Ready Shaders")
        for dep in sample["dependencies"]}
for dep in sorted(deps):
    package, folder = dep.split("/", 1)
    source = next(graph_package.parent.glob(package + "@*")) / folder
    shutil.copytree(source, project / "Assets/SampleDependencies" / package / "Common")
run("complete", "WorkflowChecks.GraphSamples")
after = cases()
if any("Could not find Sub Graph asset" in row["diagnostic"] for row in after):
    raise ValueError("A shared sample dependency is still missing.")
if not any(row["mesh"] == "review" and row["graph_inputs"] for row in after):
    raise ValueError("Expected a graph that needs a camera texture.")
run("repairs", "WorkflowChecks.GraphRepairs")
run("draws", "DrawContextChecks.Run")
run("quality", "WorkflowChecks.QualityFix")
receipt = {"sha256": sha256(installed.read_bytes()).hexdigest(), "editor": "6000.0.65f1", "shader_graph": "17.0.4",
           "sample_dependencies": sorted(deps), "graphs": len(after),
           "ready_before_restoring_dependencies": sum(row["mesh"] == "ready" for row in before),
           "ready_after_restoring_dependencies": sum(row["mesh"] == "ready" for row in after)}
(project / "workflow.json").write_text(json.dumps(receipt, indent=2) + "\n")
print(json.dumps(receipt))
