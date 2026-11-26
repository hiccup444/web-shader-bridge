using System;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class LegacyOpacity
    {
        const string Folder = "Assets/Opacity";
        const string Scene = Folder + "/Capture.unity";

        static Material Control(Material source, string name, bool transparent, bool clip, float cutoff)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
            mat.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
            mat.SetTextureScale("_BaseMap", source.GetTextureScale("_MainTex"));
            mat.SetTextureOffset("_BaseMap", source.GetTextureOffset("_MainTex"));
            mat.SetColor("_BaseColor", source.GetColor("_Color"));
            mat.SetFloat("_Surface", transparent ? 1 : 0);
            mat.SetFloat("_AlphaClip", clip ? 1 : 0);
            mat.SetFloat("_Cutoff", cutoff);
            mat.SetFloat("_Blend", 0);
            mat.SetFloat("_BlendModePreserveSpecular", 0);
            mat.SetFloat("_SpecularHighlights", 1);
            var editor = UnityEditor.Editor.CreateEditor(mat) as MaterialEditor;
            try { editor.customShaderGUI.ValidateMaterial(mat); }
            finally { UnityEngine.Object.DestroyImmediate(editor); }
            if (source.rawRenderQueue >= 0) mat.renderQueue = source.rawRenderQueue;
            AssetDatabase.CreateAsset(mat, Folder + "/" + name + ".mat");
            return mat;
        }

        public static void Web()
        {
            var scene = EditorSceneManager.OpenScene(StockSurfaceBuild.Scene);
            var probe = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<StockSurfaceView>()).Single();
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Opacity");
            Material Source(string suffix)
            {
                var original = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Legacy Shaders_Transparent_" + suffix + ".mat");
                var mat = new Material(original);
                mat.SetTextureScale("_MainTex", new Vector2(2, 1.25f));
                mat.SetTextureOffset("_MainTex", new Vector2(.13f, .19f));
                mat.SetColor("_Color", new Color(.78f, .66f, .83f, .73f));
                AssetDatabase.CreateAsset(mat, Folder + "/" + suffix + " source.mat");
                return mat;
            }
            var fade = Source("Diffuse");
            var cutout = Source("Cutout_Diffuse");
            cutout.SetFloat("_Cutoff", .5f);
            cutout.renderQueue = 2468;
            EditorUtility.SetDirty(cutout);
            var tiles = new Texture2D(2, 2) { filterMode = FilterMode.Point };
            tiles.SetPixels(new[] { Color.gray, new Color(.12f,.36f,.62f), new Color(.12f,.36f,.62f), Color.gray });
            tiles.Apply();
            AssetDatabase.CreateAsset(tiles, Folder + "/Backdrop.asset");
            var back = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            back.SetTexture("_BaseMap", tiles);
            back.SetTextureScale("_BaseMap", Vector2.one * 6);
            AssetDatabase.CreateAsset(back, Folder + "/Backdrop.mat");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = Vector3.forward;
            wall.transform.localScale = new Vector3(3, 3, .02f);
            wall.GetComponent<MeshRenderer>().sharedMaterial = back;
            probe.materials = new[] { fade, Control(fade, "Fade reference", true, false, .5f),
                cutout, Control(cutout, "Cutout reference", false, true, .5f), Control(fade, "Opaque negative", false, false, .5f),
                Control(cutout, "Threshold negative", false, true, .62f) };
            probe.compareOpacity = true;
            probe.mesh.sharedMaterial = fade;
            var assigned = new GameObject("Cutout binding").AddComponent<MeshRenderer>();
            assigned.sharedMaterial = cutout;
            assigned.enabled = false;
            EditorSceneManager.SaveScene(scene, Scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
            var rules = BridgeSettings.instance;
            rules.fallbacks.RemoveAll(rule => rule?.material && AssetDatabase.GetAssetPath(rule.material).StartsWith(Folder + "/", StringComparison.Ordinal));
            foreach (var material in new[] { fade, cutout })
            {
                var shader = FallbackSuggestions.Targets(material)[0];
                if (shader != probe.materials[1].shader) throw new Exception("Unexpected first suggestion for " + material.name);
                var rule = FallbackSuggestions.Suggest(material, shader);
                if (material == cutout)
                {
                    var previous = new FallbackRule { material = cutout, fallback = Shader.Find("Universal Render Pipeline/Lit") };
                    rule = FallbackSuggestions.UpgradeStandard(cutout, previous);
                    if (previous.legacyDiffuse || rule.fallback != shader) throw new Exception("Earlier approval was changed without review.");
                }
                rule.alwaysUseOnWeb = true;
                rules.fallbacks.Add(rule);
            }
            AssetDatabase.SaveAssets();
            rules.SaveRules();
            var paths = new[] { AssetDatabase.GetAssetPath(fade), AssetDatabase.GetAssetPath(cutout) };
            var before = paths.Select(File.ReadAllBytes).ToArray();
            var audit = Audit.Run(new[] { Scene }, true, false);
            WebBuild.Apply(audit);
            var table = AssetDatabase.LoadAssetAtPath<WebMaterialTable>(Recipe.PathName);
            var f = table.replacements[Array.IndexOf(table.originals, fade)];
            var c = table.replacements[Array.IndexOf(table.originals, cutout)];
            if (f.renderQueue != 3000 || c.rawRenderQueue != 2468 || f.GetFloat("_ZWrite") != 0 || c.GetFloat("_ZWrite") != 1)
                throw new Exception("Replacement lost the source surface state.");
            var report = BuildPipeline.BuildPlayer(new[] { Scene }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new Exception("Legacy surface build failed.");
            for (int i = 0; i < paths.Length; i++)
                if (!before[i].SequenceEqual(File.ReadAllBytes(paths[i]))) throw new Exception("Source changed: " + paths[i]);
            Debug.Log("LEGACY_OPACITY_BUILD PASS queues=3000,2468 zwrite=0,1 originals=2");
        }

        public static void Windows()
        {
            var report = BuildPipeline.BuildPlayer(new[] { Scene }, "Players/SurfaceWindows/Surfaces.exe", BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new Exception("Legacy surface Windows build failed.");
        }
    }
}
