using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class ParticleBuild
    {
        const string ScenePath = "Assets/ParticlePairs.unity";
        const string Folder = "Assets/ParticlePairs";
        static readonly string[] Modes = { "Opaque", "Cutout", "Fade", "Premultiplied", "Additive", "Subtractive", "Multiply" };

        static void Validate(Material material)
        {
            var editor = UnityEditor.Editor.CreateEditor(material) as MaterialEditor;
            try
            {
                if (editor == null || editor.customShaderGUI == null) throw new Exception("Missing stock shader Inspector for " + material.shader.name);
                editor.customShaderGUI.ValidateMaterial(material);
            }
            finally { if (editor) Object.DestroyImmediate(editor); }
        }

        static void Set(Material material, string name, float value)
        {
            if (material.HasProperty(name)) material.SetFloat(name, value);
        }

        public static void UseLinearColor()
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;
            AssetDatabase.SaveAssets();
        }

        public static void Prepare()
        {
            File.WriteAllText("particle-color-space.txt", PlayerSettings.colorSpace.ToString());
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "ParticlePairs");
            var data = ScriptableObject.CreateInstance<UniversalRendererData>();
            data.copyDepthMode = CopyDepthMode.AfterOpaques;
            AssetDatabase.CreateAsset(data, Folder + "/Renderer.asset");
            var pipeline = UniversalRenderPipelineAsset.Create(data);
            pipeline.supportsCameraDepthTexture = true;
            pipeline.supportsCameraOpaqueTexture = true;
            pipeline.supportsHDR = false;
            pipeline.msaaSampleCount = 1;
            AssetDatabase.CreateAsset(pipeline, Folder + "/Pipeline.asset");
            GraphicsSettings.defaultRenderPipeline = pipeline;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Particle camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(0, 0, -4);
            camera.fieldOfView = 37.3f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 20;
            camera.backgroundColor = new Color(.08f, .13f, .24f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.GetUniversalAdditionalCameraData().requiresDepthOption = CameraOverrideOption.On;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(36, -40, 0);
            sun.intensity = .6f;
            RenderSettings.reflectionIntensity = 0;
            sun.shadows = LightShadows.None;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.35f, .35f, .35f);
            var background = GameObject.CreatePrimitive(PrimitiveType.Cube);
            background.transform.position = new Vector3(0, 0, .42f);
            background.transform.localScale = new Vector3(6, 6, .1f);
            var checker = new Texture2D(32, 32, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                    checker.SetPixel(x, y, ((x + y / 3) / 3 + y / 4) % 2 == 0 ? new Color(.74f, .60f, .36f) : new Color(.15f, .29f, .58f));
            checker.Apply();
            AssetDatabase.CreateAsset(checker, Folder + "/Background texture.asset");
            var normal = new Texture2D(8, 8, TextureFormat.RGBA32, false, true);
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++) normal.SetPixel(x, y, new Color(1, .65f, .9f, .9f));
            normal.Apply();
            AssetDatabase.CreateAsset(normal, Folder + "/Particle normal.asset");
            var back = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            back.SetTexture("_BaseMap", checker);
            AssetDatabase.CreateAsset(back, Folder + "/Background.mat");
            background.GetComponent<Renderer>().sharedMaterial = back;
            var ps = new GameObject("Two particles").AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = 45;
            main.startSpeed = 0;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 2;
            sheet.numTilesY = 1;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(.33f);
            var psRenderer = ps.GetComponent<ParticleSystemRenderer>();
            psRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            psRenderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream> { ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV, ParticleSystemVertexStream.UV2, ParticleSystemVertexStream.AnimBlend });
            var texture = new Texture2D(32, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 32; x++)
                {
                    float alpha = (x / 4 + y / 4) % 2 == 0 ? .88f : .16f;
                    texture.SetPixel(x, y, x < 16 ? new Color(.9f, .39f, .18f, alpha) : new Color(.18f, .83f, .63f, alpha));
                }
            texture.Apply();
            AssetDatabase.CreateAsset(texture, Folder + "/Atlas.asset");
            var source = new List<Material>();
            var reference = new List<Material>();
            var labels = new List<string>();
            foreach (bool lit in new[] { false, true })
                foreach (int mode in new[] { 0, 1, 2, 3, 4, 5, 6 })
                    Add(lit, mode, "", false, false, false, 0);
            Add(false, 2, " flipbook", true, false, false, 0);
            Add(false, 2, " soft particles", false, true, false, 0);
            Add(false, 2, " camera fade", false, false, true, 0);
            Add(false, 2, " subtractive tint", false, false, false, 2);
            Add(false, 2, " emission", false, false, false, 0);
            Add(false, 2, " stored emission off", false, false, false, 0);
            Add(false, 2, " distortion", false, false, false, 0);
            Add(true, 2, " custom queue and UV", false, false, false, 0);
            void Add(bool lit, int mode, string extra, bool flipbook, bool soft, bool fade, int tintMode)
            {
                string label = (lit ? "Lit " : "Unlit ") + Modes[mode] + extra;
                var from = new Material(Shader.Find(lit ? "Particles/Standard Surface" : "Particles/Standard Unlit"));
                var to = new Material(Shader.Find("Universal Render Pipeline/Particles/" + (lit ? "Lit" : "Unlit")));
                var tint = new Color(.75f, .83f, .92f, .82f);
                from.SetTexture("_MainTex", texture);
                from.SetColor("_Color", tint);
                from.SetFloat("_Mode", mode);
                to.SetTexture("_BaseMap", texture);
                to.SetColor("_BaseColor", tint);
                Set(to, "_Surface", mode >= 2 ? 1 : 0);
                Set(to, "_Blend", mode == 3 ? 1 : mode == 4 || mode == 5 ? 2 : mode == 6 ? 3 : 0);
                Set(to, "_AlphaClip", mode == 1 ? 1 : 0);
                Set(to, "_BlendOp", mode == 5 ? (int)BlendOp.ReverseSubtract : (int)BlendOp.Add);
                Set(to, "_BlendModePreserveSpecular", 0);
                Set(from, "_FlipbookMode", flipbook ? 1 : 0);
                Set(to, "_FlipbookBlending", flipbook ? 1 : 0);
                bool emissionOn = extra == " emission";
                bool distortion = extra == " distortion";
                Set(from, "_EmissionEnabled", emissionOn ? 1 : 0);
                if (emissionOn || extra == " stored emission off")
                {
                    var glow = new Color(.65f, .18f, .42f);
                    from.SetTexture("_EmissionMap", texture);
                    from.SetColor("_EmissionColor", glow);
                    to.SetTexture("_EmissionMap", texture);
                    to.SetColor("_EmissionColor", glow);
                }
                if (extra == " custom queue and UV")
                {
                    foreach (var pair in new[] { (from, "_MainTex"), (to, "_BaseMap") })
                    {
                        pair.Item1.SetTextureScale(pair.Item2, new Vector2(.63f, .79f));
                        pair.Item1.SetTextureOffset(pair.Item2, new Vector2(.12f, .23f));
                    }
                }
                Set(from, "_Glossiness", .76f);
                Set(to, "_Smoothness", .76f);
                foreach (var mat in new[] { from, to })
                {
                    Set(mat, "_Cutoff", .4f);
                    if (distortion)
                    {
                        Set(mat, "_DistortionEnabled", 1);
                        Set(mat, "_DistortionStrength", 1);
                        Set(mat, "_DistortionBlend", .12f);
                        mat.SetTexture("_BumpMap", normal);
                    }
                    Set(mat, "_ColorMode", tintMode);
                    Set(mat, "_SoftParticlesEnabled", soft ? 1 : 0);
                    Set(mat, "_SoftParticlesNearFadeDistance", .05f);
                    Set(mat, "_SoftParticlesFarFadeDistance", .9f);
                    Set(mat, "_CameraFadingEnabled", fade ? 1 : 0);
                    Set(mat, "_CameraNearFadeDistance", .6f);
                    Set(mat, "_CameraFarFadeDistance", 3.6f);
                    Set(mat, "_Metallic", .2f);
                    Validate(mat);
                }
                if (emissionOn) to.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                if (emissionOn) to.EnableKeyword("_EMISSION");
                else to.DisableKeyword("_EMISSION");
                if (extra == " custom queue and UV") { from.renderQueue = 3117; to.renderQueue = 3117; }
                AssetDatabase.CreateAsset(from, Folder + "/" + label + ".mat");
                AssetDatabase.CreateAsset(to, Folder + "/" + label + " reference.mat");
                source.Add(from); reference.Add(to); labels.Add(label);
            }
            var probe = camera.gameObject.AddComponent<ParticleComparison>();
            probe.view = camera;
            probe.particles = ps;
            probe.background = background.transform;
            probe.source = source.ToArray();
            probe.reference = reference.ToArray();
            probe.labels = labels.ToArray();
            psRenderer.sharedMaterial = source[0];
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
            AssetDatabase.SaveAssets();
        }

        public static void Variants()
        {
            string folder = AssetDatabase.GenerateUniqueAssetPath("Assets/ParticleVariant");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            var previousScenes = EditorBuildSettings.scenes;
            var settings = BridgeSettings.instance;
            var rules = settings.fallbacks.ToArray();
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("Particle camera").AddComponent<Camera>();
                var parent = new Material(Shader.Find("Particles/Standard Unlit"));
                parent.SetFloat("_Mode", 4);
                Validate(parent);
                AssetDatabase.CreateAsset(parent, folder + "/Parent.mat");
                var child = new Material(parent) { parent = parent };
                child.RevertAllPropertyOverrides();
                if (child.IsPropertyOverriden("_Mode") || child.GetFloat("_Mode") != 4)
                    throw new Exception("The fixture child must inherit additive mode from its parent.");
                var tint = new Color(.17f, .51f, .78f, .9f);
                child.SetColor("_Color", tint);
                child.SetTextureScale("_MainTex", new Vector2(.7f, .8f));
                AssetDatabase.CreateAsset(child, folder + "/Child.mat");
                new GameObject("Emitter").AddComponent<ParticleSystem>().GetComponent<ParticleSystemRenderer>().sharedMaterial = child;
                string path = folder + "/Variant.unity";
                EditorSceneManager.SaveScene(scene, path);
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
                var rule = FallbackSuggestions.Suggest(child, Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                rule.alwaysUseOnWeb = true;
                settings.fallbacks.Add(rule);
                settings.SaveRules();
                AssetDatabase.SaveAssets();
                WebBuild.Apply(Audit.Run(new[] { path }, true, false));
                void Check(BlendOp expected)
                {
                    var table = AssetDatabase.LoadAssetAtPath<WebMaterialTable>(Recipe.PathName);
                    var result = table.replacements[Array.IndexOf(table.originals, child)];
                    if (result.GetFloat("_Surface") != 1 || result.GetFloat("_Blend") != 2 ||
                        result.GetFloat("_BlendOp") != (float)expected || result.GetColor("_BaseColor") != tint ||
                        result.GetTextureScale("_BaseMap") != new Vector2(.7f, .8f))
                        throw new Exception("Changed particle variant parent or child properties did not reach the approved table. Expected " + expected +
                            ", observed " + result.GetFloat("_BlendOp") + ", tint " + result.GetColor("_BaseColor") + ", UV " + result.GetTextureScale("_BaseMap"));
                }
                Check(BlendOp.Add);
                string plan = File.ReadAllText(Recipe.PathName);
                parent.SetFloat("_Mode", 5);
                Validate(parent);
                EditorUtility.SetDirty(parent);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                if (child.IsPropertyOverriden("_Mode") || child.GetFloat("_Mode") != 5)
                    throw new Exception("The source child did not inherit the changed parent blend.");
                WebBuild.Verify();
                if (File.ReadAllText(Recipe.PathName) != plan) throw new Exception("A parent-only change rewrote the approved plan.");
                Check(BlendOp.ReverseSubtract);
                var direct = new GameObject("Script with a direct material").AddComponent<ParticleComparison>();
                direct.enabled = false;
                direct.source = new[] { parent };
                EditorSceneManager.SaveScene(scene, path);
                if (!Audit.Run(new[] { path }, true, false).unresolved.Contains(parent))
                    throw new Exception("A direct serialized reference to the parent was hidden.");
                Object.DestroyImmediate(direct.gameObject);
                EditorSceneManager.SaveScene(scene, path);
                settings.dynamicRoots.Add(parent);
                try
                {
                    if (!Audit.Run(new[] { path }, true, false).unresolved.Contains(parent))
                        throw new Exception("The explicitly registered parent was hidden.");
                }
                finally { settings.dynamicRoots.Remove(parent); }
                parent.SetFloat("_Mode", 7);
                var obsolete = Audit.PreviewAsset(child);
                if (!obsolete.unresolved.Contains(child) || !obsolete.errors.Any(e => e.Contains("custom Web replacement")))
                    throw new Exception("Preview did not expose the obsolete particle rule for repair.");
                Debug.Log("PARTICLE_VARIANT PASS parent blend updated, child tint and UV retained, direct and dynamic parent references preserved, obsolete rule returned for repair");
            }
            finally
            {
                EditorBuildSettings.scenes = previousScenes;
                settings.fallbacks.Clear();
                settings.fallbacks.AddRange(rules);
                settings.SaveRules();
            }
        }

        public static void NestedParents()
        {
            string folder = AssetDatabase.GenerateUniqueAssetPath("Assets/ParticleParents");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            var root = new Material(Shader.Find("Particles/Standard Unlit"));
            var middle = new Material(root.shader);
            var leaf = new Material(root.shader);
            var table = ScriptableObject.CreateInstance<WebMaterialTable>();
            AssetDatabase.CreateAsset(root, folder + "/Root.mat");
            middle.parent = root;
            middle.RevertAllPropertyOverrides();
            AssetDatabase.CreateAsset(middle, folder + "/Middle.mat");
            leaf.parent = middle;
            leaf.RevertAllPropertyOverrides();
            leaf.name = "Embedded child";
            AssetDatabase.CreateAsset(table, folder + "/Emitter.asset");
            AssetDatabase.AddObjectToAsset(leaf, table);
            table.originals = new[] { leaf };
            EditorUtility.SetDirty(table);
            var first = ScriptableObject.CreateInstance<ParticleInputs>();
            var second = ScriptableObject.CreateInstance<ParticleInputs>();
            second.material = root;
            AssetDatabase.CreateAsset(second, folder + "/Second.asset");
            first.nested = second;
            AssetDatabase.CreateAsset(first, folder + "/First.asset");
            AssetDatabase.SaveAssets();
            var settings = BridgeSettings.instance;
            var preloaded = PlayerSettings.GetPreloadedAssets();
            settings.dynamicRoots.Add(table);
            try
            {
                void Check(bool useRoot, bool useMiddle)
                {
                    var inventory = Inventory.Collect(Array.Empty<string>(), false);
                    bool Included(Material m)
                    {
                        string path = AssetDatabase.GetAssetPath(m);
                        return inventory.used.Contains(path) && inventory.IncludesMaterial(path, m);
                    }
                    if (Included(root) != useRoot || Included(middle) != useMiddle || !Included(leaf))
                        throw new Exception("Unexpected nested material usage: root=" + Included(root) + " middle=" + Included(middle) + " child=" + Included(leaf));
                }
                Check(false, false);
                PlayerSettings.SetPreloadedAssets(preloaded.Concat(new Object[] { first }).ToArray());
                Check(true, false);
                table.replacements = new[] { middle };
                EditorUtility.SetDirty(table);
                AssetDatabase.SaveAssets();
                Check(true, true);
                Debug.Log("PARTICLE_PARENTS PASS nested variant, preloaded holder chain and independent embedded reference");
            }
            finally
            {
                settings.dynamicRoots.Remove(table);
                PlayerSettings.SetPreloadedAssets(preloaded);
            }
        }

        public static void CameraTextures()
        {
            const string coverage = "Assets/ParticleCameraCoverage.unity";
            string original = AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline);
            var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Folder + "/Pipeline.asset");
            var pipeline = Object.Instantiate(source);
            string pipelinePath = AssetDatabase.GenerateUniqueAssetPath("Assets/Particle coverage pipeline.asset");
            AssetDatabase.CreateAsset(pipeline, pipelinePath);
            var rows = new List<string> { "case\ttexture\texpected\tblocking\tsetting" };
            try
            {
                GraphicsSettings.defaultRenderPipeline = pipeline;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camera = new GameObject("Particle coverage camera").AddComponent<Camera>();
                var data = camera.GetUniversalAdditionalCameraData();
                data.requiresDepthOption = CameraOverrideOption.UsePipelineSettings;
                data.requiresColorOption = CameraOverrideOption.UsePipelineSettings;
                var renderer = new GameObject("Particle emitter").AddComponent<ParticleSystem>().GetComponent<ParticleSystemRenderer>();
                void Check(string label, string asset, string texture, bool available, bool expected)
                {
                    var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/" + asset + ".mat");
                    renderer.sharedMaterial = material;
                    pipeline.supportsCameraDepthTexture = available;
                    pipeline.supportsCameraOpaqueTexture = available;
                    EditorSceneManager.SaveScene(scene, coverage);
                    var audit = Audit.Run(new[] { coverage }, true, false);
                    var finding = audit.graphIssues.FirstOrDefault(g => g.material == material && g.texture == texture && g.blocking);
                    rows.Add(label + "\t" + texture + "\t" + expected + "\t" + (finding != null) + "\t" + finding?.setting?.field);
                    if ((finding != null) != expected || (expected && finding.setting == null)) Debug.Log("PARTICLE_CAMERA_MISMATCH " + label + "\n" + audit.Text);
                }
                Check("soft edges need depth", "Unlit Fade soft particles", GraphResources.Depth, false, true);
                Check("depth available", "Unlit Fade soft particles", GraphResources.Depth, true, false);
                Check("distortion needs opaque color", "Unlit Fade distortion", GraphResources.Color, false, true);
                Check("opaque color available", "Unlit Fade distortion", GraphResources.Color, true, false);
                Check("stock URP soft edges need depth", "Unlit Fade soft particles reference", GraphResources.Depth, false, true);
                Check("distance fade uses camera position", "Unlit Fade camera fade", GraphResources.Depth, false, false);
                Check("ordinary fade leaves color unread", "Unlit Fade", GraphResources.Color, false, false);
                File.WriteAllLines("particle-camera.tsv", rows);
                if (rows.Skip(1).Select(r => r.Split('\t')).Any(s => s[2] != s[3] || s[2] == "True" && s[4].Length == 0))
                    throw new Exception("Unexpected particle camera dependencies. See particle-camera.tsv.");
            }
            finally
            {
                GraphicsSettings.defaultRenderPipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(original);
                AssetDatabase.SaveAssets();
                AssetDatabase.DeleteAsset(pipelinePath);
            }
        }

        public static void Windows()
        {
            Directory.CreateDirectory("Players/Desktop");
            var build = BuildPipeline.BuildPlayer(new[] { ScenePath }, "Players/Desktop/Particles.exe", BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (build.summary.result != BuildResult.Succeeded || build.summary.totalErrors != 0) throw new Exception("Particle Windows build failed.");
        }

        public static void Web()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var probe = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ParticleComparison>()).Single();
            var states = new List<string> { "case\tproperty\texpected\tconverted" };
            var settings = BridgeSettings.instance;
            settings.fallbacks.RemoveAll(r => r?.material && AssetDatabase.GetAssetPath(r.material).StartsWith(Folder + "/", StringComparison.Ordinal));
            for (int i = 0; i < probe.source.Length; i++)
            {
                var from = probe.source[i];
                var expected = probe.reference[i];
                var rule = FallbackSuggestions.Suggest(from, expected.shader);
                rule.alwaysUseOnWeb = true;
                settings.fallbacks.Add(rule);
            }
            settings.SaveRules();
            var audit = Audit.Run(new[] { ScenePath }, true, false);
            WebBuild.Apply(audit);
            if (audit.recipe.entries.Count != probe.source.Length) throw new Exception("Expected a replacement for each particle case.\n" + audit.Text);
            var table = AssetDatabase.LoadAssetAtPath<WebMaterialTable>(Recipe.PathName);
            for (int i = 0; i < probe.source.Length; i++)
            {
                var expected = probe.reference[i];
                var target = table.replacements[Array.IndexOf(table.originals, probe.source[i])];
                foreach (string key in new[] { "_Surface", "_Blend", "_AlphaClip", "_ZWrite", "_SrcBlend", "_DstBlend", "_BlendOp", "_FlipbookBlending", "_Smoothness", "_ColorMode" })
                    if (expected.HasProperty(key)) states.Add(probe.labels[i] + "\t" + key + "\t" + expected.GetFloat(key) + "\t" + target.GetFloat(key));
                foreach (string key in new[] { "_SURFACE_TYPE_TRANSPARENT", "_ALPHATEST_ON", "_ALPHAPREMULTIPLY_ON", "_ALPHAMODULATE_ON", "_FLIPBOOKBLENDING_ON", "_SOFTPARTICLES_ON", "_FADING_ON", "_EMISSION", "_DISTORTION_ON" })
                    states.Add(probe.labels[i] + "\t" + key + "\t" + expected.IsKeywordEnabled(key) + "\t" + target.IsKeywordEnabled(key));
                states.Add(probe.labels[i] + "\trenderQueue\t" + expected.renderQueue + "\t" + target.renderQueue);
                states.Add(probe.labels[i] + "\trenderType\t" + expected.GetTag("RenderType", false) + "\t" + target.GetTag("RenderType", false));
                states.Add(probe.labels[i] + "\tuvScale\t" + expected.GetTextureScale("_BaseMap") + "\t" + target.GetTextureScale("_BaseMap"));
                states.Add(probe.labels[i] + "\tuvOffset\t" + expected.GetTextureOffset("_BaseMap") + "\t" + target.GetTextureOffset("_BaseMap"));
            }
            File.WriteAllLines("particle-states.tsv", states);
            Directory.CreateDirectory("Players");
            var build = BuildPipeline.BuildPlayer(new[] { ScenePath }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
            if (build.summary.result != BuildResult.Succeeded || build.summary.totalErrors != 0) throw new Exception("Particle player failed.");
        }
    }
}
