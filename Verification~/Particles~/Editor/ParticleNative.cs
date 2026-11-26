using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class ParticleNative
    {
        public static void BuiltIn() => Build(true);
        public static void Urp() => Build(false);

        static void Validate(Material material)
        {
            var editor = (MaterialEditor)UnityEditor.Editor.CreateEditor(material);
            try { editor.customShaderGUI.ValidateMaterial(material); }
            finally { Object.DestroyImmediate(editor); }
        }

        static void Build(bool builtIn)
        {
            var scene = EditorSceneManager.OpenScene("Assets/ParticlePairs.unity");
            var probe = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ParticleComparison>()).Single();
            string folder = "Assets/" + (builtIn ? "BuiltinNative" : "UrpNative");
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            GraphicsSettings.defaultRenderPipeline = builtIn ? null : AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/ParticlePairs/Pipeline.asset");
            QualitySettings.renderPipeline = null;
            QualitySettings.softParticles = true;
            probe.captureNative = true;
            probe.builtIn = builtIn;
            probe.view.depthTextureMode |= DepthTextureMode.Depth;
            if (builtIn)
            {
                var surface = probe.background.GetComponent<Renderer>();
                var background = new Material(Shader.Find("Unlit/Texture"));
                background.mainTexture = surface.sharedMaterial.GetTexture("_BaseMap");
                AssetDatabase.CreateAsset(background, folder + "/Background.mat");
                surface.sharedMaterial = background;
            }

            var source = new List<Material>(probe.source);
            var reference = new List<Material>(probe.reference);
            var labels = new List<string>(probe.labels);
            var atlas = (Texture2D)source[0].GetTexture("_MainTex");
            var premultiplied = Object.Instantiate(atlas);
            var pixels = atlas.GetPixels();
            for (int i = 0; i < pixels.Length; i++)
            {
                var color = pixels[i];
                pixels[i] = new Color(color.r * color.a, color.g * color.a, color.b * color.a, color.a);
            }
            premultiplied.SetPixels(pixels);
            premultiplied.Apply();
            AssetDatabase.CreateAsset(premultiplied, folder + "/Premultiplied atlas.asset");
            void Extra(string name, string basis, Action<Material, Material> configure)
            {
                int index = labels.IndexOf(basis);
                var from = new Material(source[index]);
                var to = new Material(reference[index]);
                configure(from, to);
                Validate(from);
                Validate(to);
                AssetDatabase.CreateAsset(from, folder + "/" + name + " original.mat");
                AssetDatabase.CreateAsset(to, folder + "/" + name + " target.mat");
                labels.Add(name);
                source.Add(from);
                reference.Add(to);
            }
            Extra("Unlit reverse subtract", "Unlit Additive", (from, to) => {
                from.SetFloat("_Mode", 5);
                to.SetFloat("_BlendOp", (int)BlendOp.ReverseSubtract);
            });
            Extra("Unlit multiply camera fade", "Unlit Multiply", (from, to) => {
                from.SetFloat("_CameraFadingEnabled", 1);
                to.SetFloat("_CameraFadingEnabled", 1);
            });
            Extra("Unlit premultiplied atlas", "Unlit Premultiplied", (from, to) => {
                from.SetTexture("_MainTex", premultiplied);
                to.SetTexture("_BaseMap", premultiplied);
            });
            Extra("Unlit premultiplied atlas camera fade", "Unlit premultiplied atlas", (from, to) => {
                from.SetFloat("_CameraFadingEnabled", 1);
                to.SetFloat("_CameraFadingEnabled", 1);
            });
            probe.source = source.ToArray();
            probe.reference = reference.ToArray();
            probe.labels = labels.ToArray();
            var path = folder + "/Capture.unity";
            EditorSceneManager.SaveScene(scene, path);
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
            AssetDatabase.SaveAssets();
            var build = BuildPipeline.BuildPlayer(new[] { path }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
            if (build.summary.result != BuildResult.Succeeded || build.summary.totalErrors != 0) throw new Exception("Native particle build failed.");
        }
    }
}
