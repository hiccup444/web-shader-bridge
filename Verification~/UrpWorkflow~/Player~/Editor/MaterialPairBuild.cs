using System;
using System.IO;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class MaterialPairBuild
    {
        const string Scene = "Assets/WindowPair.unity";
        public static void Web()
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Courtyard Glass.mat");
            if (!source || source.shader.name != "Studio/Glass Refraction") throw new Exception("Expected the reviewed source material.");
            var control = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            control.SetColor("_BaseColor", source.GetColor("_Tint"));
            AssetDatabase.CreateAsset(control, "Assets/Reference.mat");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var view = new GameObject("Camera").AddComponent<Camera>();
            view.tag = "MainCamera";
            view.orthographic = true;
            view.orthographicSize = 1;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.black;
            view.transform.position = new Vector3(0, 0, -3);
            var light = new GameObject("Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(15, 0, 0);
            Renderer Swatch(string name, float x, Material material)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = name;
                quad.transform.position = new Vector3(x, 0, 0);
                var renderer = quad.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                return renderer;
            }
            var pair = view.gameObject.AddComponent<WebMaterialPair>();
            pair.reviewed = Swatch("Reviewed material", -0.6f, source);
            pair.reference = Swatch("URP Lit reference", 0.6f, control);
            pair.view = view;
            EditorSceneManager.SaveScene(scene, Scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
            WebBuild.Verify();
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
            Build(BuildTarget.WebGL, "Players/Web");
        }

        public static void Windows() => Build(BuildTarget.StandaloneWindows64, "Players/Desktop/WebMaterialPair.exe");

        static void Build(BuildTarget target, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report = BuildPipeline.BuildPlayer(new[] { Scene }, path, target, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0) throw new Exception("Player build failed: " + target);
        }
    }
}
