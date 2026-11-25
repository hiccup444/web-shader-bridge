using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Fieldwork.WebShaderBridge.Editor;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static partial class ComplexFixture
    {
        public static void ImportText()
        {
            var package = PackageInfo.FindForAssembly(typeof(TMP_Text).Assembly);
            File.WriteAllText("text-essentials-path.txt", Path.Combine(package.resolvedPath, "Package Resources/TMP Essential Resources.unitypackage"));
            Debug.Log("TMP essentials from " + package.name + " " + package.version);
        }

        public static void PrepareText()
        {
            ConfigurePipeline();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            if (!font) throw new InvalidOperationException("Run text-import before prepare.");
            if (Directory.Exists(Folder) && Directory.EnumerateFileSystemEntries(Folder).Any()) throw new InvalidOperationException("Use a fresh text fixture.");
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            var canvas = new GameObject("Text", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var label = new GameObject("SDF atlas", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.transform.SetParent(canvas.transform, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.sizeDelta = Vector2.zero;
            label.font = font;
            label.text = "WebGL 2\nSDF atlas";
            label.fontSize = 70;
            label.alignment = TextAlignmentOptions.Center;
            var probe = canvas.gameObject.AddComponent<TextGallery>();
            probe.label = label;
            probe.reference = new Material[2];
            probe.converted = new Material[2];
            var files = new[] { "TMP_SDF", "TMP_SDF-Mobile" };
            for (int i = 0; i < files.Length; i++)
            {
                string path = "Assets/TextMesh Pro/Shaders/" + files[i] + ".shader";
                var original = new Material(font.material) { shader = At(path) };
                original.SetTexture("_MainTex", font.atlasTexture);
                original.SetColor("_FaceColor", new Color(.14f, .8f, .9f));
                original.SetColor("_OutlineColor", new Color(.8f, .15f, .08f));
                original.SetFloat("_OutlineWidth", .18f);
                original.SetColor("_UnderlayColor", Color.yellow);
                original.SetFloat("_UnderlayOffsetX", .7f);
                original.EnableKeyword("UNDERLAY_ON");
                AssetDatabase.CreateAsset(original, Folder + "/Text reference " + i + ".mat");
                var gated = Derived(path, "DesktopText" + i, s => Regex.Replace(s, @"(?m)^([ \t]*#pragma vertex\b)", "#pragma only_renderers d3d11 metal\n$1"));
                var actual = new Material(original) { shader = gated };
                actual.shaderKeywords = original.shaderKeywords;
                AssetDatabase.CreateAsset(actual, Folder + "/Text desktop " + i + ".mat");
                probe.reference[i] = original;
                probe.converted[i] = actual;
            }
            probe.control = new Material(probe.reference[0]);
            probe.control.SetColor("_FaceColor", Color.red);
            AssetDatabase.CreateAsset(probe.control, Folder + "/Text color control.mat");
            label.fontSharedMaterial = probe.converted[0];
            if (!EditorSceneManager.SaveScene(scene, Scene)) throw new IOException(Scene);
            SetWebScene(Scene);
            AssetDatabase.SaveAssets();
        }

        public static void VerifyText()
        {
            var audit = ReviewPrimaryPasses(Scene, false);
            File.WriteAllText("text-audit.txt", audit.Text);
            WebBuild.Check(audit);
            if (audit.recipe.entries.Count(e => e.convert) != 2) throw new InvalidOperationException(audit.Text);
            WebBuild.Apply(audit);
        }
    }
}
