from particle_results import CASES
import argparse
import csv
from hashlib import sha256
import json
from pathlib import Path
import re
import shutil
import subprocess
from PIL import Image

parser = argparse.ArgumentParser(description="Compare the original Built-in and URP particle shaders with no bridge installed.")
parser.add_argument("--editor", type=Path, required=True)
parser.add_argument("--inputs", type=Path, required=True, help="The project prepared by particles.py.")
parser.add_argument("--project", type=Path, required=True, help="An empty directory for the independent builds.")
args = parser.parse_args()
source = args.inputs.resolve()
project = args.project.resolve()
fixtures = Path(__file__).resolve().parent
if project.exists() and any(project.iterdir()):
    parser.error("Choose an empty project directory.")
if not (source / "Assets/ParticlePairs.unity").is_file():
    parser.error("The input project has no prepared particle scene.")
assets = project / "Assets"
assets.mkdir(parents=True)
for item in ("ParticlePairs", "ParticlePairs.meta", "ParticlePairs.unity", "ParticlePairs.unity.meta", "ParticleQA.meta"):
    src = source / "Assets" / item
    if src.is_dir():
        shutil.copytree(src, assets / item)
    else:
        shutil.copy2(src, assets / item)
scripts = assets / "ParticleQA"
scripts.mkdir()
for item in ("ParticleComparison.cs", "ParticleComparison.cs.meta"):
    shutil.copy2(source / "Assets/ParticleQA" / item, scripts / item)
refs = ["Unity.RenderPipelines.Core.Runtime", "Unity.RenderPipelines.Universal.Runtime"]
def write(path, data):
    path.write_text(json.dumps(data, indent=2) + "\n")
write(scripts / "NativePlayer.asmdef", {"name": "ParticleQA", "references": refs})
editor_scripts = scripts / "Editor"
editor_scripts.mkdir()
shutil.copy2(fixtures / "Particles~/Editor/ParticleNative.cs", editor_scripts)
write(editor_scripts / "Native.asmdef", {"name": "NativeParticleCapture", "includePlatforms": ["Editor"], "references": ["ParticleQA"] + refs})
settings = project / "ProjectSettings"
settings.mkdir()
for item in ("ProjectVersion.txt", "ProjectSettings.asset", "QualitySettings.asset", "GraphicsSettings.asset"):
    shutil.copy2(source / "ProjectSettings" / item, settings / item)
source_dependencies = json.loads((source / "Packages/packages-lock.json").read_text())["dependencies"]
package = source_dependencies["com.fieldwork.web-shader-bridge"]
if package["source"] != "local-tarball" or not package["version"].startswith("file:"):
    raise RuntimeError("Use a particle fixture prepared from a release tarball.")
release = source / "Packages" / package["version"][5:]
copied = [f for f in (assets / "ParticlePairs").rglob("*") if f.is_file()]
copied += [assets / "ParticlePairs.unity", scripts / "ParticleComparison.cs", *settings.iterdir()]
write(project / "native-inputs.json", {"source_tar_sha256": sha256(release.read_bytes()).hexdigest(),
      "copied_inputs": {f.relative_to(project).as_posix(): sha256(f.read_bytes()).hexdigest() for f in sorted(copied)}})
packages = project / "Packages"
packages.mkdir()
urp = json.loads((source / "Packages/packages-lock.json").read_text())["dependencies"]["com.unity.render-pipelines.universal"]["version"]
write(packages / "manifest.json", {"dependencies": {"com.unity.render-pipelines.universal": urp, "com.unity.modules.physics": "1.0.0",
      "com.unity.modules.particlesystem": "1.0.0", "com.unity.modules.imageconversion": "1.0.0"}})
def run(*command):
    subprocess.run(command, cwd=project, check=True, timeout=1800, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
images = {}
for mode in ("BuiltIn", "Urp"):
    run(args.editor.resolve(), "-batchmode", "-quit", "-projectPath", project, "-buildTarget", "WebGL", "-job-worker-count", "3",
        "-logFile", project / (mode + ".log"), "-executeMethod", "Fieldwork.WebShaderBridge.Verification.ParticleNative." + mode)
    if any(project.glob("frame-*.png")):
        raise RuntimeError("Unexpected frames left from another capture.")
    run("node", fixtures / "Browser~/smoke.mjs", project, "PARTICLE_CAPTURE")
    dest = project / ("frames-" + mode)
    dest.mkdir()
    log = project / "browser.log"
    frames = re.findall(r"^PARTICLE_NATIVE_FRAME (\d+) (.+?) visible=(\d+) shader=(.+?)\s*$", log.read_text(errors="replace"), re.M)
    extras = {"Unlit reverse subtract", "Unlit multiply camera fade", "Unlit premultiplied atlas", "Unlit premultiplied atlas camera fade"}
    if len(frames) != len(CASES | extras) or {row[1] for row in frames} != CASES | extras:
        raise RuntimeError("Incomplete native frames: " + mode)
    names = [(0, "Background")] + [(int(i), label) for i, label, visible, shader in frames]
    if {n for n, _ in names} != set(range(len(names))):
        raise RuntimeError("Missing native frame index: " + mode)
    captured = re.findall(r"^Field frame (\d+) at 0$", log.read_text(errors="replace"), re.M)
    if sorted(map(int, captured)) != sorted(i for i, _ in names):
        raise RuntimeError("The browser did not capture every native frame: " + mode)
    for i, label in names:
        (project / ("frame-" + str(i) + ".png")).replace(dest / (str(i) + ".png"))
    write(dest / "labels.json", frames)
    shutil.copy2(log, dest / "browser.log")
    images[mode] = {label: dest / (str(i) + ".png") for i, label in names}
    lock = json.loads((packages / "packages-lock.json").read_text())["dependencies"]
    if "com.fieldwork.web-shader-bridge" in lock:
        raise RuntimeError("Bridge present in native reference.")
def compare(left, right):
    with Image.open(left) as a, Image.open(right) as b:
        if a.size != (112, 112) or a.size != b.size:
            raise ValueError("Unexpected native frame dimensions.")
        return sum(max(abs(x-y) for x,y in zip(first, second)) > 4 for first, second in zip(a.convert("RGB").getdata(), b.convert("RGB").getdata()))
a, b = images["BuiltIn"], images["Urp"]
if set(a) != set(b):
    raise ValueError("Native frame labels changed between pipelines.")
result = {}
with (project / "native-particles.tsv").open("w", newline="") as f:
    table = csv.writer(f, delimiter="\t", lineterminator="\n")
    table.writerow(["case", "different_pixels", "builtin_image_sha256", "urp_image_sha256"])
    for case in a:
        result[case] = compare(a[case], b[case])
        table.writerow([case, result[case], sha256(a[case].read_bytes()).hexdigest(), sha256(b[case].read_bytes()).hexdigest()])
for case in ("Background", "Unlit Opaque", "Unlit Cutout", "Unlit Fade", "Unlit Additive", "Unlit Multiply", "Unlit reverse subtract", "Unlit premultiplied atlas"):
    if result[case] > 16:
        raise ValueError(case + " changed in the native comparison: " + str(result[case]))
for images in (a, b):
    if compare(images["Unlit reverse subtract"], images["Unlit Additive"]) < 100:
        raise ValueError("Reverse-subtract and additive reference images should look different.")
print("Compared " + str(len(result) - 1) + " native particle cases.")
