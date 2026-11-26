using System;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class FeatureBuild
    {
        static Shader ShaderAsset(string name)
        {
            string path = "Assets/" + name + ".shader";
            File.WriteAllText(path, "Shader \"Fieldwork/Feature/" + name + "\" { SubShader { Pass {\nCGPROGRAM\n" +
                "#pragma vertex vert_img\n#pragma fragment Frag\n#pragma multi_compile _ FEATURE_TINT\n#include \"UnityCG.cginc\"\n" +
                "half4 Frag(v2f_img i) : SV_Target {\n#ifdef FEATURE_TINT\nreturn half4(0,1,0,1);\n" +
                "#else\nreturn half4(1,0,0,1);\n#endif\n}\nENDCG\n} } Fallback Off }");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Shader>(path);
        }

        public static void Run()
        {
            var source = ShaderAsset("Source");
            var replacement = ShaderAsset("Replacement");
            var feature = ScriptableObject.CreateInstance<ColorFeature>();
            feature.name = "Feature shader";
            feature.effect = source;
            var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(renderer, "Assets/Renderer.asset");
            AssetDatabase.AddObjectToAsset(feature, renderer);
            renderer.rendererFeatures.Add(feature);
            EditorUtility.SetDirty(renderer);
            var pipeline = UniversalRenderPipelineAsset.Create(renderer);
            AssetDatabase.CreateAsset(pipeline, "Assets/Forward.asset");
            GraphicsSettings.defaultRenderPipeline = pipeline;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Camera", typeof(Camera));
            var probe = new GameObject("Feature variant readback").AddComponent<FeaturePlayer>();
            var material = new Material(source);
            AssetDatabase.CreateAsset(material, "Assets/Replaced.mat");
            probe.replaced = material;
            const string scenePath = "Assets/Feature.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scenePath, true) };
            AssetDatabase.SaveAssets();
            var settings = BridgeSettings.instance;
            settings.fallbacks.Add(new FallbackRule { material = material, fallback = replacement, alwaysUseOnWeb = true });
            settings.SaveRules();
            var review = Audit.Run(new[] { scenePath }, true, false);
            WebBuild.Apply(review);
            if (review.recipe.entries.Count != 1 || !review.programs[source].replaced.Any())
                throw new Exception("Expected the material replacement.\n" + review.Text);
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
            var build = BuildPipeline.BuildPlayer(new[] { scenePath }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
            if (build.summary.result != BuildResult.Succeeded || build.summary.totalErrors != 0)
                throw new Exception("Feature player build failed.");
        }
    }
}
