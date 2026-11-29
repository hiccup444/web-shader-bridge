import argparse
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tarfile

parser = argparse.ArgumentParser(description="Draw a preloaded shader_feature_local variant after Web conversion.")
for arg in ("editor", "package", "project"):
    parser.add_argument("--" + arg, required=True, type=Path)
parser.add_argument("--pipeline", choices=("builtin", "urp"), default="builtin")
args = parser.parse_args()
project = args.project.resolve()
if project.exists() and any(project.iterdir()):
    parser.error("Choose an empty project directory.")
root = Path(__file__).resolve().parent
fixture = project / "Assets/Fixture"
editor = fixture / "Editor"
editor.mkdir(parents=True)
for name in ("RuntimeVariant.shader", "RuntimeVariantPlayer.cs", "Editor/RuntimeVariantBuild.cs"):
    shutil.copy2(root / name, fixture / name)
runtime = "Fieldwork.WebShaderBridge.Verification.Player"
(fixture / "Player.asmdef").write_text(json.dumps({"name": runtime}))
(editor / "Editor.asmdef").write_text(json.dumps({"name": "Fieldwork.WebShaderBridge.Verification",
    "includePlatforms": ["Editor"], "references": [runtime, "Fieldwork.WebShaderBridge.Editor", "Fieldwork.WebShaderBridge"]}))
packages = project / "Packages"
packages.mkdir()
tar = packages / args.package.name
shutil.copyfile(args.package, tar)
with tarfile.open(tar) as archive:
    manifest = json.load(archive.extractfile("package/package.json"))
deps = {manifest["name"]: "file:" + tar.name}
if args.pipeline == "urp":
    deps["com.unity.render-pipelines.universal"] = "17.0.4"
    shader = fixture / "RuntimeVariant.shader"
    code = shader.read_text().replace("        Pass", '        Tags { "RenderPipeline"="UniversalPipeline" }\n        Pass', 1)
    shader.write_text(code.replace("            CGPROGRAM", '            Tags { "LightMode"="UniversalForward" }\n            CGPROGRAM', 1))
(packages / "manifest.json").write_text(json.dumps({"dependencies": deps}))
settings = project / "ProjectSettings"
settings.mkdir()
(settings / "ProjectVersion.txt").write_text("m_EditorVersion: 6000.0.65f1\n")
log = project / "build.log"
flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
subprocess.run([args.editor, "-batchmode", "-quit", "-projectPath", project, "-buildTarget", "WebGL",
    "-job-worker-count", "4", "-executeMethod", "Fieldwork.WebShaderBridge.Verification.RuntimeVariantBuild.Run",
    "-logFile", log], check=True, creationflags=flags)
build_log = log.read_text(errors="replace")
if "RUNTIME_VARIANT_BUILD PASS strict=True" not in build_log:
    raise RuntimeError("The player must use strict shader variant matching.")
resolved = json.loads((packages / "packages-lock.json").read_text())["dependencies"]
lock = resolved[manifest["name"]]
if lock["source"] != "local-tarball" or lock["version"] != "file:" + tar.name:
    raise RuntimeError("The project did not install the supplied tarball.")
urp = resolved.get("com.unity.render-pipelines.universal", {}).get("version")
if args.pipeline == "urp" and (urp != deps["com.unity.render-pipelines.universal"] or
        "VERIFIED URP " + urp not in build_log.splitlines()):
    raise RuntimeError("The Editor did not configure the requested URP version.")
if args.pipeline == "builtin" and urp:
    raise RuntimeError("Unexpected URP dependency in the Built-in project.")
editor_version = re.search(r"Version is '([^ ']+)", build_log).group(1)
receipt = {"pipeline": args.pipeline, "version": manifest["version"], "editor": editor_version, "sha256": sha256(tar.read_bytes()).hexdigest(),
    "strict": True, "urp_version": urp, "browsers": {}}
failures = []
for browser, script, filename in (("Chrome", "smoke.mjs", "browser.log"), ("Firefox", "firefox.mjs", "firefox.log")):
    result = subprocess.run(["node", root.parent / "Browser~" / script, project, "RUNTIME_VARIANT"],
        env={**os.environ, "WEB_SHADER_ANGLE": os.getenv("WEB_SHADER_ANGLE", "d3d11")}, creationflags=flags)
    lines = (project / filename).read_text(errors="replace").splitlines()
    receipt["browsers"][browser] = [s for s in lines if s.startswith(("VARIANT_PIXEL ", "VARIANT_PIPELINE ", "RUNTIME_VARIANT ", "Browser GPU "))]
    pixels = [s for s in lines if s.startswith("VARIANT_PIXEL ")]
    shaders = [s.split()[1] for s in pixels]
    pipeline = "UniversalRenderPipelineAsset" if args.pipeline == "urp" else "Built-in"
    converted = any(shader.startswith("Hidden/Fieldwork/Web/") for shader in shaders)
    if (result.returncode or lines.count("VARIANT_PIPELINE " + pipeline) != 1 or
            len(shaders) != 4 or not {"Fixture/Fallback", "Fixture/Kept", "Fixture/Warmup"}.issubset(shaders) or not converted):
        failures.append(browser)
(project / "runtime-variants.json").write_text(json.dumps(receipt, indent=2) + "\n")
if failures:
    raise RuntimeError("Runtime variant readback failed in " + ", ".join(failures))
