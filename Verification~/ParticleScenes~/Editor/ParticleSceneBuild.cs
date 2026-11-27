using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
#if PARTICLE_SCENE_URP
using Fieldwork.WebShaderBridge.Editor;
using UnityEngine.Rendering.Universal;
#endif

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class ParticleSceneBuild
    {
        const string Folder = "Assets/SceneInputs";
        const string Scene = Folder + "/Particle.unity";

        public static void Web()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "SceneInputs");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var probe = new GameObject("Particle measurements").AddComponent<ParticleSceneProbe>();
            var view = probe.view = new GameObject("Camera").AddComponent<Camera>();
            view.tag = "MainCamera";
            view.transform.position = new Vector3(0, 0, -2);
            view.orthographic = true;
            view.orthographicSize = 1.5f;
            view.nearClipPlane = .1f;
            view.farClipPlane = 20;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(0, 0, 0, .25f);
            view.allowHDR = view.allowMSAA = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            RenderSettings.reflectionIntensity = 0;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 3;
            RenderSettings.fogEndDistance = 7;
            RenderSettings.fogColor = Color.green;
            var point = probe.point = new GameObject("Small point light").AddComponent<Light>();
            point.type = LightType.Point;
            point.transform.position = new Vector3(0, 0, -.30f);
            point.intensity = 3;
            point.range = .90f;
            point.shadows = LightShadows.None;
            var emitter = probe.emitter = new GameObject("Particle").AddComponent<ParticleSystem>();
            emitter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = emitter.main;
            main.playOnAwake = false;
            main.startSpeed = 0;
            var shape = emitter.shape;
            shape.enabled = false;
            var emission = emitter.emission;
            emission.enabled = false;
            var draw = emitter.GetComponent<ParticleSystemRenderer>();
            draw.renderMode = ParticleSystemRenderMode.Mesh;
            draw.alignment = ParticleSystemRenderSpace.World;
            draw.enableGPUInstancing = false;
            draw.SetActiveVertexStreams(new List<ParticleSystemVertexStream> { ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV });

            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.SetPixels32(new[] { new Color32(255, 255, 255, 128) });
            texture.Apply();
            AssetDatabase.CreateAsset(texture, Folder + "/Half alpha.asset");
            var mats = new List<Material>();
            var labels = new List<string>();
            foreach (var name in new[] { "legacy", "mobile" })
            {
                var shader = Shader.Find((name == "legacy" ? "Legacy Shaders" : "Mobile") + "/Particles/VertexLit Blended");
                if (!shader) throw new Exception("Missing " + name + " shader");
                var mat = new Material(shader);
                mat.SetTexture("_MainTex", texture);
                mat.SetColor("_EmisColor", new Color(.85f, .16f, .10f, 0));
                AssetDatabase.CreateAsset(mat, Folder + "/" + name + ".mat");
                mats.Add(mat);
                labels.Add(name);
            }
            draw.sharedMaterial = mats[0];
#if PARTICLE_SCENE_URP
            probe.urp = true;
            var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(renderer, Folder + "/Renderer.asset");
            var pipeline = UniversalRenderPipelineAsset.Create(renderer);
            pipeline.supportsHDR = false;
            pipeline.msaaSampleCount = 1;
            AssetDatabase.CreateAsset(pipeline, Folder + "/Pipeline.asset");
            GraphicsSettings.defaultRenderPipeline = pipeline;
            if (pipeline.additionalLightsRenderingMode != LightRenderingMode.PerPixel || pipeline.maxAdditionalLightsCount < 1)
                throw new Exception("The lighting control requires per-pixel additional lights.");
            var target = Shader.Find("Universal Render Pipeline/Particles/Lit");
            var settings = BridgeSettings.instance;
            foreach (var source in mats.ToArray())
            {
                if (FallbackSuggestions.Targets(source, true)[0] != target) throw new Exception("Unexpected suggested shader.");
                var rule = FallbackSuggestions.Suggest(source, target);
                rule.alwaysUseOnWeb = true;
                settings.fallbacks.Add(rule);
            }
            settings.SaveRules();
            var reference = new Material(target);
            reference.SetTexture("_BaseMap", texture);
            reference.SetTexture("_EmissionMap", texture);
            reference.SetColor("_EmissionColor", mats[0].GetColor("_EmisColor"));
            reference.SetFloat("_Surface", 1);
            reference.SetFloat("_Blend", 0);
            reference.SetFloat("_BlendModePreserveSpecular", 0);
            reference.SetFloat("_Cull", (int)CullMode.Off);
            reference.SetFloat("_Smoothness", 0);
            reference.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            var inspector = (MaterialEditor)UnityEditor.Editor.CreateEditor(reference);
            try { inspector.customShaderGUI.ValidateMaterial(reference); }
            finally { UnityEngine.Object.DestroyImmediate(inspector); }
            AssetDatabase.CreateAsset(reference, Folder + "/URP control.mat");
            mats.Add(reference);
            labels.Add("reference");
#else
            point.renderMode = LightRenderMode.ForceVertex;
#endif
            probe.materials = mats.ToArray();
            probe.labels = labels.ToArray();
            EditorSceneManager.SaveScene(scene, Scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
            PlayerSettings.colorSpace = ColorSpace.Gamma;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
            AssetDatabase.SaveAssets();
#if PARTICLE_SCENE_URP
            var audit = Audit.Run(new[] { Scene }, true, false);
            if (!audit.recipe.entries.Select(e => e.material.Load<Material>()).ToHashSet().SetEquals(mats.Take(2)))
                throw new Exception("Expected two approved particle replacements. " + audit.Text);
            WebBuild.Apply(audit);
#endif
            Directory.CreateDirectory("Players");
            var build = BuildPipeline.BuildPlayer(new[] { Scene }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
            if (build.summary.result != BuildResult.Succeeded || build.summary.totalErrors != 0)
                throw new Exception("Particle scene build failed.");
        }
    }
}
