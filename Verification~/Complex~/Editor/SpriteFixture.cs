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
        public static void PrepareSprites()
        {
            if (!Urp) throw new Exception("The sprite lighting fixture needs URP.");
            if (Directory.Exists(Folder)) throw new Exception("PrepareSprites requires a fresh fixture.");
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            var renderer = ScriptableObject.CreateInstance("Renderer2DData");
            if (!renderer) throw new Exception("Missing 2D renderer.");
            AssetDatabase.CreateAsset(renderer, "Assets/SpriteRenderer.asset");
            var pipelineType = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime", true);
            var pipeline = (RenderPipelineAsset)pipelineType.GetMethod("Create", new[] { renderer.GetType().BaseType }).Invoke(null, new object[] { renderer });
            AssetDatabase.CreateAsset(pipeline, "Assets/SpritePipeline.asset");
            GraphicsSettings.defaultRenderPipeline = pipeline;

            albedo = Texture("Weave"); normal = Texture("Normals", true);
            string png = Folder + "/Art.png"; File.Copy(Folder + "/Weave.png", png);
            AssetDatabase.ImportAsset(png);
            var importer = (TextureImporter)AssetImporter.GetAtPath(png);
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 32;
            importer.secondarySpriteTextures = new[] { new SecondarySpriteTexture { name = "_NormalMap", texture = normal } };
            importer.SaveAndReimport();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.tag = "MainCamera"; camera.transform.position = Vector3.back * 4; camera.orthographic = true; camera.orthographicSize = 1.4f;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            var sprite = new GameObject("Art").AddComponent<SpriteRenderer>();
            sprite.sprite = AssetDatabase.LoadAllAssetsAtPath(png).OfType<Sprite>().Single();
            var probe = new GameObject("2D lighting comparison").AddComponent<SpriteLightProbe>();
            probe.sprite = sprite;
            string path = Stock + "2D/Sprite-Lit-Default.shader";
            var gated = Derived(path, "RestrictedSprite", s => s.Replace("#pragma vertex CombinedShapeLightVertex", "#pragma only_renderers d3d11 metal\n            #pragma vertex CombinedShapeLightVertex"));
            probe.original = Make("Native sprite", At(path)); probe.converted = Make("Converted sprite", gated);
            sprite.sharedMaterial = probe.converted;
            Behaviour Light(string label, float x, Color tint)
            {
                var type = Type.GetType("UnityEngine.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.2D.Runtime", true);
                var light = (Behaviour)new GameObject(label).AddComponent(type);
                light.transform.position = new Vector3(x, 0, -1);
                void Set(string name, object value) => type.GetProperty(name).SetValue(light, value);
                Set("lightType", Enum.Parse(type.GetProperty("lightType").PropertyType, "Point"));
                Set("pointLightOuterRadius", 3f); Set("pointLightInnerRadius", .6f);
                Set("intensity", 2f); Set("color", tint); Set("blendStyleIndex", 0);
                var settings = new SerializedObject(light);
                settings.FindProperty("m_NormalMapQuality").intValue = (int)Enum.Parse(type.GetProperty("normalMapQuality").PropertyType, "Accurate");
                var layers = settings.FindProperty("m_ApplyToSortingLayers");
                layers.arraySize = 1; layers.GetArrayElementAtIndex(0).intValue = 0; settings.ApplyModifiedPropertiesWithoutUndo();
                return light;
            }
            probe.redLight = Light("Red", -.6f, new Color(1, .06f, .04f)); probe.blueLight = Light("Blue", .6f, new Color(.03f, .1f, 1));
            if (!EditorSceneManager.SaveScene(scene, Scene)) throw new IOException(Scene);
            SetWebScene(Scene);
            AssetDatabase.SaveAssets();
        }

        public static void VerifySprites()
        {
            var audit = Audit.Run(new[] { Scene }, true, false);
            File.WriteAllText("sprites-audit.txt", audit.Text); WebBuild.Check(audit);
            if (audit.recipe.entries.Count != 1) throw new Exception("Expected one sprite conversion.\n" + audit.Text);
            WebBuild.Apply(audit);
        }
    }
}
