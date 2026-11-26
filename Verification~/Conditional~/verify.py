import argparse
from hashlib import sha256
import json
import os
from pathlib import Path
import subprocess

parser = argparse.ArgumentParser()
parser.add_argument("--editor", type=Path, required=True)
parser.add_argument("--package", type=Path, required=True)
parser.add_argument("--project", type=Path, required=True)
parser.add_argument("--output", type=Path, required=True)
args = parser.parse_args()
p = args.project.resolve()
archive = args.package.resolve()
d = args.output.resolve()
d.mkdir(parents=True, exist_ok=True)
browser = Path(__file__).resolve().parents[1] / "Browser~" / "smoke.mjs"
if p.exists() and any(p.iterdir()):
    raise SystemExit("Choose an empty project directory for the independent player.")
package_bytes = archive.read_bytes()
digest = sha256(package_bytes).hexdigest()
a=p/"Assets"
for folder in ("Cases","Editor"): (a/folder).mkdir(parents=True,exist_ok=True)
for folder in ("ProjectSettings","Packages"): (p/folder).mkdir(exist_ok=True)
v=p/"ProjectSettings/ProjectVersion.txt"
if not v.exists(): v.write_text("m_EditorVersion: 6000.0.65f1\n")
cases={
    "Gles":"#if defined(SHADER_API_GLES3)",
    "Desktop":"#if defined(SHADER_API_D3D11)",
    "NestedComparison":"#define LEVEL 3\n#if !((LEVEL >= 2) && (LEVEL != 4))",
    "Elif":"#if 0\n#elif defined(SHADER_API_GLES3) && (1 < 2)",
    "BitAndOn":"#define FLAGS 6\n#if ((FLAGS & 2) != 0)",
    "BitAndOff":"#define FLAGS 4\n#if ((FLAGS & 2) != 0)",
    "Function":"#define FEATURE(x) ((x) > 2)\n#if FEATURE(3)",
    "Include":"#include \"Selector.cginc\"\n#if defined(PROBE_HIGH)",
    "FunctionOff":"#define FEATURE(x) ((x) > 2)\n#if FEATURE(1)",
    "Shift":"#define FLAGS 3\n#if (FLAGS << 2) == 12",
    "ArithmeticOff":"#define X 4\n#if X * 2 + 1 < 8",
    "NestedMacro":"#define MASK 6\n#define SET(x, y) (((x) & (y)) != 0)\n#define FEATURE(x) SET(MASK, x)\n#if FEATURE(2)",
    "IncludeOff":"#include \"Selector.cginc\"\n#if PROBE_HIGH == 0",
    "HeaderMask":"#include_with_pragmas \"Restricted.hlsl\"\n#if 0",
    "HeaderOff":"#include_with_pragmas \"Allowed.hlsl\"\n#if 0",
    "Concatenated":"#define FLAG_HIGH 1\n#define FLAG(x) FLAG_ ## x\n#if FLAG(HIGH)",
    "Continued":"#if defined(SHADER_API_GLES3) && \\\n    !defined(SHADER_API_D3D11)",
    'LocalOff': '#pragma shader_feature_local _ FLAG\n#if defined(FLAG)',
    'LocalOn': '#pragma shader_feature_local _ FLAG\n#if defined(FLAG)',
    'MultiOff': '#pragma multi_compile _ FLAG\n#if defined(FLAG)',
    'MultiOn': '#pragma multi_compile _ FLAG\n#if defined(FLAG)',
    'Fragment': '#if defined(SHADER_STAGE_FRAGMENT)',
    'Vertex': '#if defined(SHADER_STAGE_VERTEX)',
    'Unsigned': '#if -1 < 1u',
    'StageUnknown': '#if defined(SHADER_STAGE_MESH)',
    'Complement': '#define MASK 4\n#if (~MASK & 1) == 1',
    'Division': '#if (10 / 2 - 2 * 2) == 1',
    'AppendFlag': '#define A_1 1\n#define X(n) A_##n\n#if X(1)',
    'LocalInverse': '#pragma shader_feature_local _ FLAG\n#if !defined(FLAG)',
    'FalseWithKeyword': '#pragma shader_feature_local _ FLAG\n#if 0',
    'NotDeclared': '#if defined(MADE_UP_TEST_KEYWORD)',
    'ConstantComparison': '#pragma shader_feature_local _ FLAG\n#if FLAG == 5',
    'Contradiction': '#pragma shader_feature_local _ FLAG\n#if defined(FLAG) && !defined(FLAG)',
    'BothExclusive': '#pragma multi_compile A B\n#if defined(A) && defined(B)',
    'Either': '#pragma multi_compile A B\n#if defined(A) || defined(B)',
    'UnknownNegated': '#if !defined(MADE_UP_TEST_KEYWORD)',
    'StageInverse': '#if !defined(SHADER_STAGE_VERTEX)',
    'FragmentInverse': '#if !defined(SHADER_STAGE_FRAGMENT)',
    'TwoStages': '#if defined(SHADER_STAGE_VERTEX) || defined(SHADER_STAGE_FRAGMENT)',
}
common='''Shader "Fieldwork/Conditional/NAME" { SubShader { Pass {
CGPROGRAM
#pragma vertex vert_img
#pragma fragment Frag
#pragma target 3.0
BODY
#include "UnityCG.cginc"
float4 Frag(v2f_img p) : SV_Target { return float4(COLOR, 0, 1); }
ENDCG
} } FALLBACK }
'''
(a/"Cases/Selector.cginc").write_text("#define PROBE_HIGH 1\n")
(a/"Cases/Restricted.hlsl").write_text("#pragma only_renderers d3d11\n")
(a/"Cases/Allowed.hlsl").write_text("#if defined(SHADER_API_D3D11)\n#pragma only_renderers d3d11\n#endif\n")
(a/"Cases/Green.shader").write_text(common.replace("NAME","Green").replace("BODY","").replace("COLOR","0,1").replace("FALLBACK","Fallback Off"))
for name,opening in cases.items():
    (a/"Cases"/(name+".shader")).write_text(common.replace("NAME",name).replace("BODY",opening+"\n#pragma only_renderers d3d11\n#endif")
        .replace("COLOR","1,0").replace("FALLBACK",'Fallback "Fieldwork/Conditional/Green"'))
fallback = 'Fallback "Fieldwork/Conditional/Green"'
geometry = common.replace("NAME", "Geometry").replace("COLOR", "1,0").replace("FALLBACK", fallback)
geometry = geometry.replace("BODY", "#pragma geometry G").replace("float4 Frag",
    "[maxvertexcount(3)] void G(triangle v2f_img v[3], inout TriangleStream<v2f_img> s) "
    "{ s.Append(v[0]); s.Append(v[1]); s.Append(v[2]); }\nfloat4 Frag")
(a / "Cases/Geometry.shader").write_text(geometry)
tess = geometry.replace("/Geometry", "/Tessellation").replace("#pragma geometry G", "#pragma hull Hull\n#pragma domain Domain")
start, end = tess.index("[maxvertexcount"), tess.index("float4 Frag")
tess = tess[:start] + """
struct T { float edge[3] : SV_TessFactor; float inside : SV_InsideTessFactor; };
T Factors(InputPatch<v2f_img,3> v) { T t; t.edge[0]=t.edge[1]=t.edge[2]=t.inside=1; return t; }
[domain("tri")][partitioning("integer")][outputtopology("triangle_cw")][outputcontrolpoints(3)][patchconstantfunc("Factors")]
v2f_img Hull(InputPatch<v2f_img,3> v, uint i : SV_OutputControlPointID) { return v[i]; }
[domain("tri")] v2f_img Domain(T t, const OutputPatch<v2f_img,3> v, float3 b : SV_DomainLocation)
{ v2f_img o; o.pos = v[0].pos*b.x + v[1].pos*b.y + v[2].pos*b.z; o.uv = 0; return o; }
""" + tess[end:]
(a / "Cases/Tessellation.shader").write_text(tess)
donor = common.replace("NAME", "DuplicateDonor").replace("FALLBACK", "Fallback Off")
body = donor[donor.index("Pass {"):donor.index("} }") + 1].replace("Pass {", 'Pass { Name "COLOR" Cull Off ZWrite Off ZTest Always Blend One One')
first = body.replace("BODY", "#pragma multi_compile _ FIRST").replace("float4(COLOR", "float4(0,1")
last = body.replace("BODY", "#pragma multi_compile _ LAST").replace("return float4(COLOR, 0, 1);",
    "\n#ifdef LAST\nreturn float4(1,0,0,1);\n#else\nreturn float4(0,0,1,1);\n#endif\n")
(a / "DuplicateDonor.shader").write_text('Shader "Fieldwork/Conditional/DuplicateDonor" { SubShader {\n' + first + last + " } }")
(a / "Cases/Duplicate.shader").write_text('Shader "Fieldwork/Conditional/Duplicate" { SubShader { UsePass "Fieldwork/Conditional/DuplicateDonor/COLOR" } }')
extra = {"Geometry": "fallback", "Tessellation": "fallback", "Duplicate": "primary"}
(a/"ConditionalPlayer.cs").write_text('''using UnityEngine;
using System.Collections;
public class ConditionalPlayer : MonoBehaviour
{
    public Material[] materials;
    static Color32 DrawMesh(Material material, RenderTexture target, Texture2D sample)
    {
        var cameraObject=new GameObject("Mesh pass camera");
        var camera=cameraObject.AddComponent<Camera>();
        camera.enabled=false;
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=Color.black;
        camera.cullingMask=1<<29;
        camera.orthographic=true;
        camera.orthographicSize=1;
        camera.transform.position=new Vector3(0,0,-2);
        camera.targetTexture=target;
        var meshObject=new GameObject("Mesh pass probe",typeof(MeshFilter),typeof(MeshRenderer));
        meshObject.layer=29;
        var mesh=new Mesh();
        mesh.vertices=new[]{new Vector3(-1,-1,0),new Vector3(1,-1,0),new Vector3(0,1,0)};
        mesh.triangles=new[]{0,1,2};
        mesh.RecalculateBounds();
        meshObject.GetComponent<MeshFilter>().sharedMesh=mesh;
        meshObject.GetComponent<MeshRenderer>().sharedMaterial=material;
        camera.Render();
        RenderTexture.active=target;
        sample.ReadPixels(new Rect(8,8,1,1),0,0);
        var color=sample.GetPixels32()[0];
        camera.targetTexture=null;
        Destroy(cameraObject); Destroy(meshObject); Destroy(mesh);
        return color;
    }

    IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(1);
        bool ok=true;
        foreach (var m in materials)
        {
            var rt=RenderTexture.GetTemporary(16,16,0);
            var old=RenderTexture.active;
            var read=new Texture2D(1,1);
            int count=m.name=="Duplicate"?m.passCount:1;
            for (int i=0;i<count;i++)
            {
                RenderTexture.active=rt; GL.Clear(true,true,Color.black);
                Graphics.Blit(Texture2D.whiteTexture,rt,m,i);
                RenderTexture.active=rt;
                read.ReadPixels(new Rect(8,8,1,1),0,0);
                Color32 c=read.GetPixels32()[0];
                string outcome=c.r>250 && c.g<3 && c.b<3?"primary":c.g>250 && c.r<3 && c.b<3?"fallback":"other";
                ok &= outcome!="other";
                if (m.name=="Duplicate")
                {
                    Debug.Log("USEPASS_PIXEL "+i+" "+c);
                    ok &= i==count-1?outcome=="primary":outcome=="fallback";
                }
                if (i==count-1) Debug.Log("COND READ "+m.name+" "+outcome);
            }
            if (m.name=="Duplicate")
            {
                var meshColor=DrawMesh(m,rt,read);
                Debug.Log("USEPASS_MESH "+meshColor);
                ok &= meshColor.r>250 && meshColor.b<3 && (count==1?meshColor.g<3:meshColor.g>250);
            }
            Destroy(read); RenderTexture.active=old; RenderTexture.ReleaseTemporary(rt);
        }
        Debug.Log("COND_NATIVE "+(ok?"PASS ":"FAIL ")+SystemInfo.graphicsDeviceType);
    }
}
''')
(a/"Editor/ConditionalBuild.cs").write_text('''using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using System;
using System.IO;
using System.Linq;
public static class ConditionalBuild
{
    public static void Run()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        new GameObject("Camera").AddComponent<Camera>();
        var probe=new GameObject("Pass comparison").AddComponent<ConditionalPlayer>();
        probe.materials=Directory.GetFiles("Assets/Cases","*.shader").OrderBy(x=>x).Select(path=>{
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(path.Replace('\\\\','/'));
            var mat=new Material(shader);
            if ((shader.name.EndsWith("/LocalOn") || shader.name.EndsWith("/MultiOn"))) mat.EnableKeyword("FLAG");
            if (shader.name.EndsWith("/Duplicate")) mat.EnableKeyword("LAST");
            AssetDatabase.CreateAsset(mat, Path.ChangeExtension(path,"mat"));
            return mat;
        }).ToArray();
        EditorSceneManager.SaveScene(scene,"Assets/Cases.unity");
        PlayerSettings.WebGL.compressionFormat=WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.template="APPLICATION:Minimal";
        var r=BuildPipeline.BuildPlayer(new[]{"Assets/Cases.unity"},"Players/Web",BuildTarget.WebGL,BuildOptions.None);
        if(r.summary.result!=BuildResult.Succeeded || r.summary.totalErrors!=0) throw new Exception("Native build failed");
    }
}
''')
env=dict(os.environ)
env.setdefault("WEB_SHADER_ANGLE", "d3d11")
def unity(method):
    cmd=[str(args.editor),"-batchmode","-quit","-buildTarget","WebGL","-projectPath",str(p),
        "-job-worker-count","2","-executeMethod",method,"-logFile",str(p/(method+".log"))]
    subprocess.run(cmd,env=env,timeout=1100,creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),check=True)
if not (p/"browser.log").exists():
    (p/"Packages/manifest.json").write_text(json.dumps({"dependencies":{}}))
    unity("ConditionalBuild.Run")
    subprocess.run(["node",str(browser),str(p),"COND_NATIVE"],env=env,timeout=180,check=True)
(p/"Packages"/archive.name).write_bytes(package_bytes)
(p/"Packages/manifest.json").write_text(json.dumps({"dependencies":{"com.fieldwork.web-shader-bridge":"file:"+archive.name}}))
editor=a/"Review/Editor"
editor.mkdir(parents=True,exist_ok=True)
(editor/"Review.asmdef").write_text(json.dumps(dict(name="Fieldwork.WebShaderBridge.Verification",includePlatforms=["Editor"],references=["Fieldwork.WebShaderBridge.Editor","Fieldwork.WebShaderBridge"])))
(editor/"ConditionalReview.cs").write_text('''using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Fieldwork.WebShaderBridge.Editor;
public static class ConditionalReview
{
    public static void Run()
    {
        using var compiler=new WebCompiler(false);
        var rows=new List<string>();
        foreach(var f in Directory.GetFiles("Assets/Cases","*.shader"))
        {
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(f.Replace('\\\\','/'));
            var selected=new HashSet<string>();
            var issue=compiler.Check(shader,shader.name.EndsWith("/LocalOn") || shader.name.EndsWith("/MultiOn") ? new[]{"FLAG"} : shader.name.EndsWith("/Duplicate") ? new[]{"LAST"} : Array.Empty<string>(),selectedFallbacks:selected);
            rows.Add(Path.GetFileNameWithoutExtension(f)+"\\t"+(issue!=null?"review":selected.Count==0?"primary":"fallback"));
        }
        File.WriteAllLines("condition-audit.tsv",rows);
    }
}
''')
unity("ConditionalReview.Run")
readback={l.split()[2]:l.split()[3] for l in (p/"browser.log").read_text().splitlines() if l.startswith("COND READ ")}
review=dict(l.split("\t") for l in (p/"condition-audit.tsv").read_text().splitlines())
assert set(readback)==set(cases)|set(extra)|{"Green"} and set(review)==set(readback)
assert readback["Green"]=="fallback" and review["Green"]=="primary"
out={name:dict(browser=readback[name],audit=review[name]) for name in sorted(set(cases) | set(extra))}
assert sha256((p/"Packages"/archive.name).read_bytes()).hexdigest() == digest
record=dict(archive_sha256=digest,editor="6000.0.65f1",native_player_has_bridge=False,green_control_drawn=True,conditions=out, duplicate_pass_pixels=[line for line in (p/"browser.log").read_text().splitlines() if line.startswith(("USEPASS_PIXEL ", "USEPASS_MESH "))])
(d/"conditional-native.json").write_text(json.dumps(record,indent=2))
print(json.dumps(out),flush=True)
if any(row["browser"] != row["audit"] for row in out.values()) or any(readback[k] != v for k, v in extra.items()):
    raise SystemExit("The audit disagrees with the native WebGL player.")
