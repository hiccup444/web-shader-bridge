import argparse
import csv
from hashlib import sha256
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile
import sys
import xml.etree.ElementTree as ET

sys.dont_write_bytecode = True
from integrity import check_sources

p = argparse.ArgumentParser(description="Install the tarball in a disposable shader fixture project.")
p.add_argument("--editor",required=True,type=Path)
p.add_argument("--editor-version",default="6000.0.65f1")
p.add_argument("--urp-version",default="17.0.4")
p.add_argument("--package",required=True,type=Path)
p.add_argument("--data",required=True,type=Path)
p.add_argument("--project",required=True,type=Path)
p.add_argument("--pipeline",required=True,choices=("builtin","urp"))
p.add_argument("--suite",choices=("gallery","field","presets","blit","sprite","instances","avatars","community","text"),default="gallery")
p.add_argument("--actions",nargs="+",choices=("prepare","verify","build","tests","corpus","stress","graph","windows","community","text-import"),
               default=("prepare","verify","build","tests"))
args=p.parse_args()
project=args.project.resolve()
archive=args.package.resolve()
editor=args.editor.resolve()
if args.suite in ("sprite","instances") and args.pipeline!="urp":
    p.error("The selected fixture uses a URP renderer.")
if args.suite == "avatars" and args.pipeline != "builtin": p.error("The avatar shaders use Built-in forward passes.")
if "community" in args.actions and args.suite != "community": p.error("Use --suite community for the community matrix.")
if "text-import" in args.actions and args.suite != "text": p.error("Use --suite text to import TextMesh Pro resources.")
if "windows" in args.actions and args.suite not in ("gallery","presets","avatars","community"):
    p.error("The Windows identity probe is available in gallery, presets and avatars.")
identity={"suite":args.suite,"pipeline":args.pipeline,"editor":args.editor_version}
marker=project/"fixture-project.json"
if project.exists() and any(project.iterdir()) and (not marker.exists() or json.loads(marker.read_text())!=identity):
    p.error("Choose an empty project directory or the existing directory for this fixture.")
if (project/"shader-inputs.json").exists(): check_sources(project)
project.mkdir(parents=True,exist_ok=True)
marker.write_text(json.dumps(identity,indent=2))
packages=project/"Packages"
packages.mkdir(exist_ok=True)
settings=project/"ProjectSettings"
settings.mkdir(exist_ok=True)
(settings/"ProjectVersion.txt").write_text("m_EditorVersion: "+args.editor_version+"\n")
digest=sha256(archive.read_bytes()).hexdigest()
with tarfile.open(archive) as release:
    manifest=json.load(release.extractfile("package/package.json"))
    if args.suite == "community":
        (project/"community-cases.tsv").write_bytes(release.extractfile("package/Verification~/RealShaders~/community-cases.tsv").read())
    prefix="package/Verification~/Complex~/"
    fixture=project/"Assets/ComplexVerification"
    for member in release:
        source_prefix = prefix
        if args.suite == "text" and member.name.startswith("package/Verification~/Text~/"):
            source_prefix = "package/Verification~/Text~/"
        if not member.isfile() or not member.name.startswith(source_prefix): continue
        name=Path(member.name[len(source_prefix):])
        if name.is_absolute() or ".." in name.parts: raise ValueError(member.name)
        file=fixture/name
        file.parent.mkdir(parents=True,exist_ok=True)
        file.write_bytes(release.extractfile(member).read())
local_name=manifest["name"]+"-"+manifest["version"]+"-"+digest[:10]+".tgz"
shutil.copy2(archive,packages/local_name)
deps={manifest["name"]:"file:"+local_name,"com.unity.test-framework":"1.6.0"}
if args.suite == "text":
    deps["com.unity.ugui"] = "2.0.0"
    for definition in fixture.rglob("*.asmdef"):
        assembly = json.loads(definition.read_text())
        assembly["references"] += ["Unity.TextMeshPro", "UnityEngine.UI"]
        definition.write_text(json.dumps(assembly, indent=2))
for module in ("physics","ui","imageconversion","terrain","particlesystem"):
    deps["com.unity.modules."+module]="1.0.0"

data=args.data.resolve()
def copy(source,target):
    shutil.copytree(source,target,dirs_exist_ok=True)
def embed(key,name,sub=""):
    folder=packages/name
    copy(data/"upstream"/key/sub,folder)
    (folder/"package.json").write_text(json.dumps({"name":name,"displayName":key+" shader fixture","version":"0.0.1"}))
source=project/"Assets/Upstream"
if args.suite == "community":
    copy(data/"upstream/bokeh/Assets/Kino/Bokeh/Shader",source/"Bokeh")
    copy(data/"upstream/uiext/Runtime/Resources/Shaders",source/"UIExtensions")
    if args.pipeline == "builtin":
        copy(data/"upstream/mochie/Mochie",source/"Mochie")
    else:
        copy(data/"upstream/nilo",source/"Nilo")
        copy(data/"upstream/noise/Assets/Catalog",source/"Noise")
        embed("noise","jp.keijiro.noiseshader","Packages/jp.keijiro.noiseshader")
if args.suite == "avatars":
    copy(data/"upstream/poi/_PoiyomiShaders/Shaders",source/"Poiyomi")
for original,dest in {"uts/Assets/Toon/Shader":"UTS2","tri/Assets/Triplanar/Shaders":"Triplanar",
        "sprite/Assets/Stylized Water/Shaders":"WaterBuiltIn","grass/Assets":"Grass","glitch/Assets/Kino/Glitch/Shader":"Kino",
        "toon/Assets":"Roystan"}.items():
    copy(data/"upstream"/original,source/dest)
embed("ui","com.coffee.ui-effect","Packages/src")
if args.suite=="blit": embed("mask","com.coffee.softmask-for-ugui","Packages/src")
if args.pipeline=="urp":
    deps["com.unity.render-pipelines.universal"]=args.urp_version
    embed("delt","com.deltation.toon-shader","Packages/com.deltation.toon-shader")
    embed("cyan","com.cyanilux.shadergraph-customlighting")
    copy(data/"upstream/water/Assets/Shaders",source/"WaterURP")
if args.suite in ("presets","instances"):
    for key in (("delt","water") if args.pipeline=="urp" else ("tri","sprite")):
        copy(data/"presets"/key,project/"Assets/UpstreamPresets"/key)
(packages/"manifest.json").write_text(json.dumps({"dependencies":deps,"testables":[manifest["name"]]},indent=2))
print("Release SHA-256",digest,flush=True)
suffix={"gallery":"","field":"Field","presets":"Presets","blit":"Blits","sprite":"Sprites","instances":"Instances","avatars":"Avatars",
        "community":"Community","text":"Text"}[args.suite]
methods={"prepare":"Prepare"+suffix,"verify":"Verify"+suffix,"build":"BuildField" if args.suite=="field" else "Build",
         "corpus":"Corpus","stress":"Stress","graph":"CheckGraphInputs","windows":"Windows","community":"CommunityMatrix","text-import":"ImportText"}
for action in args.actions:
    report_name = {"tests": "tests.xml", "stress": "variant-matrix.tsv", "corpus": "shader-corpus.tsv", "community": "community-results.tsv"}.get(action)
    if report_name:
        report = project / report_name
        report.unlink(missing_ok=True)
    cmd=[str(editor),"-batchmode","-projectPath",str(project),"-job-worker-count","4","-buildTarget",
         "Win64" if action=="windows" else "WebGL","-logFile",str(project/(action+".log"))]
    if action=="tests":
        cmd += ["-runTests","-testPlatform","EditMode","-assemblyNames","Fieldwork.WebShaderBridge.Editor.Tests",
                "-testResults",str(project/"tests.xml")]
    else:
        cmd += ["-quit","-executeMethod","Fieldwork.WebShaderBridge.Verification.ComplexFixture."+methods[action]]
    print(action,flush=True)
    subprocess.run(cmd,cwd=project,check=True,creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0))
    if action == "text-import":
        essentials = Path((project / "text-essentials-path.txt").read_text())
        with tarfile.open(essentials) as resources:
            members = {m.name.strip("./"): m for m in resources if m.isfile()}
            for key, member in members.items():
                if not key.endswith("/pathname"): continue
                relative = Path(resources.extractfile(member).read().decode().strip("\r\n\0"))
                if relative.parts[:2] != ("Assets", "TextMesh Pro") or ".." in relative.parts: continue
                asset = project / relative
                prefix = key[:-len("pathname")]
                asset.parent.mkdir(parents=True, exist_ok=True)
                if prefix + "asset" in members:
                    asset.write_bytes(resources.extractfile(members[prefix + "asset"]).read())
                else:
                    asset.mkdir(exist_ok=True)
                if prefix + "asset.meta" in members:
                    Path(str(asset) + ".meta").write_bytes(resources.extractfile(members[prefix + "asset.meta"]).read())
    if action == "tests":
        run = ET.parse(report).getroot()
        cases = list(run.iter("test-case"))
        if run.get("result") != "Passed" or not cases or any(case.get("result") != "Passed" for case in cases):
            raise RuntimeError("Edit Mode tests did not all pass. See " + str(report))
    if action == "community":
        with (project/"community-cases.tsv").open(encoding="ascii") as stream:
            expected = {(r["shader"],r["keywords"],r["pass"]):r["expected"] for r in csv.DictReader(stream, delimiter="\t")
                        if r["pipeline"] in ("both", args.pipeline)}
        with report.open(encoding="utf-8-sig") as stream:
            rows = list(csv.DictReader(stream, delimiter="\t"))
        actual = {(r["shader"],r["keywords"],r["pass"]):r["decision"] for r in rows}
        if not expected or actual != expected or len(actual) != len(rows):
            raise RuntimeError("Community results differ from the pinned cases. See " + str(report))
    if action in ("corpus", "stress"):
        with report.open(encoding="utf-8-sig", newline="") as stream:
            rows = list(csv.DictReader(stream, delimiter="\t"))
        variant = "variant" if action == "corpus" else "keywords"
        expected_count = {"corpus": {"builtin": 58, "urp": 95}, "stress": {"builtin": 344, "urp": 432}}[action][args.pipeline]
        unique = {(r["shader"], r[variant]) for r in rows}
        if len(rows) != expected_count or len(unique) != len(rows):
            raise RuntimeError(f"Expected {expected_count} distinct shader variants. See {report}")
        for row in rows:
            if row["expected"] not in ("keep", "convert", "fallback", "declared-fallback") or row["decision"] != row["expected"]:
                raise RuntimeError(f"{row['shader']} [{row[variant]}]: expected {row['expected']}, got {row['decision']}. See {report}")
    check_sources(project, initial=action=="prepare")
    if action=="windows" and os.name=="nt":
        player=project/"Players/Windows/Gallery.exe"
        subprocess.run([str(player),"-batchmode","-force-d3d11","-logFile",str(project/"windows-player.log")],cwd=project,
                       check=True,timeout=120,creationflags=subprocess.CREATE_NO_WINDOW)
