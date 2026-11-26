using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class ParticleMenu
    {
        const string ProjectMenu = "Assets/Web Shader Bridge/Preview for WebGL 2";

        public static void Check()
        {
            var oldSelection = Selection.activeObject;
            string oldPipeline = AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline);
            string settings = File.ReadAllText("ProjectSettings/WebShaderBridge.asset");
            string plan = File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : null;
            EditorWindow window = null;
            try
            {
                GraphicsSettings.defaultRenderPipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/ParticlePairs/Pipeline.asset");
                var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/ParticlePairs/Unlit Fade.mat");
                var reference = AssetDatabase.LoadAssetAtPath<Material>("Assets/ParticlePairs/Unlit Fade reference.mat");
                void Preview(Object asset, string expected)
                {
                    Selection.activeObject = asset;
                    if (!asset || !EditorApplication.ExecuteMenuItem(ProjectMenu)) throw new Exception("The asset preview menu did not open.");
                    window = Resources.FindObjectsOfTypeAll<BridgeWindow>().Single();
                    var serialized = new SerializedObject(window);
                    var draw = serialized.FindProperty("draw");
                    if (serialized.FindProperty("inspected").objectReferenceValue != asset || draw.enumNames[draw.enumValueIndex] != expected)
                        throw new Exception("The menu opened the wrong asset or draw mode for " + asset.name);
                    var audit = (Audit)typeof(BridgeWindow).GetField("assetReview", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);
                    if (audit == null || !audit.IsUrp || string.IsNullOrEmpty(audit.selectedResult) && audit.errors.Count == 0)
                        throw new Exception("The window did not report a preview for " + asset.name);
                    Debug.Log("PARTICLE_MENU_ASSET " + asset.name + " draw=" + expected);
                }
                Preview(source, "Particles");
                Preview(reference, "Particles");
                Preview(source.shader, "Particles");
                Preview(Shader.Find("Universal Render Pipeline/Lit"), "Surface");
                if (File.ReadAllText("ProjectSettings/WebShaderBridge.asset") != settings ||
                    (File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : null) != plan)
                    throw new Exception("The preview changed project approvals.");
                Debug.Log("PARTICLE_MENU PASS four context-menu previews retained the project approvals");
            }
            finally
            {
                if (window) window.Close();
                Selection.activeObject = oldSelection;
                GraphicsSettings.defaultRenderPipeline = string.IsNullOrEmpty(oldPipeline) ? null :
                    AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(oldPipeline);
            }
        }
    }
}
