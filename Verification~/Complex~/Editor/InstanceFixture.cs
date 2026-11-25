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
        public static void PrepareInstances()
        {
            ConfigurePipeline();
            if (!Urp || Directory.Exists(Folder)) throw new Exception("PrepareInstances requires a fresh URP fixture.");
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>(); camera.tag = "MainCamera";
            camera.orthographic = true; camera.orthographicSize = 1.4f; camera.transform.position = Vector3.back * 4;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            var light = new GameObject("Sun").AddComponent<Light>(); light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(25, -16, 0); light.intensity = 1.6f;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.gray;
            var probe = new GameObject("Instanced draw").AddComponent<InstancingProbe>();
            var geometry = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            probe.mesh = geometry.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.DestroyImmediate(geometry);
            probe.converted = AssetDatabase.LoadAssetAtPath<Material>(Presets + "/delt/Assets/Graphics/Materials/Mike (Instanced).mat");
            probe.original = new Material(Derived(AssetDatabase.GetAssetPath(probe.converted.shader), "InstancingReference", s =>
                s.Replace("\"UniversalRenderPipeline\"", "\"UniversalPipeline\"")));
            probe.original.CopyPropertiesFromMaterial(probe.converted); probe.original.enableInstancing = true;
            probe.original.shaderKeywords = probe.converted.shaderKeywords.Where(k => probe.original.shader.keywordSpace.FindKeyword(k).isValid).ToArray();
            SaveAs(probe.original, "Instancing reference");
            if (!EditorSceneManager.SaveScene(scene, Scene)) throw new IOException(Scene);
            SetWebScene(Scene);
            AssetDatabase.SaveAssets();
        }
        public static void VerifyInstances()
        {
            var audit = Audit.Run(new[] { Scene }, true, false);
            File.WriteAllText("instances-audit.txt", audit.Text); WebBuild.Check(audit);
            if (audit.recipe.entries.Count != 1) throw new Exception("Expected one instanced shader conversion.\n" + audit.Text);
            WebBuild.Apply(audit);
        }
    }
}
