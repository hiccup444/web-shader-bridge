using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class LegacyScene
    {
        public const string Control = "Stock URP control";
        public const string PathName = "Assets/LegacyCases.unity";
        public static readonly string[] Names =
        {
            "Legacy Shaders/Particles/Alpha Blended Premultiply", "Legacy Shaders/Particles/Alpha Blended",
            "Legacy Shaders/Particles/Multiply (Double)", "Legacy Shaders/Particles/VertexLit Blended",
            "Legacy Shaders/Particles/Additive (Soft)", "Legacy Shaders/Particles/Multiply",
            "Legacy Shaders/Particles/Additive", "Legacy Shaders/Particles/Blend",
            "Legacy Shaders/Particles/Anim Alpha Blended", "Legacy Shaders/Particles/~Additive-Multiply",
            "Mobile/Particles/Additive", "Mobile/Particles/Multiply", "Mobile/Particles/Alpha Blended",
            "Mobile/Particles/VertexLit Blended"
        };

        public static void Native()
        {
            var scene = EditorSceneManager.OpenScene("Assets/ParticlePairs.unity");
            var probe = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<ParticleComparison>()).Single();
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ParticlePairs/Atlas.asset");
            GraphicsSettings.defaultRenderPipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/ParticlePairs/Pipeline.asset");
            if (!AssetDatabase.IsValidFolder("Assets/LegacyCases")) AssetDatabase.CreateFolder("Assets", "LegacyCases");
            var origins = new List<string> { "shader\tsource" };
            var materials = new Material[Names.Length];
            for (int i = 0; i < Names.Length; i++)
            {
                var shader = Shader.Find(Names[i]);
                string origin = "Editor";
                if (!shader || shader.name != Names[i])
                {
                    string path = "Assets/LegacyCases/Source" + i + ".shader";
                    File.Copy("Library/LegacyParticleSources/" + Names[i].Replace('/', '_') + ".txt", path, true);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                    shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                    origin = "Unity source archive";
                }
                if (!shader || shader.name != Names[i]) throw new Exception("Missing Unity shader " + Names[i]);
                origins.Add(Names[i] + "\t" + origin);
                string materialPath = "Assets/LegacyCases/Particle" + i + ".mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (!material) material = new Material(shader);
                if (material.shader != shader) throw new Exception("Mismatched source material for " + Names[i]);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", atlas);
                if (material.HasProperty("_TintColor")) material.SetColor("_TintColor", new Color(.25f, .7f, .9f, .72f));
                if (!AssetDatabase.Contains(material)) AssetDatabase.CreateAsset(material, materialPath);
                else EditorUtility.SetDirty(material);
                materials[i] = material;
            }
            File.WriteAllLines("legacy-origins.tsv", origins);
            var sentinel = AssetDatabase.LoadAssetAtPath<Material>("Assets/ParticlePairs/Unlit Fade reference.mat");
            if (!sentinel || sentinel.shader.name != "Universal Render Pipeline/Particles/Unlit") throw new Exception("Missing stock URP control.");
            var inputs = materials.Concat(new[] { sentinel }).ToArray();
            Bind(probe, inputs);
            probe.gameObject.AddComponent<LegacyPipelineProbe>().stage = "native";
            probe.labels = Names.Concat(new[] { Control }).ToArray();
            probe.source = probe.reference = inputs;
            probe.captureNative = true;
            probe.builtIn = true;
            EditorSceneManager.SaveScene(scene, PathName);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(PathName, true) };
            AssetDatabase.SaveAssets();
            Build();
        }

        public static void Bind(ParticleComparison probe, Material[] materials)
        {
            var previous = GameObject.Find("Legacy particle bindings");
            if (previous) UnityEngine.Object.DestroyImmediate(previous);
            var bindings = new GameObject("Legacy particle bindings");
            foreach (var material in materials)
            {
                var emitter = new GameObject(material.shader.name);
                emitter.transform.SetParent(bindings.transform);
                var particles = emitter.AddComponent<ParticleSystem>();
                var main = particles.main;
                main.playOnAwake = false;
                var emission = particles.emission;
                emission.enabled = false;
                particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            }
            probe.particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = materials[0];
        }

        public static void Build()
        {
            Directory.CreateDirectory("Players");
            var result = BuildPipeline.BuildPlayer(new[] { PathName }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
            if (result.summary.result != BuildResult.Succeeded || result.summary.totalErrors != 0)
                throw new Exception("Legacy particle Web build failed.");
        }
    }
}
