import argparse
import csv
import json
import re
import shutil
import subprocess
import tarfile
from hashlib import sha256
from pathlib import Path

parser = argparse.ArgumentParser(description="Compare stock Legacy surfaces, then check transparent and cutout Web replacements.")
parser.add_argument("--editor", type=Path, required=True)
parser.add_argument("--inputs", type=Path, required=True, help="The URP Standard surface verification project with Pipeline.asset and Forward.asset.")
parser.add_argument("--project", type=Path, required=True)
parser.add_argument("--package", type=Path, required=True)
args = parser.parse_args()
project, inputs, package = args.project.resolve(), args.inputs.resolve(), args.package.resolve()
fixtures = Path(__file__).resolve().parent
if project.exists() and any(project.iterdir()):
    parser.error("Choose a short empty project directory.")
with tarfile.open(package) as archive:
    name = json.load(archive.extractfile("package/package.json"))["name"]

def read(path):
    return path.read_text(encoding="utf-8-sig", errors="replace")

def digest(path):
    return sha256(path.read_bytes()).hexdigest()

def write(path, data):
    path.write_text(json.dumps(data, indent=2) + "\n")

def run(*args):
    subprocess.run(args, cwd=project, check=True, timeout=1500, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))

def unity(method, target="WebGL"):
    print(method, flush=True)
    path = project / (method + ".log")
    run(args.editor.resolve(), "-batchmode", "-quit", "-projectPath", project, "-buildTarget", target, "-job-worker-count", "2", "-logFile", path, "-executeMethod", method)
    return path

def browser(stage, script, marker):
    run("node", fixtures / "Browser~" / script, project, marker)
    path = project / ("browser.log" if script == "smoke.mjs" else "firefox.log")
    rows = [line for line in read(path).splitlines() if line.startswith(("STOCK_ROW ", marker + " "))]
    receipt = project / (stage + "-" + script + ".txt")
    receipt.write_text("\n".join(rows) + "\n")
    return rows

assets = project / "Assets"
runtime, editor = assets / "StockRuntime", assets / "Editor"
packages, settings = project / "Packages", project / "ProjectSettings"
for folder in (runtime, editor, packages, settings):
    folder.mkdir(parents=True, exist_ok=True)
for base in ("Forward", "Pipeline", "DefaultVolumeProfile", "UniversalRenderPipelineGlobalSettings"):
    for ext in (".asset", ".asset.meta"):
        shutil.copy2(inputs / "Assets" / (base + ext), assets)
for filename in ("ProjectVersion.txt", "ProjectSettings.asset", "QualitySettings.asset", "GraphicsSettings.asset"):
    shutil.copy2(inputs / "ProjectSettings" / filename, settings)
if "6000.0.65f1" not in read(settings / "ProjectVersion.txt"):
    parser.error("Use the Unity 6000.0.65f1 Standard surface project for the native baseline.")
deps = {"com.unity.render-pipelines.universal": "17.0.4", "com.unity.modules.physics": "1.0.0"}
write(packages / "manifest.json", {"dependencies": deps})
src = fixtures / "LegacySurfaces~"
shutil.copy2(src / "StockSurfaceView.cs", runtime)
shutil.copy2(src / "StockSurfaceBuild.cs", editor)
shutil.copy2(src / "stock-names.txt", project)
write(runtime / "StockRuntime.asmdef", {"name": "StockSurfaceRuntime"})
native = unity("StockSurfaceBuild.Native")
if name in read(native) or name in json.loads(read(packages / "packages-lock.json"))["dependencies"]:
    raise ValueError("The native control loaded the bridge.")
originals = browser("native", "smoke.mjs", "STOCK_SURFACES")
def surface_rows(rows):
    result = {}
    for line in rows:
        if not line.startswith("STOCK_ROW "):
            continue
        label, shader, visible, magenta, checksum = line.removeprefix("STOCK_ROW ").split("|")
        if shader in result:
            raise ValueError(shader)
        result[shader] = {"label": label, "visible": int(visible), "magenta": int(magenta), "checksum": checksum}
    return result
native_rows = surface_rows(originals)
names = read(project / "stock-names.txt").splitlines()
if set(native_rows) != set(names) or len(native_rows) != 16:
    raise ValueError("Missing native comparison surfaces.")
shutil.copy2(package, packages)
deps[name] = "file:" + package.name
write(packages / "manifest.json", {"dependencies": deps})
for filename in ("StockSurfaceAudit.cs", "LegacyOpacity.cs", "LegacyRuleWindow.cs"):
    shutil.copy2(src / filename, editor)
write(editor / "StockAudit.asmdef", {"name": "Fieldwork.WebShaderBridge.Verification", "includePlatforms": ["Editor"],
      "references": ["StockSurfaceRuntime", "Fieldwork.WebShaderBridge.Editor", "Fieldwork.WebShaderBridge"]})
def material_hashes():
    return {p.name: digest(p) for p in (assets / "Materials").glob("*.mat")}
initial = material_hashes()
audit = unity("Fieldwork.WebShaderBridge.Verification.StockSurfaceAudit.Compare")
package_rows = surface_rows(browser("package", "smoke.mjs", "STOCK_SURFACES"))
with (project / "stock-audit.tsv").open(encoding="utf-8-sig") as table:
    choices = {r["shader"]: r for r in csv.DictReader(table, delimiter="\t")}
for shader, queue in (("Legacy Shaders/Transparent/Diffuse", "3000"), ("Legacy Shaders/Transparent/Cutout/Diffuse", "2450")):
    row = choices[shader]
    if row["decision"] != "blocked" or row["suggested_shader"] != "Universal Render Pipeline/Simple Lit" or row["suggested_queue"] != queue:
        raise ValueError("Unexpected source or suggested surface state for " + shader)
visible = {shader for shader, row in native_rows.items() if row["visible"] > 300 and row["magenta"] < 10}
if len(visible) != 6 or set(package_rows) != visible or any(package_rows[k] != native_rows[k] for k in visible):
    raise ValueError("The package's retained shaders differ from the native controls.")
build = unity("Fieldwork.WebShaderBridge.Verification.LegacyOpacity.Web")
if "LEGACY_OPACITY_BUILD PASS queues=3000,2468 zwrite=0,1 originals=2" not in read(build):
    raise ValueError("Missing verified queue and source checks.")
report = {"archive_sha256": digest(package), "native_sha256": digest(native), "audit_sha256": digest(audit),
          "native": native_rows, "retained": package_rows, "browsers": {}}
for script in ("smoke.mjs", "firefox.mjs"):
    result = [s for s in browser("paired", script, "LEGACY_OPACITY") if s.startswith("LEGACY_OPACITY ")]
    if len(result) != 1 or not result[0].startswith("LEGACY_OPACITY PASS OpenGLES3 "):
        raise ValueError(result)
    values = {k: int(v) for k, v in re.findall(r"(\w+)=(\d+)", result[0])}
    if max(values["fade"], values["cutout"]) > 16 or min(values["opaque"], values["threshold"], values["visible"]) <= 100:
        raise ValueError(result)
    report["browsers"][script] = values
unity("Fieldwork.WebShaderBridge.Verification.LegacyOpacity.Windows", "Win64")
desktop = project / "opacity-windows.log"
run(project / "Players/SurfaceWindows/Surfaces.exe", "-batchmode", "-force-d3d11", "-logFile", desktop)
if initial != material_hashes() or read(desktop).splitlines().count("LEGACY_SURFACE_ORIGINALS PASS Direct3D11") != 1:
    raise ValueError("Windows failed to retain the original materials.")
lock = json.loads(read(packages / "packages-lock.json"))["dependencies"]
if lock[name]["source"] != "local-tarball" or lock[name]["version"] != "file:" + package.name or digest(packages / package.name) != digest(package):
    raise ValueError("Unexpected installed package.")
report["windows"] = "LEGACY_SURFACE_ORIGINALS PASS Direct3D11"
window = unity("Fieldwork.WebShaderBridge.Verification.LegacyRuleWindow.Check")
marker = "LEGACY_RULE_WINDOW PASS offered=2 upgraded=1 manual=1 previewPreserved=True"
if marker not in read(window).splitlines():
    raise ValueError("Missing project-window upgrade and manual-review checks.")
report["window"] = marker
write(project / "legacy-surface-results.json", report)
