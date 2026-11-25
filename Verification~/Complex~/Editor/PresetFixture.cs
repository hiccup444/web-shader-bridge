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

namespace Fieldwork.WebShaderBridge.Verification
{
    public static partial class ComplexFixture
    {
        const string Presets = "Assets/UpstreamPresets";
        static Material SaveAs(Material material, string label)
        {
            material.name = label;
            AssetDatabase.CreateAsset(material, Folder + "/" + label + ".mat");
            return material;
        }

        public static void PreparePresets()
        {
            ConfigurePipeline();
            if (Directory.Exists(Folder)) throw new InvalidOperationException("Use a fresh project for PreparePresets.");
            Directory.CreateDirectory(Folder + "/Resources");
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.tag = "MainCamera"; camera.transform.position = Vector3.back * 4;
            camera.orthographic = true; camera.orthographicSize = 1.4f; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.025f, .03f, .04f);
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.2f; light.transform.rotation = Quaternion.Euler(32, -25, 0);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.gray;
            var gallery = new GameObject("Preset gallery").AddComponent<ComplexGallery>();
            var mesh = GameObject.CreatePrimitive(PrimitiveType.Sphere); mesh.transform.localScale = Vector3.one * 2;
            gallery.subject = mesh.GetComponent<Renderer>();
            string folder = Presets + "/" + (Urp ? "delt/Assets/Graphics/Materials" : "tri/Assets/Materials");
            var imported = AssetDatabase.FindAssets("t:Material", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(p => p, StringComparer.Ordinal).Select(AssetDatabase.LoadAssetAtPath<Material>).ToArray();
            if (imported.Length != (Urp ? 10 : 2)) throw new Exception("Missing published presets.");
            var originalFiles = new List<string>();
            var canon = new Dictionary<Shader, Shader>();
            var resources = new List<string>();
            Material variantParent = null, variantReference = null;
            foreach (var author in imported)
            {
                string label = author.name;
                if (!author.shader || author.shader.name == "Hidden/InternalErrorShader") throw new Exception(label + " has no shader.");
                string shaderPath = AssetDatabase.GetAssetPath(author.shader);
                originalFiles.Add(label + " | " + author.shader.name + " | " + string.Join(" ", author.shaderKeywords));
                if (Urp)
                {
                    if (!canon.TryGetValue(author.shader, out var target))
                    {
                        target = Derived(shaderPath, "Canonical" + canon.Count, s => s.Replace("\"UniversalRenderPipeline\"", "\"UniversalPipeline\""));
                        canon.Add(author.shader, target);
                    }
                    var expected = new Material(target);
                    expected.CopyPropertiesFromMaterial(author);
                    expected.shaderKeywords = author.shaderKeywords.Where(k => target.keywordSpace.FindKeyword(k).isValid).ToArray();
                    SaveAs(expected, "Reference-" + label);
                    Pair("DELTation " + label, expected, author, "@generated");
                    if (label == "Mike") { variantParent = author; variantReference = expected; }
                }
                else
                {
                    if (!canon.TryGetValue(author.shader, out var gated))
                    {
                        gated = Derived(shaderPath, "TriplanarDesktop", s => s.Replace("#pragma target 3.0", "#pragma target 4.5\n        #pragma only_renderers d3d11 metal"));
                        canon.Add(author.shader, gated);
                    }
                    var subject = new Material(author) { shader = gated };
                    SaveAs(subject, "Desktop-" + label);
                    Pair("Keijiro " + label, author, subject, "@generated");
                    if (variantParent == null) { variantParent = subject; variantReference = author; }
                }
                resources.Add("");
            }
            if (!variantParent) throw new Exception("Variant parent missing.");
            var state = new Material(variantParent);
            var stateReference = new Material(variantReference);
            foreach (var m in new[] { state, stateReference })
            {
                m.SetOverrideTag("FixtureGroup", "Leaves");
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.SetShaderPassEnabled("ShadowCaster", false);
                m.renderQueue = 2475;
            }
            SaveAs(state, "Render state"); SaveAs(stateReference, "Render state reference");
            Pair("Authored render state", stateReference, state, "@generated");
            resources.Add("");
            gallery.stateMaterial = state;
            string color = Urp ? "_BaseColor" : "_Color";
            var tint = new Color(.62f, .92f, .52f, 1);
            var child = new Material(variantParent) { parent = variantParent, name = "Runtime Variant" };
            child.SetColor(color, tint);
            AssetDatabase.CreateAsset(child, Folder + "/Resources/RuntimeVariant.mat");
            EditorUtility.SetDirty(child);
            var reference = new Material(variantReference);
            reference.SetColor(color, tint);
            SaveAs(reference, "Variant-ref");
            Pair("Resources material variant", reference, child, "@generated");
            resources.Add("RuntimeVariant");
            gallery.desktopShaders = subjects.Select(m => m.shader.name).ToArray();
            gallery.reference = originals.ToArray(); gallery.test = subjects.ToArray();
            gallery.test[gallery.test.Length - 1] = null;
            gallery.shaderNames = names.ToArray(); gallery.cases = cases.ToArray(); gallery.resourceNames = resources.ToArray();
            gallery.controls = Array.Empty<Material>();
            gallery.subject.sharedMaterial = subjects[0];
            if (!EditorSceneManager.SaveScene(scene, Scene)) throw new IOException(Scene);
            SetWebScene(Scene);
            AssetDatabase.SaveAssets();
            File.WriteAllLines("presets.txt", originalFiles);
        }

        public static void VerifyPresets()
        {
            var audit = Audit.Run(new[] { Scene }, true, false);
            File.WriteAllText("presets-audit.txt", audit.Text);
            WebBuild.Check(audit);
            if (audit.recipe.entries.Count != (Urp ? 12 : 4)) throw new Exception("Unexpected preset plan.\n" + audit.Text);
            WebBuild.Apply(audit);
            WebBuild.Verify();
        }
    }
}
