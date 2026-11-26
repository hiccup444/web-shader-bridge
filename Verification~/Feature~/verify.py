import argparse
import json
import os
from hashlib import sha256
from pathlib import Path
import shutil
import subprocess

parser = argparse.ArgumentParser(description="Build a URP feature that creates its own material from a serialized shader.")
for option in ("editor", "package", "project"):
    parser.add_argument("--" + option, required=True, type=Path)
args = parser.parse_args()
project = args.project.resolve()
if project.exists() and any(project.iterdir()):
    parser.error("Use an empty project directory.")
root = Path(__file__).resolve().parent
asset = project / "Assets/Feature"
editor = asset / "Editor"
editor.mkdir(parents=True)
for source in root.glob("*.cs"):
    shutil.copy2(source, asset)
shutil.copy2(root / "Editor/FeatureBuild.cs", editor)
runtime = "Fieldwork.WebShaderBridge.Verification.Player"
urp = ["Unity.RenderPipelines.Universal.Runtime", "Unity.RenderPipelines.Core.Runtime"]
(asset / "Player.asmdef").write_text(json.dumps(dict(name=runtime, references=urp)))
(editor / "Editor.asmdef").write_text(json.dumps(dict(name="Fieldwork.WebShaderBridge.Verification",
    references=[runtime, "Fieldwork.WebShaderBridge.Editor", "Fieldwork.WebShaderBridge", *urp], includePlatforms=["Editor"])))
packages = project / "Packages"
packages.mkdir()
installed = packages / args.package.name
shutil.copyfile(args.package, installed)
(packages / "manifest.json").write_text(json.dumps({"dependencies": {
    "com.fieldwork.web-shader-bridge": "file:" + installed.name, "com.unity.render-pipelines.universal": "17.0.4"}}))
settings = project / "ProjectSettings"
settings.mkdir()
(settings / "ProjectVersion.txt").write_text("m_EditorVersion: 6000.0.65f1\n")
subprocess.run([args.editor, "-batchmode", "-quit", "-projectPath", project, "-buildTarget", "WebGL", "-job-worker-count", "2",
    "-executeMethod", "Fieldwork.WebShaderBridge.Verification.FeatureBuild.Run", "-logFile", project / "build.log"],
    check=True, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
subprocess.run(["node", root.parent / "Browser~/smoke.mjs", project, "FEATURE_VARIANTS"],
    env=dict(os.environ, WEB_SHADER_ANGLE=os.getenv("WEB_SHADER_ANGLE", "d3d11")), check=True)
lines = (project / "browser.log").read_text().splitlines()
pixels = [line for line in lines if line.startswith("FEATURE_PIXEL ")]
if len(pixels) != 2 or not any(line.startswith("FEATURE_VARIANTS PASS") for line in lines):
    raise RuntimeError("Incomplete feature readback")
(project / "feature-variants.json").write_text(json.dumps({"archive_sha256": sha256(installed.read_bytes()).hexdigest(),
    "editor": "6000.0.65f1", "urp": "17.0.4", "material_replaced": True, "pixel_readbacks": pixels}, indent=2) + "\n")
