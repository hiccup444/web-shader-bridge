using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class DrawContextChecks
    {
        public static void Run()
        {
            const string samples = "Assets/Samples/Shader Graph/17.0.4";
            var sample = Directory.GetFiles(samples, "WaterSimple_FoamMask.shadergraph", SearchOption.AllDirectories).Single();
            var root = AssetDatabase.GenerateUniqueAssetPath("Assets/DrawContextChecks");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(root));
            string previous = AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline);
            using var quality = new SerializedObject(QualitySettings.GetQualitySettings());
            var rows = quality.FindProperty("m_QualitySettings");
            SerializedProperty Tier(int i) => rows.GetArrayElementAtIndex(i).FindPropertyRelative("customRenderPipeline");
            var original = Enumerable.Range(0, rows.arraySize).Select(i => AssetDatabase.GetAssetPath(Tier(i).objectReferenceValue)).ToArray();
            var results = new List<string>();
            void Case(string label, bool ok, string detail)
            {
                results.Add(label + "\t" + (ok ? "pass" : "regression") + "\t" + detail.Replace("\t", " ").Replace("\r", " ").Replace("\n", " "));
                Debug.Log("GRAPH_DRAW " + label + " " + (ok ? "PASS" : "FAIL"));
            }
            try
            {
                var reader = ScriptableObject.CreateInstance<UniversalRendererData>();
                var other = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(reader, root + "/Reader.asset");
                AssetDatabase.CreateAsset(other, root + "/Other.asset");
                var pipeline = UniversalRenderPipelineAsset.Create(reader);
                pipeline.supportsCameraOpaqueTexture = false;
                pipeline.supportsCameraDepthTexture = true;
                using (var settings = new SerializedObject(pipeline))
                {
                    var slots = settings.FindProperty("m_RendererDataList");
                    slots.arraySize = 2;
                    slots.GetArrayElementAtIndex(1).objectReferenceValue = other;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                }
                AssetDatabase.CreateAsset(pipeline, root + "/Web.asset");
                GraphicsSettings.defaultRenderPipeline = pipeline;
                for (int i = 0; i < original.Length; i++) Tier(i).objectReferenceValue = pipeline;
                quality.ApplyModifiedPropertiesWithoutUndo();
                string graphPath = root + "/ShadowCastingWater.shadergraph";
                File.WriteAllText(graphPath, File.ReadAllText(sample).Replace("\"m_CastShadows\": false", "\"m_CastShadows\": true"));
                AssetDatabase.ImportAsset(graphPath, ImportAssetOptions.ForceSynchronousImport);
                var water = AssetDatabase.LoadAssetAtPath<Shader>(graphPath);
                var material = new Material(water) { name = "Water" };
                AssetDatabase.CreateAsset(material, root + "/Water.mat");
                using var compiler = new WebCompiler(true, new[] { pipeline });
                int reads = -1, quiet = -1;
                var layout = ShaderUtil.GetShaderData(water);
                int count = Enumerable.Range(0, layout.SerializedSubshaderCount).Select(s => layout.GetSerializedSubshader(s))
                    .Where(s => s.FindTagValue(new ShaderTagId("RenderPipeline")).name == "UniversalPipeline").Max(s => s.PassCount);
                for (int pass = 0; pass < count && (reads < 0 || quiet < 0); pass++)
                {
                    var samplers = new HashSet<(string, string)>();
                    string issue = compiler.Check(water, Audit.DeclaredKeywords(material), pass, observed: samplers);
                    Debug.Log("WATER_PASS " + pass + " " + issue + " " + string.Join(", ", samplers));
                    if (issue != null) continue;
                    if (samplers.Contains((GraphResources.Color, "camera"))) reads = pass;
                    else quiet = pass;
                }
                if (reads < 0 || quiet < 0) throw new Exception("Expected a water pass sampling Scene Color and a pass without it.");
                void AddFeature(UniversalRendererData data, int pass)
                {
                    var feature = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
                    feature.name = "Water pass " + pass;
                    feature.passMaterial = material;
                    feature.passIndex = pass;
                    feature.fetchColorBuffer = false;
                    feature.requirements = ScriptableRenderPassInput.None;
                    AssetDatabase.AddObjectToAsset(feature, data);
                    data.rendererFeatures.Add(feature);
                    EditorUtility.SetDirty(data);
                }
                AddFeature(reader, reads);
                AddFeature(other, quiet);
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Camera CameraFor(string name, int index, CameraOverrideOption color)
                {
                    var camera = new GameObject(name).AddComponent<Camera>();
                    camera.cullingMask = 0;
                    var data = camera.GetUniversalAdditionalCameraData();
                    data.SetRenderer(index);
                    data.requiresColorOption = color;
                    data.requiresDepthOption = CameraOverrideOption.On;
                    return camera;
                }
                var a = CameraFor("Reads color", 0, CameraOverrideOption.On);
                CameraFor("Does not read color", 1, CameraOverrideOption.Off);
                string scenePath = root + "/Cameras.unity";
                EditorSceneManager.SaveScene(scene, scenePath);
                AssetDatabase.SaveAssets();
                Audit Scan() => Audit.Run(new[] { scenePath }, true, false);
                var scoped = Scan();
                Case("shared feature passes on two cameras", !scoped.graphIssues.Any(i => i.material == material && i.texture == GraphResources.Color), scoped.Text);
                a.GetUniversalAdditionalCameraData().requiresColorOption = CameraOverrideOption.Off;
                var missing = Scan();
                var blocked = missing.graphIssues.Where(i => i.material == material && i.blocking && i.texture == GraphResources.Color).ToArray();
                Case("only the reading camera blocks", blocked.Length == 1 && blocked[0].renderer == 0 &&
                    blocked[0].message.Contains("Reads color"), string.Join(" / ", blocked.Select(i => i.message)));
                var peer = CameraFor("Reads color", 0, CameraOverrideOption.Off);
                var twins = Scan().graphIssues.Where(i => i.material == material && i.blocking && i.texture == GraphResources.Color).ToArray();
                Case("same-name cameras retain separate provider decisions", twins.Select(i => i.camera).Distinct().Count() == 2, string.Join(", ", twins.Select(i => i.camera)));
                Object.DestroyImmediate(peer.gameObject);
                a.GetUniversalAdditionalCameraData().requiresColorOption = CameraOverrideOption.On;
                var mesh = GameObject.CreatePrimitive(PrimitiveType.Quad);
                mesh.GetComponent<MeshRenderer>().sharedMaterial = material;
                a.cullingMask = ~0;
                var early = ScriptableObject.CreateInstance<RenderObjects>();
                early.settings.Event = RenderPassEvent.BeforeRenderingOpaques;
                early.settings.overrideMaterial = material;
                early.settings.overrideMaterialPassIndex = reads;
                early.settings.filterSettings.LayerMask = ~0;
                AssetDatabase.AddObjectToAsset(early, reader);
                reader.rendererFeatures.Add(early);
                var earlyDraw = Scan();
                Case("an early Render Objects draw still blocks alongside a transparent mesh",
                    earlyDraw.graphIssues.Any(i => i.material == material && i.texture == GraphResources.Color && i.blocking &&
                        i.message.Contains("renderer feature draws before")), earlyDraw.Text);
                early.settings.Event = RenderPassEvent.BeforeRenderingTransparents;
                var lateDraw = Scan();
                Case("moving the feature past the color copy clears the timing error",
                    !lateDraw.graphIssues.Any(i => i.material == material && i.texture == GraphResources.Color && i.blocking), lateDraw.Text);
                using (var rendererSettings = new SerializedObject(reader))
                {
                    rendererSettings.FindProperty("m_CopyDepthMode").intValue = 0;
                    rendererSettings.ApplyModifiedPropertiesWithoutUndo();
                }
                early.settings.Event = RenderPassEvent.BeforeRenderingSkybox;
                var beforeSky = Scan();
                Case("Render Graph depth is late before skybox", beforeSky.graphIssues.Any(i => i.material == material &&
                    i.texture == GraphResources.Depth && !i.blocking && i.message.Contains("depth copy")), beforeSky.Text);
                early.settings.Event = RenderPassEvent.AfterRenderingSkybox;
                var afterSky = Scan();
                Case("After Skybox reads depth before the color copy", !afterSky.graphIssues.Any(i => i.material == material && i.texture == GraphResources.Depth) &&
                    afterSky.graphIssues.Any(i => i.material == material && i.texture == GraphResources.Color && i.blocking), afterSky.Text);
                Object.DestroyImmediate(mesh);
                var wrapperPath = root + "/WaterWrapper.shader";
                File.WriteAllText(wrapperPath, "Shader \"FieldworkTests/WaterWrapper\" { SubShader { Pass { HLSLPROGRAM\n" +
                    "#pragma only_renderers d3d11\n#pragma vertex vert\n#pragma fragment frag\n" +
                    "float4 vert(float4 p:POSITION):SV_POSITION{return p;} float4 frag():SV_Target{return 1;}\nENDHLSL\n} } Fallback \"" + water.name + "\" }");
                AssetDatabase.ImportAsset(wrapperPath, ImportAssetOptions.ForceSynchronousImport);
                var wrapped = AssetDatabase.LoadAssetAtPath<Shader>(wrapperPath);
                var wrappedMaterial = new Material(wrapped) { renderQueue = 3000 };
                AssetDatabase.CreateAsset(wrappedMaterial, root + "/Wrapped.mat");
                var wrapper = Audit.PreviewAsset(wrappedMaterial);
                Case("authored fallback exposes graph color input", wrapper.graphIssues.Any(i => i.blocking && i.texture == GraphResources.Color && i.material == wrappedMaterial &&
                    i.message.Contains(water.name) && i.message.Contains("Scene Color")), wrapper.Text);
                pipeline.supportsCameraOpaqueTexture = true;
                wrapper = Audit.PreviewAsset(wrappedMaterial);
                Case("enabling the texture clears the wrapper diagnostic", !wrapper.graphIssues.Any(i => i.blocking && i.texture == GraphResources.Color), wrapper.Text);
                foreach (var slot in new[] { reader, other }) foreach (var item in slot.rendererFeatures) item.SetActive(false);
                var mapping = new FallbackRule { material = material, fallback = Shader.Find("Universal Render Pipeline/Unlit"), alwaysUseOnWeb = true };
                var rules = BridgeSettings.instance;
                rules.fallbacks.Add(mapping);
                rules.dynamicRoots.Add(wrappedMaterial);
                rules.dynamicRoots.Add(material);
                try
                {
                    var keep = Scan();
                    Case("a retained ShaderLab fallback protects the original graph when its direct material is replaced",
                        keep.programs.TryGetValue(water, out var use) && use.replaced.Count > 0 && use.preserveOriginals, keep.Text);
                }
                finally
                {
                    rules.dynamicRoots.Remove(wrappedMaterial);
                    rules.dynamicRoots.Remove(material);
                    rules.fallbacks.Remove(mapping);
                }
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GraphicsSettings.defaultRenderPipeline = string.IsNullOrEmpty(previous) ? null : AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(previous);
                quality.Update();
                for (int i = 0; i < original.Length; i++)
                    Tier(i).objectReferenceValue = string.IsNullOrEmpty(original[i]) ? null : AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(original[i]);
                quality.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.DeleteAsset(root);
                AssetDatabase.SaveAssets();
                if (AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline) != previous)
                    throw new Exception("The draw test could not restore the original pipeline.");
                File.WriteAllLines("graph-draws.tsv", new[] { "case\tresult\tdetail" }.Concat(results));
            }
            if (results.Any(r => r.Contains("\tregression\t"))) throw new Exception("Unexpected graph draw results. See graph-draws.tsv.");
        }
    }
}
