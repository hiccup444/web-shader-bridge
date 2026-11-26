using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Fieldwork.WebShaderBridge.Editor;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class StandardSurfaceBuild
    {
        const string Scene = "Assets/StandardSurfaces.unity";

        static string[] SourceHashes()
        {
            using var sha = SHA256.Create();
            return Directory.GetFiles("Assets", "*.mat").OrderBy(path => path, StringComparer.Ordinal)
                .Select(path => Path.GetFileName(path) + "\t" + BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant()).ToArray();
        }

        public static void Prepare()
        {
            ReviewProject.Configure();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var view = new GameObject("Camera").AddComponent<Camera>();
            view.tag = "MainCamera";
            view.orthographic = true;
            view.orthographicSize = 0.74f;
            view.transform.position = Vector3.back * 3;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(0.13f, 0.3f, 0.55f);
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.4f;
            light.transform.rotation = Quaternion.Euler(12, 16, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.gray;
            var probe = view.gameObject.AddComponent<StandardSurfacePlayer>();
            probe.view = view;
            var sources = new List<Renderer>();
            var controls = new List<Renderer>();
            var mask = new Texture2D(2, 2) { filterMode = FilterMode.Point };
            mask.SetPixels(new[] { Color.white, new Color(1, 1, 1, 0), new Color(1, 1, 1, 0), Color.white });
            mask.Apply();
            AssetDatabase.CreateAsset(mask, "Assets/Clip.asset");
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var validator = (ShaderGUI)Activator.CreateInstance(Type.GetType("UnityEditor.Rendering.Universal.ShaderGUI.LitShader, Unity.RenderPipelines.Universal.Editor", true), true);
            void Add(string label, int mode, float gloss, bool specular = false, bool map = false, bool albedoGloss = false)
            {
                var source = new Material(Shader.Find(specular ? "Standard (Specular setup)" : "Standard"));
                var reference = new Material(lit);
                var tint = new Color(0.66f, 0.32f, 0.13f, mode >= 2 ? 0.28f : 1);
                source.SetColor("_Color", tint);
                reference.SetColor("_BaseColor", tint);
                source.SetFloat("_Mode", mode);
                source.SetFloat("_Glossiness", map || albedoGloss ? 0.08f : gloss);
                source.SetFloat("_GlossMapScale", gloss);
                reference.SetFloat("_Smoothness", gloss);
                reference.SetFloat("_WorkflowMode", specular ? 0 : 1);
                reference.SetFloat("_Surface", mode >= 2 ? 1 : 0);
                reference.SetFloat("_AlphaClip", mode == 1 ? 1 : 0);
                reference.SetFloat("_Blend", 0);
                reference.SetFloat("_BlendModePreserveSpecular", mode == 3 ? 1 : 0);
                if (!specular) { source.SetFloat("_Metallic", 0.32f); reference.SetFloat("_Metallic", 0.32f); }
                else { source.SetColor("_SpecColor", Color.gray); reference.SetColor("_SpecColor", Color.gray); }
                if (mode == 1 || albedoGloss) { source.mainTexture = mask; reference.SetTexture("_BaseMap", mask); }
                if (albedoGloss) { source.SetFloat("_SmoothnessTextureChannel", 1); reference.SetFloat("_SmoothnessTextureChannel", 1); }
                if (map)
                {
                    string name = specular ? "_SpecGlossMap" : "_MetallicGlossMap";
                    source.SetTexture(name, mask);
                    reference.SetTexture(name, mask);
                }
                var standard = (ShaderGUI)Activator.CreateInstance(typeof(MaterialEditor).Assembly.GetType("UnityEditor.StandardShaderGUI", true), true);
                standard.ValidateMaterial(source);
                validator.ValidateMaterial(reference);
                if (albedoGloss) reference.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                AssetDatabase.CreateAsset(source, "Assets/" + label + ".mat");
                AssetDatabase.CreateAsset(reference, "Assets/" + label + "-reference.mat");
                Renderer Swatch(Material material)
                {
                    var obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    obj.name = material.name;
                    var renderer = obj.GetComponent<Renderer>();
                    renderer.sharedMaterial = material;
                    renderer.enabled = false;
                    return renderer;
                }
                sources.Add(Swatch(source));
                controls.Add(Swatch(reference));
                var rule = FallbackSuggestions.Suggest(source, lit);
                rule.alwaysUseOnWeb = true;
                BridgeSettings.instance.fallbacks.Add(rule);
            }
            Add("Matte", 0, 0.12f);
            Add("Glossy", 0, 0.91f);
            Add("Cutout", 1, 0.91f);
            Add("Fade", 2, 0.91f);
            Add("Transparent", 3, 0.91f);
            Add("Metallic map", 0, 0.73f, map: true);
            Add("Specular map", 0, 0.73f, specular: true, map: true);
            Add("Fade with albedo gloss", 2, 0.87f, albedoGloss: true);
            probe.sources = sources.ToArray();
            probe.references = controls.ToArray();
            EditorSceneManager.SaveScene(scene, Scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
            BridgeSettings.instance.SaveRules();
            AssetDatabase.SaveAssets();
            File.WriteAllLines("standard-sources.tsv", SourceHashes());
            var audit = Audit.Run(new[] { Scene }, true, false);
            WebBuild.Check(audit);
            if (audit.recipe.entries.Count != sources.Count) throw new Exception(audit.Text);
            WebBuild.Apply(audit);
            if (!File.ReadAllLines("standard-sources.tsv").SequenceEqual(SourceHashes())) throw new Exception("Preparing changed a source material.");
            Debug.Log("STANDARD_PLAN PASS " + sources.Count);
        }

        public static void Web()
        {
            WebBuild.Verify();
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
            Build(BuildTarget.WebGL, "Players/Web");
        }

        public static void Windows() => Build(BuildTarget.StandaloneWindows64, "Players/Desktop/StandardSurfaces.exe");

        static void Build(BuildTarget target, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report = BuildPipeline.BuildPlayer(new[] { Scene }, path, target, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0) throw new Exception("Player build failed.");
            if (!File.ReadAllLines("standard-sources.tsv").SequenceEqual(SourceHashes())) throw new Exception("The player build changed a source material.");
        }
    }
}
