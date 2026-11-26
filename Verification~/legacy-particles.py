import argparse
import csv
from hashlib import sha256
import json
import io
import zipfile
from pathlib import Path
import re
import shutil
import subprocess
import tarfile
from PIL import Image, ImageChops

parser = argparse.ArgumentParser(description="Check the legacy particle shaders bundled with Unity against a native URP Web player.")
parser.add_argument("--editor", type=Path, required=True)
parser.add_argument("--inputs", type=Path, required=True, help="An existing particle comparison project.")
parser.add_argument("--project", type=Path, required=True)
parser.add_argument("--package", type=Path, required=True)
parser.add_argument("--builtin-sources", type=Path, required=True, help="Unity 6000.0.65f1 Built-in shaders zip.")
args = parser.parse_args()
project, source, archive = args.project.resolve(), args.inputs.resolve(), args.package.resolve()
fixtures = Path(__file__).resolve().parent
if project.exists() and any(project.iterdir()):
    parser.error("Choose a short empty project directory.")
def write(path, data):
    path.write_text(json.dumps(data, indent=2) + "\n")
def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))
def digest(path):
    return sha256(path.read_bytes()).hexdigest()
def run(*command):
    subprocess.run(command, cwd=project, check=True, timeout=1500, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
def unity(method):
    print(method, flush=True)
    run(args.editor.resolve(), "-batchmode", "-quit", "-buildTarget", "WebGL", "-projectPath", project, "-job-worker-count", "2",
        "-logFile", project / (method + ".log"), "-executeMethod", "Fieldwork.WebShaderBridge.Verification." + method)
assets = project / "Assets"
assets.mkdir(parents=True)
for item in ("ParticlePairs", "ParticlePairs.meta", "ParticlePairs.unity", "ParticlePairs.unity.meta", "ParticleQA.meta"):
    path = source / "Assets" / item
    if path.is_dir():
        shutil.copytree(path, assets / item)
    else:
        shutil.copy2(path, assets / item)
player = assets / "ParticleQA"
player.mkdir()
for name in ("ParticleComparison.cs", "ParticleComparison.cs.meta"):
    shutil.copy2(source / "Assets/ParticleQA" / name, player / name)
shutil.copy2(fixtures / "LegacyParticles~/LegacyPipelineProbe.cs", player)
write(player / "Player.asmdef", {"name": "ParticleQA"})
native = player / "Editor"
native.mkdir()
shutil.copy2(fixtures / "LegacyParticles~/LegacyScene.cs", native)
write(native / "Native.asmdef", {"name": "LegacyParticleNative", "includePlatforms": ["Editor"], "references": ["ParticleQA"]})
settings = project / "ProjectSettings"
settings.mkdir()
for name in ("ProjectVersion.txt", "ProjectSettings.asset", "QualitySettings.asset", "GraphicsSettings.asset"):
    shutil.copy2(source / "ProjectSettings" / name, settings / name)
packages = project / "Packages"
packages.mkdir()
urp = load(source / "Packages/packages-lock.json")["dependencies"]["com.unity.render-pipelines.universal"]["version"]
dependencies = {"com.unity.render-pipelines.universal": urp, "com.unity.modules.particlesystem": "1.0.0",
                "com.unity.modules.imageconversion": "1.0.0", "com.unity.modules.physics": "1.0.0"}
write(packages / "manifest.json", {"dependencies": dependencies})
with tarfile.open(archive) as handle:
    package = json.load(handle.extractfile("package/package.json"))
name = package["name"]
legacy = ("Alpha Blended Premultiply", "Alpha Blended", "Multiply (Double)", "VertexLit Blended", "Additive (Soft)",
          "Multiply", "Additive", "Blend", "Anim Alpha Blended", "~Additive-Multiply")
mobile = ("Additive", "Multiply", "Alpha Blended", "VertexLit Blended")
expected_names = {"Legacy Shaders/Particles/" + n for n in legacy} | {"Mobile/Particles/" + n for n in mobile}

def difference(a, b, threshold):
    delta = ImageChops.difference(a.convert("RGB"), b.convert("RGB"))
    return sum(max(pixel) > threshold for pixel in delta.getdata())

def capture(stage):
    if any(project.glob("frame-*.png")):
        raise RuntimeError("Unexpected old capture.")
    run("node", fixtures / "Browser~/smoke.mjs", project, "PARTICLE_CAPTURE")
    log = (project / "browser.log").read_text(encoding="utf-8-sig", errors="replace")
    expected_stage = "native" if stage == "original" else "package"
    marker = "LEGACY_PLAYER " + expected_stage + " pipeline=UnityEngine.Rendering.Universal.UniversalRenderPipeline api=OpenGLES3"
    if [s for s in log.splitlines() if s.startswith("LEGACY_PLAYER ")] != [marker]:
        raise ValueError("The browser did not run the expected URP player: " + stage)
    labels = re.findall(r"^PARTICLE_NATIVE_FRAME (\d+) (.+?) visible=(\d+) shader=(.+?)$", log, re.M)
    indices = [int(row[0]) for row in labels]
    if sorted(indices) != list(range(1, len(labels) + 1)) or len({row[1] for row in labels}) != len(labels):
        raise RuntimeError("Invalid legacy frame labels.")
    observed = sorted(map(int, re.findall(r"^Field frame (\d+) at 0$", log, re.M)))
    if observed != [0, *sorted(indices)] or log.splitlines().count("PARTICLE_CAPTURE PASS OpenGLES3") != 1:
        raise RuntimeError("Missing native image or player result.")
    directory = project / stage
    directory.mkdir()
    shutil.copy2(project / "browser.log", directory)
    for i in observed:
        (project / f"frame-{i}.png").replace(directory / f"{i}.png")
    result = {}
    with Image.open(directory / "0.png") as empty:
        for i, label, visible, shader in labels:
            path = directory / (i + ".png")
            with Image.open(path) as image:
                if image.size != (112, 112) or difference(image, empty, 8) != int(visible):
                    raise ValueError("Unexpected reference pixels for " + label)
                magenta = sum(r > 225 and g < 40 and b > 225 for r, g, b in image.convert("RGB").getdata())
            result[label] = dict(frame=str(path.relative_to(project)), shader=shader, visible=int(visible),
                                 magenta=magenta, sha256=digest(path))
    return result

unity_sources = args.builtin_sources.resolve()
expected_digest = "4f17067c3ec969207d84a6bdfb7f3169b5e4e28326d6980b260b8ce3417fd1de"
if digest(unity_sources) != expected_digest:
    raise ValueError("Use the Built-in shader source download from Unity 6000.0.65f1.")
imports = project / "Library/LegacyParticleSources"
imports.mkdir(parents=True, exist_ok=True)
available = {}
with zipfile.ZipFile(unity_sources) as outer:
    inner = outer.read("build/BuiltinShaders/builtin_shaders.zip")
with zipfile.ZipFile(io.BytesIO(inner)) as official:
    for path in official.namelist():
        if not path.endswith(".shader") or "particle" not in path.lower():
            continue
        data = official.read(path)
        match = re.search(rb'^Shader\s+"([^"]+)"', data, re.M)
        if match:
            shader = match.group(1).decode()
            if shader in expected_names:
                (imports / (shader.replace("/", "_") + ".txt")).write_bytes(data)
                available[shader] = {"path": path, "sha256": sha256(data).hexdigest()}
if available.keys() != expected_names:
    raise ValueError("The official archive did not contain every expected shader.")
write(project / "legacy-sources.json", {"release_zip_sha256": expected_digest, "shaders": available})

unity("LegacyScene.Native")
originals = capture("original")
control = "Stock URP control"
native_control = originals.pop(control)
if native_control["shader"] != "Universal Render Pipeline/Particles/Unlit" or native_control["visible"] <= 100 or native_control["magenta"] > 16:
    raise ValueError("The stock URP particle control did not render.")
if originals.keys() != expected_names or any(label != row["shader"] for label, row in originals.items()):
    raise RuntimeError("The native player did not cover all expected legacy shaders.")
shutil.copy2(packages / "manifest.json", project / "native-manifest.json")
shutil.copy2(packages / "packages-lock.json", project / "native-packages-lock.json")
if name in load(project / "native-packages-lock.json")["dependencies"]:
    raise RuntimeError("Native legacy project contained the bridge or did not cover all original shaders.")
if urp != "17.0.4" or "6000.0.65f1" not in (settings / "ProjectVersion.txt").read_text():
    raise ValueError("Use Unity 6000.0.65f1 and URP 17.0.4 for the official source baseline.")
origins = list(csv.DictReader((project / "legacy-origins.tsv").read_text().splitlines(), delimiter="\t"))
official_case = "Legacy Shaders/Particles/Blend"
if len(origins) != len(expected_names) or {row["shader"] for row in origins} != expected_names:
    raise ValueError("Missing shader origin.")
if any(row["source"] != ("Unity source archive" if row["shader"] == official_case else "Editor") for row in origins):
    raise ValueError("Unexpected stock shader source.")
web = (project / "Players/Web").resolve()
saved = (project / "Players/Native").resolve()
if web.parent != (project / "Players").resolve() or saved.parent != web.parent or saved.exists():
    raise ValueError("Unexpected native player output.")
web.rename(saved)
materials = assets / "LegacyCases"
sources = {file.name:digest(file) for file in materials.glob("*.mat")}
if len(sources) != len(expected_names):
    raise ValueError("Missing legacy source materials.")
shutil.copy2(archive, packages / archive.name)
dependencies[name] = "file:" + archive.name
write(packages / "manifest.json", {"dependencies": dependencies})
editor = assets / "LegacyAudit"
editor.mkdir()
shutil.copy2(fixtures / "LegacyParticles~/LegacyAudit.cs", editor)
write(editor / "Audit.asmdef", {"name": "Fieldwork.WebShaderBridge.Verification", "includePlatforms": ["Editor"],
      "references": ["LegacyParticleNative", "ParticleQA", "Fieldwork.WebShaderBridge.Editor", "Fieldwork.WebShaderBridge"]})
unity("LegacyAudit.Check")
with (project / "legacy-audit.tsv").open(encoding="utf-8-sig") as table:
    audit = list(csv.DictReader(table, delimiter="\t"))
if len(audit) != len(originals) or {r["shader"] for r in audit} != expected_names:
    raise ValueError("Incomplete legacy shader audit.")
for row in audit:
    if row["decision"] not in ("blocked", "original", "copy"):
        raise ValueError("Unknown audit decision.")
    if row["shader"] == official_case:
        path = (project / row["source_path"]).resolve()
        if path.parent != materials.resolve() or digest(path) != available[official_case]["sha256"]:
            raise ValueError("The imported shader does not match Unity's source.")
    elif row["source_path"] not in ("Resources/unity_builtin_extra", "Library/unity default resources"):
        raise ValueError("Expected an Editor shader for " + row["shader"])
admitted = {r["shader"] for r in audit if r["decision"] != "blocked"}
if not admitted or originals["Legacy Shaders/Particles/Additive"]["visible"] <= 100:
    raise ValueError("No usable legacy particle control.")
applied = list(csv.DictReader((project / "legacy-applied.tsv").read_text().splitlines(), delimiter="\t"))
if len(applied) != len(admitted) or {r["shader"]: r["decision"] for r in applied} != {r["shader"]: r["decision"] for r in audit if r["shader"] in admitted}:
    raise ValueError("The final recipe did not match the reviewed decisions.")
generated = capture("package")
package_control = generated.pop(control)
with Image.open(project / native_control["frame"]) as a, Image.open(project / package_control["frame"]) as b:
    if package_control["shader"] != native_control["shader"] or package_control["visible"] <= 100 or package_control["magenta"] > 16 or difference(a, b, 4) > 16:
        raise ValueError("The stock control changed after installing the bridge.")
with Image.open(project / "original/0.png") as a, Image.open(project / "package/0.png") as b:
    if difference(a, b, 4) > 16:
        raise ValueError("The control background changed between players.")
if generated.keys() != admitted:
    raise ValueError("Some admitted shaders did not appear in the player.")
entries = []
for record in audit:
    label = record["shader"]
    native = originals[label]
    usable = native["visible"] > 100 and native["magenta"] <= 16
    diff = None
    if label in generated:
        with Image.open(project / native["frame"]) as before, Image.open(project / generated[label]["frame"]) as after:
            diff = difference(before, after, 4)
        frame = generated[label]
        if record["decision"] == "original" and frame["shader"] != label:
            result = "changed original shader"
        elif not usable or frame["visible"] <= 100 or frame["magenta"] > 16:
            result = "accepted unusable shader"
        elif diff > 16:
            result = "changed appearance"
        else:
            result = "preserved"
    else:
        result = "blocked working shader" if usable else "needs fallback"
    entries.append(dict(**record, native=native, package=generated.get(label), different_pixels=diff, result=result))
if {f.name: digest(f) for f in materials.glob("*.mat")} != sources:
    raise ValueError("A source material changed.")
lock = load(packages / "packages-lock.json")["dependencies"][name]
if lock["source"] != "local-tarball" or lock["version"] != dependencies[name]:
    raise ValueError("Unexpected package install.")
write(project / "legacy-results.json", dict(archive_sha256=digest(archive), version=package["version"], urp=urp,
      source_materials=sources, editor="6000.0.65f1", origins=origins, applied=applied, controls=[native_control, package_control],
      result="pass" if all(r["result"] in ("preserved", "needs fallback") for r in entries) else "regression", cases=entries))
for case in entries:
    print(case["shader"], case["result"], flush=True)
if any(r["result"] not in ("preserved", "needs fallback") for r in entries):
    raise RuntimeError("Legacy particle audit disagrees with the native player.")
