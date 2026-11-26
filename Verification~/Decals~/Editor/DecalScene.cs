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
    public static class DecalScene
    {
        public const string ScenePath = "Assets/Projector.unity";
        public const string MaterialPath = "Assets/Mark.mat";

        public static void Prepare()
        {
            var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(renderer, "Assets/Forward.asset");
            var feature = ScriptableObject.CreateInstance<DecalRendererFeature>();
            feature.name = "Screen Space Decals";
            AssetDatabase.AddObjectToAsset(feature, renderer);
            using (var settings = new SerializedObject(feature))
            {
                settings.FindProperty("m_Settings.technique").intValue = 2;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
            feature.SetActive(true);
            renderer.rendererFeatures.Add(feature);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long id);
            using (var settings = new SerializedObject(renderer))
            {
                var map = settings.FindProperty("m_RendererFeatureMap");
                map.arraySize = 1;
                map.GetArrayElementAtIndex(0).longValue = id;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(renderer);
            var pipeline = UniversalRenderPipelineAsset.Create(renderer);
            pipeline.supportsCameraDepthTexture = false;
            pipeline.supportsCameraOpaqueTexture = false;
            pipeline.supportsHDR = false;
            pipeline.msaaSampleCount = 1;
            AssetDatabase.CreateAsset(pipeline, "Assets/Pipeline.asset");
            GraphicsSettings.defaultRenderPipeline = pipeline;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.transform.position = new Vector3(0, 0, -4);
            cam.orthographic = true;
            cam.orthographicSize = 1.7f;
            cam.backgroundColor = Color.black;
            cam.clearFlags = CameraClearFlags.SolidColor;
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.None;
            light.intensity = 1.2f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.gray;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Receiver";
            floor.transform.localScale = new Vector3(5, 5, .2f);
            var lit = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            lit.SetColor("_BaseColor", Color.gray);
            AssetDatabase.CreateAsset(lit, "Assets/Receiver.mat");
            floor.GetComponent<Renderer>().sharedMaterial = lit;
            var projector = new GameObject("Projected mark").AddComponent<DecalProjector>();
            projector.gameObject.layer = 12;
            projector.transform.position = new Vector3(0, 0, -.2f);
            projector.pivot = Vector3.zero;
            projector.size = new Vector3(1.4f, 1.4f, 1.2f);
            var stock = AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.unity.render-pipelines.universal/Shaders/Decal.shadergraph");
            var mark = new Material(stock) { enableInstancing = true };
            var paint = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var green = new Color(.025f, .8f, .06f, 1f);
            paint.SetPixels(new[] { green, green, green, green });
            paint.Apply();
            AssetDatabase.CreateAsset(paint, "Assets/Paint.asset");
            mark.SetTexture("Base_Map", paint);
            mark.SetFloat("Normal_Blend", 0);
            AssetDatabase.CreateAsset(mark, MaterialPath);
            projector.material = mark;
            var probe = cam.gameObject.AddComponent<DecalPlayer>();
            probe.view = cam;
            probe.projectorLayer = projector.gameObject.layer;
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
            AssetDatabase.SaveAssets();
        }

        public const string VariantsPath = "Assets/SharedProjectors.unity";

        public static void PrepareVariants()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            EditorSceneManager.SaveScene(scene, VariantsPath);
            var projector = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<DecalProjector>()).Single();
            var source = Shader.Find("FieldworkTests/ProjectorVariant");
            var good = new Material(source) { enableInstancing = true };
            var bad = new Material(source) { enableInstancing = true };
            bad.EnableKeyword("FIELDWORK_BROKEN");
            bad.SetTexture("Base_Map", projector.material.GetTexture("Base_Map"));
            AssetDatabase.CreateAsset(bad, "Assets/BadProjector.mat");
            AssetDatabase.CreateAsset(good, "Assets/BlueProjector.mat");
            projector.material = bad;
            var blue = UnityEngine.Object.Instantiate(projector);
            blue.name = "Blue original";
            blue.gameObject.layer = 13;
            blue.transform.position += Vector3.left * 1.12f;
            blue.size = new Vector3(.56f, .65f, .7f);
            blue.material = good;
            var probe = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<DecalPlayer>()).Single();
            probe.verifySharedShader = true;
            probe.originalLayer = blue.gameObject.layer;
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        public static void Build() => BuildScene(ScenePath);
        public static void BuildVariants() => BuildScene(VariantsPath);

        static void BuildScene(string path)
        {
            Directory.CreateDirectory("Players");
            var report = BuildPipeline.BuildPlayer(new[] { path }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0) throw new Exception("Decal player failed to build.");
        }
    }
}
