using System;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class DecalChecks
    {
        public static void Build()
        {
            AuditProjector();
            WebBuild.Verify();
            DecalScene.Build();
        }

#if WSB_DECAL_CASES
        public static void ReplaceVariant()
        {
            var bad = AssetDatabase.LoadAssetAtPath<Material>("Assets/BadProjector.mat");
            var good = AssetDatabase.LoadAssetAtPath<Material>("Assets/BlueProjector.mat");
            var stock = AssetDatabase.LoadAssetAtPath<Material>(DecalScene.MaterialPath);
            var scenes = new[] { DecalScene.VariantsPath };
            var before = Audit.Run(scenes, true, false);
            if (!before.problems.TryGetValue(bad, out var reason) || !reason.Contains("FIELDWORK_PROJECTOR_BAD_LOW") || before.unresolved.Contains(good))
                throw new Exception("Expected a Web failure only for BAD with the Low blend.\n" + before.Text);
            var map = new FallbackRule { material = bad, fallback = stock.shader };
            var previous = EditorBuildSettings.scenes;
            try
            {
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(DecalScene.VariantsPath, true) };
                BridgeSettings.instance.fallbacks.Add(map);
                BridgeSettings.instance.SaveRules();
                var after = Audit.Run(scenes, true, false);
                WebBuild.Apply(after);
                if (after.recipe.entries.Count != 1 || !after.programs[good.shader].kept.Any() || !after.programs[good.shader].replaced.Any())
                    throw new Exception("Expected one replacement and one retained projector.\n" + after.Text);
                var snapshot = new[] { "Assets/BadProjector.mat", "Assets/BlueProjector.mat", DecalScene.VariantsPath }.ToDictionary(p => p, File.ReadAllBytes);
                DecalScene.BuildVariants();
                if (snapshot.Any(x => !x.Value.SequenceEqual(File.ReadAllBytes(x.Key)))) throw new Exception("The Web build changed a source projector.");
                Debug.Log("DECAL_CASE replacing BAD+LOW preserves the shared original projector");
            }
            finally
            {
                EditorBuildSettings.scenes = previous;
                BridgeSettings.instance.fallbacks.Remove(map);
                BridgeSettings.instance.SaveRules();
            }
        }

        public static void DepthAudit() => CheckDepth(false);
        public static void DepthCompatibilityAudit() => CheckDepth(true);

        static void CheckDepth(bool compatibility)
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/DepthSources/Pipeline.asset");
            var shader = Shader.Find("FieldworkTests/TransparentDepthProbe");
            if (!pipeline || !shader) throw new Exception("Build the depth player first.");
            var graph = GraphicsSettings.GetRenderPipelineSettings<RenderGraphSettings>();
            bool previous = graph.enableRenderCompatibilityMode;
            try
            {
                graph.enableRenderCompatibilityMode = compatibility;
                for (int index = 0; index < 6; index++)
                {
                    var cam = GraphCamera.Default;
                    cam.renderer = index;
                    cam.depth = 0;
                    var check = new GraphResources(new[] { pipeline }).Check(shader, new[] { GraphResources.Depth },
                        new[] { cam }, meshQueue: 3000).ToArray();
                    bool expected = index == 1 || index == 2 || index == 5 || index == 4 && !compatibility;
                    bool shouldBlock = index == 0 || index == 3;
                    if ((check.Length == 0) != expected || check.Any(c => c.blocking) != shouldBlock)
                        throw new Exception("Depth availability mismatch on renderer " + index + ": " + string.Join(" / ", check.Select(i => i.message)));
                    Debug.Log("DECAL_CASE transparent depth on renderer " + index + " compatibility=" + compatibility + " available=" + expected);
                }
            }
            finally { graph.enableRenderCompatibilityMode = previous; }
        }

        public static void QualityRepair()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Pipeline.asset");
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Forward.asset");
            var feature = renderer.rendererFeatures.OfType<DecalRendererFeature>().Single();
            using var data = new SerializedObject(feature);
            var technique = data.FindProperty("m_Settings.technique");
            technique.intValue = 1;
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            byte[] before = File.ReadAllBytes(AssetDatabase.GetAssetPath(renderer));
            byte[] asset = File.ReadAllBytes(AssetDatabase.GetAssetPath(pipeline));
            var desktop = QualitySettings.GetActiveQualityLevelsForPlatform("Standalone").Select(i =>
                (i, QualitySettings.GetRenderPipelineAssetAt(i))).ToArray();
            int level = UrpSettings.Levels(pipeline).First();
            var finding = UrpSettings.Review(pipeline).Single(f => f.webIncompatible && f.field == "m_Settings.technique");
            UrpSettings.Apply(finding, level);
            if (!Inventory.WebPipelines().Any(p => p != pipeline && UrpSettings.DecalBlend(p, -1) == "_DECAL_NORMAL_BLEND_LOW"))
                throw new Exception("The Web quality did not receive Screen Space decals.");
            var after = QualitySettings.GetActiveQualityLevelsForPlatform("Standalone").Select(i => (i, QualitySettings.GetRenderPipelineAssetAt(i)));
            if (!desktop.SequenceEqual(after) || !before.SequenceEqual(File.ReadAllBytes(AssetDatabase.GetAssetPath(renderer))) ||
                !asset.SequenceEqual(File.ReadAllBytes(AssetDatabase.GetAssetPath(pipeline))) || GraphicsSettings.defaultRenderPipeline != pipeline)
                throw new Exception("The Web fix changed desktop settings or source assets.");
            Debug.Log("DECAL_CASE Screen Space quality repair preserves the desktop renderer and DBuffer feature");
        }

        public static void Cases()
        {
            var scene = EditorSceneManager.OpenScene(DecalScene.ScenePath);
            var root = scene.GetRootGameObjects();
            var projector = root.SelectMany(o => o.GetComponentsInChildren<DecalProjector>()).Single();
            var camera = root.SelectMany(o => o.GetComponentsInChildren<Camera>()).Single();
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Forward.asset");
            var feature = renderer.rendererFeatures.OfType<DecalRendererFeature>().Single();
            var original = projector.material;
            var forward = AssetDatabase.LoadAssetAtPath<Material>("Assets/Receiver.mat");
            int mask = camera.cullingMask;
            Audit Scan() => Audit.Run(new[] { DecalScene.ScenePath }, true, false);
            void Check(bool ok, string name)
            {
                if (!ok) throw new Exception("Failed decal case: " + name);
                Debug.Log("DECAL_CASE " + name);
            }
            try
            {
                var asset = Audit.PreviewAsset(original, projector: true);
                Debug.Log("DECAL_PREVIEW stock=" + WebCompiler.PrefersProjector(original.shader) + " lit=" + WebCompiler.PrefersProjector(forward.shader) +
                    " result=" + asset.selectedResult + " " + asset.Text);
                Check(WebCompiler.PrefersProjector(original.shader) && !WebCompiler.PrefersProjector(forward.shader) &&
                    asset.errors.Count == 0 && asset.selectedResult.Contains("projector pass"), "single asset previews the stock projector");
                projector.material = forward;
                var wrong = Scan();
                Check(wrong.problems.TryGetValue(forward, out var error) && error.Contains("DecalScreenSpaceProjector"), "forward material on projector");
                camera.cullingMask &= ~(1 << projector.gameObject.layer);
                var hidden = Scan();
                Check(!hidden.unresolved.Contains(forward), "masked projector keeps valid mesh");
                camera.cullingMask = mask;
                feature.SetActive(false);
                var inactive = Scan();
                Check(!inactive.unresolved.Contains(forward) && inactive.notes.Any(s => s.Contains("Enable Screen Space decals")), "disabled feature");
                feature.SetActive(true);
                projector.material = original;
                var mesh = root.SelectMany(o => o.GetComponentsInChildren<MeshRenderer>()).First(m => m.sharedMaterial == forward);
                mesh.sharedMaterial = original;
                try
                {
                    var mixed = Scan();
                    Check(mixed.problems.TryGetValue(original, out error) && error.Contains("no color pass"), "shared decal and ordinary mesh");
                }
                finally { mesh.sharedMaterial = forward; }
                using (var data = new SerializedObject(feature))
                {
                    var technique = data.FindProperty("m_Settings.technique");
                    var blend = data.FindProperty("m_Settings.screenSpaceSettings.normalBlend");
                    int originalTechnique = technique.intValue, originalBlend = blend.intValue;
                    try
                    {
                        foreach (int value in new[] { 0, 1, 2 })
                        {
                            technique.intValue = 2;
                            blend.intValue = value;
                            data.ApplyModifiedPropertiesWithoutUndo();
                            var audited = Scan();
                            Check(!audited.unresolved.Contains(original) && UrpSettings.DecalBlend(GraphicsSettings.defaultRenderPipeline, -1) ==
                                "_DECAL_NORMAL_BLEND_" + new[] { "LOW", "MEDIUM", "HIGH" }[value], "screen space blend " + value);
                        }
                        technique.intValue = 0;
                        data.ApplyModifiedPropertiesWithoutUndo();
                        Check(UrpSettings.DecalBlend(GraphicsSettings.defaultRenderPipeline, -1) == "_DECAL_NORMAL_BLEND_LOW", "automatic chooses low on GLES3");
                        technique.intValue = 1;
                        data.ApplyModifiedPropertiesWithoutUndo();
                        var dBuffer = Scan();
                        Check(dBuffer.qualityFindings.Any(f => f.webIncompatible && f.value == 2 && f.feature == 0) &&
                            !dBuffer.unresolved.Contains(original), "DBuffer has a Web setting repair");
                    }
                    finally
                    {
                        technique.intValue = originalTechnique;
                        blend.intValue = originalBlend;
                        data.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
                const string testPath = "Assets/ProjectorPassProbe.shader";
                string Program(string name, string mode) => "Shader \"FieldworkTests/ProjectorPass\" { SubShader { Tags { \"RenderPipeline\"=\"UniversalPipeline\" } " +
                    "Pass { Name \"" + name + "\" Tags { \"LightMode\"=\"" + mode + "\" } HLSLPROGRAM\n" +
                    "#pragma vertex v\n#pragma fragment f\n#pragma multi_compile _ _DECAL_NORMAL_BLEND_LOW _DECAL_NORMAL_BLEND_HIGH\n" +
                    "#pragma require compute : _DECAL_NORMAL_BLEND_HIGH\nfloat4 v(float4 p:POSITION):SV_POSITION{return p;} " +
                    "float4 f():SV_Target{return 1;}\nENDHLSL\n} } }";
                const string passName = "DecalScreenSpaceProjector";
                try
                {
                    foreach (var pair in new[] { ("ArbitraryPass", passName), (passName, "UniversalForward"), (passName, passName) })
                    {
                        File.WriteAllText(testPath, Program(pair.Item1, pair.Item2));
                        AssetDatabase.ImportAsset(testPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                        using var compiler = new WebCompiler(true, new[] { GraphicsSettings.defaultRenderPipeline });
                        var shader = AssetDatabase.LoadAssetAtPath<Shader>(testPath);
                        string low = compiler.Check(shader, new[] { "_DECAL_NORMAL_BLEND_LOW" }, projector: true);
                        bool valid = pair.Item1 == passName && pair.Item2 == passName;
                        Check(valid ? low == null : low != null && low.Contains(passName), "projector pass " + pair.Item1 + " / " + pair.Item2);
                        if (valid) Check(compiler.Check(shader, new[] { "_DECAL_NORMAL_BLEND_HIGH" }, projector: true) != null,
                            "normal blend selects the actual conditional hardware requirement");
                    }
                }
                finally { AssetDatabase.DeleteAsset(testPath); }
                var prefab = PrefabUtility.SaveAsPrefabAsset(projector.gameObject, "Assets/DynamicMark.prefab");
                BridgeSettings.instance.dynamicRoots.Add(prefab);
                try
                {
                    var inventory = Inventory.Collect(Array.Empty<string>(), false, false);
                    Check(inventory.projectors.TryGetValue(original, out var cameras) && cameras.Contains(GraphCamera.Default) &&
                        !inventory.normalDraws.Contains(original), "runtime prefab keeps projector context");
                }
                finally { BridgeSettings.instance.dynamicRoots.Remove(prefab); AssetDatabase.DeleteAsset("Assets/DynamicMark.prefab"); }
            }
            finally { camera.cullingMask = mask; projector.material = original; feature.SetActive(true); }
            Debug.Log("DECAL_CASES PASS");
        }

#endif

        public static void AuditProjector()
        {
            var mark = AssetDatabase.LoadAssetAtPath<Material>(DecalScene.MaterialPath);
            var audit = Audit.Run(new[] { DecalScene.ScenePath }, true, false);
            Debug.Log("DECAL_AUDIT " + string.Join("\n", audit.errors));
            if (!audit.buildMaterials.Contains(mark)) throw new Exception("The scene's projector material was missed.");
            if (audit.errors.Count != 0) throw new Exception("Projector audit failed: " + string.Join("\n", audit.errors));
            if (!audit.rows.Any(r => r.StartsWith("Original: ") && r.Contains(DecalScene.MaterialPath)))
                throw new Exception("The stock decal should use its original shader.");
            Debug.Log("DECAL_AUDIT PASS");
        }
    }
}
