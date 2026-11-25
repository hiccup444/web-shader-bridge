using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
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
        const string Folder = "Assets/ShaderGallery";
        const string Scene = Folder + "/Gallery.unity";
        static Texture2D albedo, normal, mask;
        static readonly List<Material> originals = new List<Material>(), subjects = new List<Material>();
        static readonly List<string> cases = new List<string>(), names = new List<string>();
        static Shader At(string path) => AssetDatabase.LoadAssetAtPath<Shader>(path) ?? throw new Exception(path);
        static Shader Derived(string path, string name, Func<string, string> transform)
        {
            var original = At(path);
            string source = File.ReadAllText(ShaderSource.Physical(path));
            string code = transform(source).Replace("Shader \"" + original.name + "\"", "Shader \"Fixture/" + name + "\"");
            if (code == source) throw new Exception("Fixture source did not change.");
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            code = Regex.Replace(code, @"(#include(?:_with_pragmas)?\s+"")([^""]+)("")", m =>
            {
                var rel = m.Groups[2].Value;
                return File.Exists(Path.Combine(Path.GetDirectoryName(ShaderSource.Physical(path)), rel)) ?
                    m.Groups[1].Value + parent + "/" + rel + m.Groups[3].Value : m.Value;
            });
            string file = Folder + "/" + name + ".shader";
            File.WriteAllText(file, code);
            AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceSynchronousImport);
            return At(file);
        }

        static Texture2D Texture(string name, bool normalMap = false)
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool stripe = ((x + y / 2) / 9) % 2 == 0;
                    bool hole = (x % 22 - 11) * (x % 22 - 11) + (y % 22 - 11) * (y % 22 - 11) < 37;
                    Color c = stripe ? new Color(.15f, .78f, .68f) : new Color(.96f, .52f, .14f);
                    c.a = hole ? 0 : 1;
                    if (name == "Mask") c = hole ? Color.black : Color.white;
                    if (normalMap)
                    {
                        var n = new Vector3(Mathf.Sin(x * Mathf.PI / 8) * .85f, Mathf.Cos(y * Mathf.PI / 9) * .6f, 1).normalized;
                        c = new Color(.5f + n.x * .5f, .5f + n.y * .5f, .5f + n.z * .5f, 1);
                    }
                    texture.SetPixel(x, y, c);
                }
            texture.Apply();
            string path = Folder + "/" + name + ".png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            if (normalMap) importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material Make(string label, Shader shader, params string[] keywords)
        {
            var material = new Material(shader) { name = label };
            foreach (string prop in new[] { "_MainTex", "_BaseMap", "_1st_ShadeMap", "_2nd_ShadeMap" })
                if (material.HasProperty(prop)) { material.SetTexture(prop, albedo); material.SetTextureScale(prop, new Vector2(2, 1)); material.SetTextureOffset(prop, new Vector2(.12f, .03f)); }
            foreach (string prop in new[] { "_BumpMap", "_NormalMap" })
                if (material.HasProperty(prop)) material.SetTexture(prop, normal);
            if (material.HasProperty("_ClippingMask")) material.SetTexture("_ClippingMask", mask);
            if (material.HasProperty("_Is_NormalMapToBase")) material.SetFloat("_Is_NormalMapToBase", 1);
            if (material.HasProperty("_Outline_Width")) material.SetFloat("_Outline_Width", .5f);
            if (keywords.Contains("_FRESNEL") && material.HasProperty("_Fresnel")) material.SetFloat("_Fresnel", 1);
            if (keywords.Contains("_SPECULAR") && material.HasProperty("_Specular")) material.SetFloat("_Specular", 1);
            if (keywords.Contains("_ALPHATEST_ON") && material.HasProperty("_AlphaClip")) material.SetFloat("_AlphaClip", 1);
            foreach (string key in keywords)
                if (shader.keywordSpace.FindKeyword(key).isValid) material.EnableKeyword(key);
            AssetDatabase.CreateAsset(material, Folder + "/" + label + ".mat");
            return material;
        }
        static void Pair(string label, Material reference, Material test, string expected)
        {
            cases.Add(label); originals.Add(reference); subjects.Add(test); names.Add(expected);
        }

        static Audit ReviewPrimaryPasses(string scene, bool loose)
        {
            var audit = Audit.Run(new[] { scene }, true, loose);
            var settings = BridgeSettings.instance;
            var requested = audit.primaryOptions.Where(s => s.name.StartsWith("Fixture/", StringComparison.Ordinal) &&
                !settings.primaryShaders.Contains(s)).ToList();
            if (requested.Count == 0) return audit;
            settings.primaryShaders.AddRange(requested);
            settings.SaveRules();
            return Audit.Run(new[] { scene }, true, loose);
        }

        public static void Prepare()
        {
            PrepareGallery(gallery => { if (Urp) PrepareUrp(gallery); else PrepareBuiltin(); });
        }

        static void PrepareGallery(Action<ComplexGallery> setup)
        {
            ConfigurePipeline();
            if (Directory.Exists(Folder)) throw new Exception("Prepare requires a fresh ShaderGallery folder.");
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            albedo = Texture("Weave"); normal = Texture("Normals", true); mask = Texture("Mask");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.tag = "MainCamera"; camera.transform.position = new Vector3(0, 0, -4);
            camera.orthographic = true; camera.orthographicSize = 1.4f;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.025f, .03f, .04f);
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.25f; light.transform.rotation = Quaternion.Euler(30, -28, 0);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.22f, .22f, .22f);
            var mesh = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            mesh.transform.localScale = Vector3.one * 2;
            var gallery = new GameObject("Gallery").AddComponent<ComplexGallery>();
            gallery.controls = Array.Empty<Material>();
            setup(gallery);
            gallery.reference = originals.ToArray(); gallery.test = subjects.ToArray(); gallery.shaderNames = names.ToArray();
            gallery.desktopShaders = subjects.Select(m => m.shader.name).ToArray();
            gallery.cases = cases.ToArray(); gallery.subject = mesh.GetComponent<Renderer>(); gallery.subject.sharedMaterial = subjects[0];
            if (!EditorSceneManager.SaveScene(scene, Scene)) throw new IOException(Scene);
            SetWebScene(Scene);
            BridgeSettings.instance.SaveRules(); AssetDatabase.SaveAssets();
        }

        static void PrepareBuiltin()
        {
            var shader = At(Uts + "Toon_DoubleShadeWithFeather.shader");
            var opaque = Make("UTS-opaque", shader, "_EMISSIVE_SIMPLE", "_OUTLINE_NML");
            var clip = Make("UTS-clipping", At(Uts + "Toon_DoubleShadeWithFeather_Clipping.shader"), "_EMISSIVE_SIMPLE", "_OUTLINE_NML");
            var tess = Make("UTS-tessellation", At(Uts + "Tess/Toon_DoubleShadeWithFeather_Tess.shader"), "_EMISSIVE_SIMPLE", "_OUTLINE_NML");
            BridgeSettings.instance.fallbacks.Add(new FallbackRule { material = tess, fallback = shader });
            Pair("UTS2 tessellation fallback", opaque, tess, shader.name);
            Pair("UTS2 clipping original", clip, clip, clip.shader.name);
            var restricted = Derived(Uts + "Toon_DoubleShadeWithFeather.shader", "RestrictedUTS", code =>
                Regex.Replace(code, @"(?m)^([ \t]*#pragma only_renderers[^\r\n]*?)\bgles3\b", "$1"));
            Pair("UTS2 restricted fixture", opaque, Make("UTS-convert", restricted, "_EMISSIVE_SIMPLE", "_OUTLINE_NML"), "@generated");
            var standard = Make("Standard", Shader.Find("Standard"), "_NORMALMAP", "_EMISSION");
            Pair("Standard original", standard, standard, standard.shader.name);
            const string toon = "Assets/Upstream/Roystan/Toon.shader";
            var linked = Make("Linked shadows",At(toon));
            var gated = Derived(toon,"DesktopLinked",s=>s.Replace("#pragma vertex vert","#pragma only_renderers d3d11 metal\n            #pragma vertex vert"));
            Pair("Roystan linked shadow pass",linked,Make("Linked-convert",gated),"@generated");
        }

        static void PrepareUrp(ComplexGallery gallery)
        {
            foreach (var file in new[] { "ToonShader", "ToonShaderLite", "Fur/ToonShaderFur" })
            {
                var path = Delt + file + ".shader";
                string name = Path.GetFileName(file);
                var canonical = Derived(path, "Reference" + name, s => s.Replace("\"UniversalRenderPipeline\"", "\"UniversalPipeline\""));
                var keys = new[] { "_NORMALMAP", "_FRESNEL", "_SPECULAR", "_ALPHATEST_ON", "_TOON_RECEIVE_SHADOWS" };
                var reference = Make("Reference-" + name, canonical, keys);
                var test = Make("Upstream-" + name, At(path), keys);
                Pair("DELTation " + name, reference, test, "@generated");
            }
            var graph = Make("Cyanilux", At(Cyan + "Toon.shadergraph"));
            Pair("Cyanilux Toon original", graph, graph, graph.shader.name);
            var simple = Make("SimpleLit", At(Simple), "_NORMALMAP", "_ALPHATEST_ON");
            var gated = Derived(Simple, "RestrictedSimpleLit", s => new Regex("#pragma target 2\\.0").Replace(s, "#pragma target 2.0\n            #pragma only_renderers d3d11 metal", 1));
            Pair("URP restricted forward pass", simple, Make("SimpleLit-convert", gated, "_NORMALMAP", "_ALPHATEST_ON"), "@generated");
            var native = Shader.Find("Universal Render Pipeline/Lit");
            var lit = Make("Lit-reference", native, "_NORMALMAP", "_ALPHATEST_ON");
            var migrated = Make("UTS-to-Lit", At(Uts + "Toon_DoubleShadeWithFeather_Clipping.shader"), "_OUTLINE_NML");
            foreach (var mat in new[] { lit, migrated }) { mat.renderQueue = 2450; mat.SetOverrideTag("RenderType", "TransparentCutout"); }
            lit.SetFloat("_Cutoff", .5f);
            lit.SetFloat("_AlphaClip", 1);
            migrated.SetFloat("_Clipping_Level", .5f);
            var rule = JsonUtility.FromJson<FallbackRule>("{\"keywords\":[{\"operation\":1,\"to\":\"_NORMALMAP\"},{\"operation\":1,\"to\":\"_ALPHATEST_ON\"}]}");
            rule.material = migrated; rule.fallback = native;
            rule.properties = new List<PropertyMap>{ new PropertyMap{from="_MainTex",to="_BaseMap"}, new PropertyMap{from="_NormalMap",to="_BumpMap"},
                new PropertyMap{from="_Clipping_Level",to="_Cutoff"} };
            BridgeSettings.instance.fallbacks.Add(rule);
            var noNormal = new Material(lit); noNormal.DisableKeyword("_NORMALMAP");
            noNormal.SetTexture("_BumpMap", null);
            var noClip = new Material(lit); noClip.DisableKeyword("_ALPHATEST_ON");
            noClip.SetFloat("_AlphaClip", 0);
            EditorUtility.SetDirty(lit);
            EditorUtility.SetDirty(migrated);
            AssetDatabase.CreateAsset(noNormal, Folder + "/NoNormal.mat"); AssetDatabase.CreateAsset(noClip, Folder + "/NoClip.mat");
            gallery.featureReference = lit; gallery.controls = new[] { noNormal, noClip };
            Pair("UTS2 to URP Lit cutout", lit, migrated, native.name);
        }

        public static void Verify()
        {
            var audit = ReviewPrimaryPasses(Scene, true);
            File.WriteAllText("gallery-audit.txt", audit.Text);
            WebBuild.Check(audit);
            if (audit.recipe.entries.Count != (Urp ? 5 : 3)) throw new Exception("Unexpected plan:\n" + audit.Text);
            WebBuild.Apply(audit); WebBuild.Verify();
        }

        public static void Build()
        {
            var report = BuildPipeline.BuildPlayer(new[] { Scene }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
            Debug.Log("GALLERY BUILD " + report.summary.result + " errors=" + report.summary.totalErrors);
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0) throw new Exception("Gallery build failed.");
        }

        public static void Windows()
        {
            var report = BuildPipeline.BuildPlayer(EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                "Players/Windows/Gallery.exe", BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0) throw new Exception("Windows gallery build failed.");
        }
    }
}
