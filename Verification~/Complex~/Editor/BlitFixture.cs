using System;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static partial class ComplexFixture
    {
        public static void PrepareBlits()
        {
            ConfigurePipeline();
            if (Directory.Exists(Folder)) throw new Exception("PrepareBlits requires a fresh fixture.");
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            albedo = Texture("Weave"); normal = Texture("Normals", true); mask = Texture("Mask");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Camera").AddComponent<Camera>();
            var probe = new GameObject("Blit probe").AddComponent<BlitGallery>();
            probe.input = albedo; probe.noise = mask;
            probe.actual = new Material[3]; probe.reference = new Material[3];
            for (int i = 0; i < 2; i++)
            {
                string name = i == 0 ? "Analog" : "Digital";
                string path = "Assets/Upstream/Kino/" + name + "Glitch.shader";
                var candidate = Derived(path, "Desktop" + name, s => i == 0 ?
                    s.Replace("#pragma target 3.0", "#pragma target 4.5\n            #pragma only_renderers d3d11 metal") :
                    s.Replace("CGINCLUDE", "CGINCLUDE\n    #pragma only_renderers d3d11 metal"));
                probe.reference[i] = Make(name + "-reference", At(path));
                probe.actual[i] = Make(name + "-converted", candidate);
            }
            const string declaration = "Shader \"FieldTests/Array\" {\nProperties { _Array(\"Layers\",2DArray)=\"\" {} _Slice(\"Slice\",Float)=0 }\n";
            const string pass = "Pass {\nHLSLPROGRAM\n#pragma vertex vert_img\n#pragma fragment Paint\n#pragma target 3.5\n#pragma require 2darray\n" +
                "#if defined(SHADER_API_D3D11) && SHADER_TARGET >= 45\nStructuredBuffer<float4> _DesktopData;\n#endif\n" +
                "#include \"UnityCG.cginc\"\nUNITY_DECLARE_TEX2DARRAY(_Array);\nfloat _Slice;\n" +
                "half4 Paint(v2f_img i):SV_Target { return UNITY_SAMPLE_TEX2DARRAY(_Array,float3(i.uv,_Slice)); }\nENDHLSL\n}\n";
            string hdr = "SubShader { Tags { \"RenderPipeline\"=\"HDRenderPipeline\" }\n" + pass.Replace("target 3.5", "target 4.5") + "}\n";
            string shader = Folder + "/Layers.shader";
            File.WriteAllText(shader, declaration + hdr + "SubShader {\n" + pass + "}\n}");
            AssetDatabase.ImportAsset(shader, ImportAssetOptions.ForceSynchronousImport);
            var layered = Derived(shader, "DesktopLayers", s => s.Replace("#pragma target 3.5", "#pragma target 4.5\n#pragma only_renderers d3d11 metal"));
            var array = new Texture2DArray(8, 8, 2, TextureFormat.RGBA32, false);
            array.SetPixels(Enumerable.Repeat(Color.green, 64).ToArray(), 0);
            array.SetPixels(Enumerable.Repeat(new Color(.85f, .17f, .04f), 64).ToArray(), 1);
            array.Apply();
            AssetDatabase.CreateAsset(array, Folder + "/Layers.asset");
            probe.reference[2] = Make("Array-reference", At(shader)); probe.actual[2] = Make("Array-converted", layered);
            foreach (var m in new[] { probe.reference[2], probe.actual[2] }) { m.SetTexture("_Array", array); EditorUtility.SetDirty(m); }
            if (!EditorSceneManager.SaveScene(scene, Scene)) throw new IOException(Scene);
            SetWebScene(Scene);
            AssetDatabase.SaveAssets();
        }

        public static void VerifyBlits()
        {
            var audit = Audit.Run(new[] { Scene }, true, false);
            File.WriteAllText("blit-audit.txt", audit.Text);
            WebBuild.Check(audit);
            if (audit.recipe.entries.Count != 3) throw new Exception("Expected three conversions.\n" + audit.Text);
            WebBuild.Apply(audit);
        }

        public static void CheckGraphInputs()
        {
            if (!Urp) return;
            var pipeline = GraphicsSettings.defaultRenderPipeline;
            var color = pipeline.GetType().GetProperty("supportsCameraOpaqueTexture");
            var depth = pipeline.GetType().GetProperty("supportsCameraDepthTexture");
            var graph = At("Assets/Upstream/WaterURP/Water.shadergraph");
            var notes = new System.Collections.Generic.List<string>();
            bool oldColor = (bool)color.GetValue(pipeline), oldDepth = (bool)depth.GetValue(pipeline);
            try
            {
                color.SetValue(pipeline, false); depth.SetValue(pipeline, false);
                new GraphResources(new[] { pipeline }).Inspect(graph, notes);
                if (notes.Count != 2) throw new Exception("Expected scene color and depth advisories.");
                File.WriteAllLines("graph-inputs.txt", notes);
                notes.Clear();
                color.SetValue(pipeline, true); depth.SetValue(pipeline, true);
                new GraphResources(new[] { pipeline }).Inspect(graph, notes);
                if (notes.Count != 0) throw new Exception("Unexpected camera texture warning.");
            }
            finally { color.SetValue(pipeline, oldColor); depth.SetValue(pipeline, oldDepth); }
        }
    }
}
