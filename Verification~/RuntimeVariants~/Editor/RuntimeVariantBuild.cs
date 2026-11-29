using System;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class RuntimeVariantBuild
    {
        static Shader CreateShader(string name, string code)
        {
            string path = "Assets/" + name + ".shader";
            File.WriteAllText(path, code.Replace("Fixture/Runtime variant", "Fixture/" + name));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Shader>(path);
        }

        public static void Run()
        {
            var urp = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime");
            if (urp != null)
            {
                var data = ScriptableObject.CreateInstance("UniversalRendererData");
                AssetDatabase.CreateAsset(data, "Assets/Forward.asset");
                var asset = (RenderPipelineAsset)urp.GetMethod("Create", new[] {data.GetType().BaseType}).Invoke(null, new object[] {data});
                AssetDatabase.CreateAsset(asset, "Assets/Pipeline.asset");
                GraphicsSettings.defaultRenderPipeline = asset;
                Debug.Log("VERIFIED URP " + PackageInfo.FindForAssembly(urp.Assembly).version);
            }
            var pass = urp == null ? PassType.Normal : PassType.ScriptableRenderPipeline;
            const string sourcePath = "Assets/Fixture/RuntimeVariant.shader";
            var source = AssetDatabase.LoadAssetAtPath<Shader>(sourcePath);
            var card = new Material(source);
            AssetDatabase.CreateAsset(card, "Assets/Card.mat");
            string code = File.ReadAllText(sourcePath);
            string compatible = code.Replace("#pragma only_renderers d3d11", "");
            var original = CreateShader("Kept", compatible);
            var collectionOnly = CreateShader("Warmup", compatible);
            const string pairPath = "Assets/Pair.asset";
            AssetDatabase.CreateAsset(new Mesh { name = "Pair" }, pairPath);
            var kept = new Material(original) { name = "Player" };
            AssetDatabase.AddObjectToAsset(kept, pairPath);
            var fallbackSource = CreateShader("Desktop", compatible.Replace("#include \"UnityCG.cginc\"",
                "#include \"UnityCG.cginc\"\n#if defined(SHADER_API_GLES3) && defined(RUNTIME_RED)\n#error Runtime red needs a Web fallback\n#endif"));
            var fallback = CreateShader("Fallback", compatible.Replace("RUNTIME_RED", "MAPPED_RED")
                .Replace("#pragma shader_feature_local _ MAPPED_RED", "#pragma shader_feature_local _ MAPPED_RED\n#pragma shader_feature_local _ RIM")
                .Replace("#if defined(MAPPED_RED)", "#if !defined(RIM)\nreturn half4(0, 0, 1, 1);\n#elif defined(MAPPED_RED)"));
            var mapped = new Material(fallbackSource);
            AssetDatabase.CreateAsset(mapped, "Assets/Mapped.mat");
            if (card.IsKeywordEnabled("RUNTIME_RED") || mapped.IsKeywordEnabled("RUNTIME_RED"))
                throw new Exception("The materials must start with their keyword off.");

            var variants = new ShaderVariantCollection();
            foreach (var shader in new[] { source, fallbackSource, original, collectionOnly })
                if (!variants.Add(new ShaderVariantCollection.ShaderVariant(shader, pass, "RUNTIME_RED")))
                    throw new Exception("Missing source variant on " + shader.name);
            variants.Add(new ShaderVariantCollection.ShaderVariant(collectionOnly, pass));
            variants.Add(new ShaderVariantCollection.ShaderVariant(fallbackSource, PassType.ShadowCaster));
            AssetDatabase.CreateAsset(variants, "Assets/Runtime.shadervariants");
            using (var graphics = new SerializedObject(GraphicsSettings.GetGraphicsSettings()))
            {
                var preload = graphics.FindProperty("m_PreloadedShaders");
                preload.arraySize = 1;
                preload.GetArrayElementAtIndex(0).objectReferenceValue = variants;
                graphics.ApplyModifiedPropertiesWithoutUndo();
            }
            PlayerSettings.strictShaderVariantMatching = true;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Camera", typeof(Camera));
            var visualization = new GameObject("Editor visualization") { tag = "EditorOnly" };
            var marker = new GameObject("Marker", typeof(MeshRenderer));
            marker.transform.SetParent(visualization.transform);
            var markerShader = CreateShader("EditorGuide", code.Replace("#pragma only_renderers d3d11", "#pragma require geometry"));
            var markerMaterial = new Material(markerShader) { name = "Guide" };
            AssetDatabase.AddObjectToAsset(markerMaterial, pairPath);
            marker.GetComponent<MeshRenderer>().sharedMaterial = markerMaterial;
            var player = new GameObject("Keyword readback").AddComponent<RuntimeVariantPlayer>();
            player.card = card;
            player.mapped = mapped;
            player.kept = kept;
            const string path = "Assets/Runtime.unity";
            EditorSceneManager.SaveScene(scene, path);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
            AssetDatabase.SaveAssets();
            var settings = BridgeSettings.instance;
            var rule = new FallbackRule { shader = fallbackSource, fallback = fallback };
            rule.keywords.Add(new KeywordMap { operation = KeywordMap.Operation.Copy, from = "RUNTIME_RED", to = "MAPPED_RED" });
            rule.keywords.Add(new KeywordMap { operation = KeywordMap.Operation.Enable, to = "RIM" });
            settings.fallbacks.Add(rule);
            settings.SaveRules();
            var audit = Audit.Run(new[] { path }, true, false);
            if (!audit.buildMaterials.Contains(kept) || audit.buildMaterials.Contains(markerMaterial) || audit.programs.ContainsKey(markerShader))
                throw new Exception("Expected only the player material and its shader from Pair.asset.\n" + audit.Text);
            if (audit.errors.Count != 0 || audit.recipe.entries.Count != 2 || audit.recipe.entries.Count(e => e.convert) != 1 ||
                !audit.programs[source].collection[pass].Any(row => row.keywords.SequenceEqual(new[] { "RUNTIME_RED" })))
                throw new Exception("Expected a converted material and a preloaded source variant.\n" + audit.Text);
            var retained = audit.recipe.entries.Single(e => !e.convert).runtimeVariants;
            if (retained.Length != 2 || !retained.Any(v => v.pass == pass && v.keywords.SequenceEqual(new[] { "MAPPED_RED", "RIM" })) ||
                !retained.Any(v => v.pass == PassType.ShadowCaster && v.keywords.Length == 0))
                throw new Exception("Expected RIM on the fallback forward pass and a keywordless shadow pass.");
            WebBuild.Apply(audit);
            var build = BuildPipeline.BuildPlayer(new[] { path }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
            if (build.summary.result != BuildResult.Succeeded || build.summary.totalErrors != 0)
                throw new Exception("Runtime variant Web build failed");
            Debug.Log("RUNTIME_VARIANT_BUILD PASS strict=" + PlayerSettings.strictShaderVariantMatching);
        }
    }
}
