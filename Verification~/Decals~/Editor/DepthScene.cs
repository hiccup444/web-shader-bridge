using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class DepthScene
    {
        public static void ConfigureCompatibility()
        {
#if UNITY_6000_3_OR_NEWER
            var target = UnityEditor.Build.NamedBuildTarget.WebGL;
            PlayerSettings.GetScriptingDefineSymbols(target, out string[] symbols);
            if (!symbols.Contains("URP_COMPATIBILITY_MODE"))
                PlayerSettings.SetScriptingDefineSymbols(target, symbols.Append("URP_COMPATIBILITY_MODE").ToArray());
            AssetDatabase.SaveAssets();
#endif
        }

        public static void SetCompatibility(bool enabled)
        {
#if UNITY_6000_3_OR_NEWER && !URP_COMPATIBILITY_MODE
            if (enabled) throw new InvalidOperationException("Enable URP_COMPATIBILITY_MODE on Web before testing the compatibility renderer.");
#else
            GraphicsSettings.GetRenderPipelineSettings<RenderGraphSettings>().enableRenderCompatibilityMode = enabled;
#endif
        }

        public static void Build() => BuildPlayer(false);
        public static void BuildCompatibility() => BuildPlayer(true);

        static void BuildPlayer(bool compatibility)
        {
            const string folder = "Assets/DepthSources";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "DepthSources");
            var material = new Material(Shader.Find("FieldworkTests/TransparentDepthProbe"));
            AssetDatabase.CreateAsset(material, folder + "/Probe.mat");
            string[] names = { "Plain", "Decal", "Occlusion", "Zero", "LateFullScreen", "EarlyFullScreen" };
            var slots = new UniversalRendererData[names.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                var data = ScriptableObject.CreateInstance<UniversalRendererData>();
                slots[i] = data;
                AssetDatabase.CreateAsset(data, folder + "/" + names[i] + ".asset");
                using (var settings = new SerializedObject(data))
                {
                    settings.FindProperty("m_CopyDepthMode").intValue = i == 4 ? 0 : 1;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                }
                if (i == 0) continue;
                ScriptableRendererFeature feature = i == 1 ? (ScriptableRendererFeature)ScriptableObject.CreateInstance<DecalRendererFeature>() :
                    i <= 3 ? (ScriptableRendererFeature)ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>() : ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
                feature.name = names[i];
                using (var settings = new SerializedObject(feature))
                {
                    if (i == 1) settings.FindProperty("m_Settings.technique").intValue = 2;
                    else if (feature is FullScreenPassRendererFeature full)
                    {
                        full.passMaterial = material;
                        full.passIndex = material.FindPass("KeepFrame");
                        full.fetchColorBuffer = false;
                        full.requirements = ScriptableRenderPassInput.Depth;
                        full.injectionPoint = i == 4 ? FullScreenPassRendererFeature.InjectionPoint.AfterRenderingPostProcessing :
                            FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingTransparents;
                    }
                    else
                    {
                        settings.FindProperty("m_Settings.AOMethod").intValue = 1;
                        settings.FindProperty("m_Settings.Intensity").floatValue = i == 2 ? 1 : 0;
                    }
                    settings.ApplyModifiedPropertiesWithoutUndo();
                }
                AssetDatabase.AddObjectToAsset(feature, data);
                data.rendererFeatures.Add(feature);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long id);
                using var serialized = new SerializedObject(data);
                var ids = serialized.FindProperty("m_RendererFeatureMap");
                ids.arraySize = 1;
                ids.GetArrayElementAtIndex(0).longValue = id;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(data);
            }
            var pipeline = UniversalRenderPipelineAsset.Create(slots[0]);
            pipeline.supportsCameraDepthTexture = false;
            pipeline.supportsCameraOpaqueTexture = false;
            pipeline.supportsHDR = false;
            pipeline.msaaSampleCount = 1;
            using (var data = new SerializedObject(pipeline))
            {
                var list = data.FindProperty("m_RendererDataList");
                list.arraySize = slots.Length;
                for (int i = 0; i < slots.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = slots[i];
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(pipeline, folder + "/Pipeline.asset");
            string previous = AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline);
            using var quality = new SerializedObject(QualitySettings.GetQualitySettings());
            var levels = QualitySettings.GetActiveQualityLevelsForPlatform("WebGL");
            string[] assignments = levels.Select(i => AssetDatabase.GetAssetPath(quality.FindProperty("m_QualitySettings").GetArrayElementAtIndex(i)
                .FindPropertyRelative("customRenderPipeline").objectReferenceValue)).ToArray();
            var graph = GraphicsSettings.GetRenderPipelineSettings<RenderGraphSettings>();
            bool oldMode = graph.enableRenderCompatibilityMode;
            try
            {
                GraphicsSettings.defaultRenderPipeline = pipeline;
                SetCompatibility(compatibility);
                foreach (int level in levels) quality.FindProperty("m_QualitySettings").GetArrayElementAtIndex(level).FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipeline;
                quality.ApplyModifiedPropertiesWithoutUndo();
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camera = new GameObject("Depth camera").AddComponent<Camera>();
                camera.tag = "MainCamera";
                camera.transform.position = new Vector3(0, 0, -4);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.nearClipPlane = .3f;
                camera.farClipPlane = 30;
                var extra = camera.GetUniversalAdditionalCameraData();
                extra.requiresDepthOption = CameraOverrideOption.Off;
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Receiver.mat");
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.transform.position = new Vector3(0, 0, -2);
                quad.transform.localScale = new Vector3(12, 12, 1);
                quad.GetComponent<Renderer>().sharedMaterial = material;
                var probe = camera.gameObject.AddComponent<DepthPlayer>();
                probe.compatibility = compatibility;
                probe.view = camera;
                probe.occluder = cube.transform;
                string scenePath = folder + "/Depth.unity";
                EditorSceneManager.SaveScene(scene, scenePath);
                AssetDatabase.SaveAssets();
                Directory.CreateDirectory("Players");
                var report = BuildPipeline.BuildPlayer(new[] { scenePath }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
                if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0) throw new Exception("Depth probe build failed.");
            }
            finally
            {
                SetCompatibility(oldMode);
                GraphicsSettings.defaultRenderPipeline = string.IsNullOrEmpty(previous) ? null : AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(previous);
                using var restored = new SerializedObject(QualitySettings.GetQualitySettings());
                for (int i = 0; i < levels.Length; i++)
                    restored.FindProperty("m_QualitySettings").GetArrayElementAtIndex(levels[i]).FindPropertyRelative("customRenderPipeline").objectReferenceValue =
                        string.IsNullOrEmpty(assignments[i]) ? null : AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(assignments[i]);
                restored.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
            }
        }
    }
}
