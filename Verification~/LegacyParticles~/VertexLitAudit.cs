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
    public static class VertexLitAudit
    {
        const string Folder = "Assets/VertexLitControls";

        static Material Reference(Material source, string name, bool transparent, bool emissive)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Particles/Lit"));
            material.SetFloat("_Surface", transparent ? 1 : 0);
            material.SetFloat("_Blend", 0);
            material.SetFloat("_BlendModePreserveSpecular", 0);
            material.SetFloat("_Cull", (int)CullMode.Off);
            material.SetFloat("_Smoothness", 0);
            material.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
            material.SetTexture("_EmissionMap", source.GetTexture("_MainTex"));
            material.SetColor("_EmissionColor", emissive ? source.GetColor("_EmisColor") : Color.black);
            material.globalIlluminationFlags = emissive ? MaterialGlobalIlluminationFlags.BakedEmissive : MaterialGlobalIlluminationFlags.None;
            var inspector = UnityEditor.Editor.CreateEditor(material) as MaterialEditor;
            try { inspector.customShaderGUI.ValidateMaterial(material); }
            finally { UnityEngine.Object.DestroyImmediate(inspector); }
            if (source.rawRenderQueue >= 0) material.renderQueue = source.rawRenderQueue;
            AssetDatabase.CreateAsset(material, Folder + "/" + name + ".mat");
            return material;
        }

        public static void Web() => Build(false);
        public static void Previous() => Build(true);

        static void Build(bool previous)
        {
            var scene = EditorSceneManager.OpenScene("Assets/ParticlePairs.unity");
            var probe = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<ParticleComparison>()).Single();
            GraphicsSettings.defaultRenderPipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/ParticlePairs/Pipeline.asset");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "VertexLitControls");
            Material Source(string shader, string name, Color emission)
            {
                var material = new Material(Shader.Find(shader));
                if (!FallbackSuggestions.BuiltInMaterial(material)) throw new Exception("Expected an Editor shader for " + shader);
                material.SetColor("_EmisColor", emission);
                material.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ParticlePairs/Atlas.asset"));
                AssetDatabase.CreateAsset(material, Folder + "/" + name + ".mat");
                return material;
            }
            var legacy = Source("Legacy Shaders/Particles/VertexLit Blended", "Legacy source", new Color(.85f, .29f, .12f, 0));
            var mobile = Source("Mobile/Particles/VertexLit Blended", "Mobile source", new Color(.05f, .55f, .9f, 0));
            mobile.renderQueue = 3109;
            EditorUtility.SetDirty(mobile);
            var materials = new[] { legacy, Reference(legacy, "Legacy reference", true, true),
                mobile, Reference(mobile, "Mobile reference", true, true),
                Reference(legacy, "Opaque control", false, true), Reference(legacy, "Dark control", true, false) };
            probe.labels = new[] { "Legacy", "Legacy reference", "Mobile", "Mobile reference", "Opaque control", "Dark control" };
            probe.source = probe.reference = materials;
            probe.captureNative = probe.builtIn = probe.compareVertexLit = true;
            LegacyScene.Bind(probe, materials);
            string path = Folder + "/Capture.unity";
            EditorSceneManager.SaveScene(scene, path);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
            var rules = BridgeSettings.instance;
            foreach (var source in new[] { legacy, mobile })
            {
                var target = FallbackSuggestions.Targets(source, true)[0];
                if (target != materials[1].shader) throw new Exception("First choice was " + target.name);
                rules.fallbacks.RemoveAll(rule => rule?.material == source);
                var rule = FallbackSuggestions.Suggest(source, target);
                rule.alwaysUseOnWeb = true;
                rules.fallbacks.Add(rule);
            }
            rules.SaveRules();
            AssetDatabase.SaveAssets();
            string[] sources = { AssetDatabase.GetAssetPath(legacy), AssetDatabase.GetAssetPath(mobile) };
            byte[][] before = sources.Select(File.ReadAllBytes).ToArray();
            var audit = Audit.Run(new[] { path }, true, false);
            if (!audit.recipe.entries.Select(e => e.material.Load<Material>()).ToHashSet().SetEquals(new[] { legacy, mobile }))
                throw new Exception("Expected two approved replacements. " + audit.Text);
            WebBuild.Apply(audit);
            var table = AssetDatabase.LoadAssetAtPath<WebMaterialTable>(Recipe.PathName);
            var generatedLegacy = table.replacements[Array.IndexOf(table.originals, legacy)];
            var generatedMobile = table.replacements[Array.IndexOf(table.originals, mobile)];
            if (generatedLegacy.renderQueue != (previous ? 2000 : 3000) || generatedMobile.rawRenderQueue != 3109)
                throw new Exception("Generated particle queues differ from the source materials.");
            Debug.Log("VERTEXLIT_QUEUES PASS legacy=" + generatedLegacy.renderQueue + " mobile=" + generatedMobile.rawRenderQueue);
            var build = BuildPipeline.BuildPlayer(new[] { path }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
            if (build.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded || build.summary.totalErrors != 0)
                throw new Exception("VertexLit comparison build failed.");
            for (int i = 0; i < sources.Length; i++)
                if (!before[i].SequenceEqual(File.ReadAllBytes(sources[i]))) throw new Exception("Source changed: " + sources[i]);
            Debug.Log("VERTEXLIT_BUILD PASS first-choice replacements applied and both source files preserved");
        }

        public static void Windows()
        {
            string path = Folder + "/Capture.unity";
            var build = BuildPipeline.BuildPlayer(new[] { path }, "Players/VertexLitWindows/VertexLit.exe", BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (build.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded || build.summary.totalErrors != 0)
                throw new Exception("VertexLit Windows build failed.");
        }
    }
}
