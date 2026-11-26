using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

public static class StockSurfaceBuild
{
    public const string Scene = "Assets/StockSurfaces.unity";
    public static void Native()
    {
        GraphicsSettings.defaultRenderPipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Pipeline.asset");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Camera").AddComponent<Camera>();
        camera.tag = "MainCamera";
        camera.orthographic = true;
        camera.orthographicSize = .75f;
        camera.transform.position = Vector3.back * 3;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.12f, .21f, .36f);
        var light = new GameObject("Sun").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(12, 16, 0);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Color.gray;
        var probe = camera.gameObject.AddComponent<StockSurfaceView>();
        probe.view = camera;
        probe.mesh = GameObject.CreatePrimitive(PrimitiveType.Sphere).GetComponent<MeshRenderer>();
        probe.stage = "native";
        var materials = new List<Material>();
        var atlas = new Texture2D(2, 2) { filterMode = FilterMode.Point };
        atlas.SetPixels(new[] { new Color(.9f,.6f,.14f,.2f), new Color(.12f,.8f,.4f,.9f), new Color(.24f,.38f,.8f,.8f), new Color(.8f,.25f,.2f,.1f) });
        atlas.Apply();
        AssetDatabase.CreateAsset(atlas, "Assets/Tiles.asset");
        Directory.CreateDirectory("Assets/Materials");
        AssetDatabase.Refresh();
        foreach (var shaderName in File.ReadAllLines("stock-names.txt"))
        {
            var shader = Shader.Find(shaderName);
            if (!shader || shader.name != shaderName) throw new Exception("Missing shader: " + shaderName);
            var material = new Material(shader);
            bool control = shaderName == "Universal Render Pipeline/Unlit";
            string label = control ? "URP control" : shaderName;
            string path = "Assets/Materials/" + label.Replace("/", "_") + ".mat";
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", atlas);
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", atlas);
            if (material.HasProperty("_Color")) material.SetColor("_Color", new Color(.7f,.8f,.42f,.7f));
            AssetDatabase.CreateAsset(material, path);
            material.name = label;
            EditorUtility.SetDirty(material);
            materials.Add(material);
            Debug.Log("STOCK_ORIGIN " + shaderName + "|" + AssetDatabase.GetAssetPath(shader));
        }
        probe.materials = materials.ToArray();
        probe.mesh.sharedMaterial = materials[0];
        EditorSceneManager.SaveScene(scene, Scene);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
        AssetDatabase.SaveAssets();
        Build();
    }

    public static void Build()
    {
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.template = "APPLICATION:Minimal";
        EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
        Directory.CreateDirectory("Players");
        var result = BuildPipeline.BuildPlayer(new[] { Scene }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
        if (result.summary.result != BuildResult.Succeeded || result.summary.totalErrors != 0) throw new Exception("Stock surface build failed");
    }
}
