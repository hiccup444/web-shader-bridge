using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static partial class ComplexFixture
    {
        const string Uts = "Assets/Upstream/UTS2/";
        const string Delt = "Packages/com.deltation.toon-shader/Assets/DELTation/ToonShader/Shaders/";
        const string Cyan = "Packages/com.cyanilux.shadergraph-customlighting/Examples/";
        const string Simple = "Packages/com.unity.render-pipelines.universal/Shaders/SimpleLit.shader";
        static bool Urp => Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime") != null;
        static void ConfigurePipeline()
        {
            if (!Urp || GraphicsSettings.defaultRenderPipeline) return;
            var type = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime", true);
            var data = ScriptableObject.CreateInstance("UniversalRendererData");
            AssetDatabase.CreateAsset(data, "Assets/Renderer.asset");
            var asset = (RenderPipelineAsset)type.GetMethod("Create", new[] { data.GetType().BaseType }).Invoke(null, new object[] { data });
            AssetDatabase.CreateAsset(asset, "Assets/Pipeline.asset");
            GraphicsSettings.defaultRenderPipeline = asset;
            AssetDatabase.SaveAssets();
        }

        static void SetWebScene(string path)
        {
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
        }

        public static void Survey()
        {
            ConfigurePipeline();
            var paths = new List<string> { Uts+"Toon_DoubleShadeWithFeather.shader", Uts+"Toon_DoubleShadeWithFeather_Clipping.shader",
                Uts+"Tess/Toon_DoubleShadeWithFeather_Tess.shader" };
            if (Urp) paths.AddRange(new[] {Delt+"ToonShader.shader", Delt+"ToonShaderLite.shader",Delt+"Fur/ToonShaderFur.shader",
                Cyan+"Toon.shadergraph",Cyan+"ShadowReceiver.shadergraph",Simple});
            var compiler = new WebCompiler(Urp);
            var results = new List<string>();
            foreach (string path in paths)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (!shader) throw new Exception("Shader import failed: " + path);
                var keys = new[] { "_NORMALMAP", "_FRESNEL", "_SPECULAR", "_ALPHATEST_ON", "_EMISSIVE_SIMPLE", "_OUTLINE_NML" }
                    .Where(k => shader.keywordSpace.FindKeyword(k).isValid).ToArray();
                var data = ShaderUtil.GetShaderData(shader);
                string pp = string.Join(", ", Enumerable.Range(0, data.SerializedSubshaderCount).Select(i =>
                {
                    var sub = data.GetSerializedSubshader(i);
                    return (sub.FindTagValue(new ShaderTagId("RenderPipeline")).name ?? "") + " [" +
                        string.Join("/", Enumerable.Range(0, sub.PassCount).Select(p => sub.GetPass(p).FindTagValue(new ShaderTagId("LightMode")).name)) + "]";
                }));
                var issue = compiler.Check(shader, keys);
                results.Add(path + "\n" + shader.name + " | " + pp + "\n" + string.Join(" ", keys) + "\n" + (issue ?? "KEEP"));
                if (issue != null)
                {
                    string code = ShaderSource.Candidate(shader, out string diff, Urp);
                    if (code != null)
                    {
                        var generated = ShaderUtil.CreateShaderAsset(code, false);
                        try { results[results.Count - 1] += "\nCANDIDATE " + diff + "\n" + (compiler.Check(generated, keys) ?? "VERIFIED"); }
                        finally { UnityEngine.Object.DestroyImmediate(generated); }
                    }
                }
            }
            File.WriteAllText("survey.txt", string.Join("\n\n", results));
        }
    }
}
