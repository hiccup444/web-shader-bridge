using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Fieldwork.WebShaderBridge.Editor;

namespace Fieldwork.WebShaderBridge.Tests
{
    public class BridgeTests
    {
        string dir;
        const string Source = @"Shader ""Hidden/BridgeTests/Fix"" {
Properties { _Tint (""Tint"", Color) = (1,1,1,1) _Ink (""Ink"", Color) = (1,1,1,1) _Amount (""Amount"", Float) = 0 }
SubShader { Pass { Name ""Color""
CGPROGRAM
#pragma vertex V
#pragma fragment F
#pragma target 4.5
#pragma only_renderers d3d11
#include ""Local.cginc""
float4 V(float4 p : POSITION) : SV_POSITION { return p; }
float4 F() : SV_Target { return Ink(); }
ENDCG
} }
}";

        [SetUp]
        public void SetUp()
        {
            dir = "Assets/BridgeTests-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(dir);
            File.WriteAllText(dir + "/Local.cginc", "float4 Ink() { return 1; }");
            File.WriteAllText(dir + "/Fix.shader", Source);
            AssetDatabase.Refresh();
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(dir);
        Shader Shader => AssetDatabase.LoadAssetAtPath<Shader>(dir + "/Fix.shader");

        void Import(string code)
        {
            File.WriteAllText(dir + "/Fix.shader", code);
            AssetDatabase.ImportAsset(dir + "/Fix.shader", ImportAssetOptions.ForceSynchronousImport);
        }

        [TestCase("Vertex", false)]
        [TestCase("Always", false)]
        [TestCase("DepthOnly", false)]
        [TestCase("ShadowCaster", false)]
        [TestCase("ProjectOutline", false)]
        [TestCase("Universal2D", false)]
        [TestCase("UniversalForward", true)]
        [TestCase("UniversalForwardOnly", true)]
        [TestCase("SRPDefaultUnlit", true)]
        [TestCase("", true)]
        public void UrpRequiresADrawableColorPass(string mode, bool draws)
        {
            string tag = mode.Length == 0 ? "" : "Tags { \"LightMode\"=\"" + mode + "\" }";
            Import(Source.Replace("Name \"Color\"", "Name \"Color\" " + tag)
                .Replace("#pragma target 4.5", "#pragma target 3.0").Replace("#pragma only_renderers d3d11", ""));
            string issue = new WebCompiler(true, Array.Empty<RenderPipelineAsset>()).Check(Shader, Array.Empty<string>());
            if (draws) Assert.IsNull(issue);
            else { StringAssert.Contains("no color pass", issue); StringAssert.Contains(mode.ToUpperInvariant(), issue.ToUpperInvariant()); }
        }

#if FIELDWORK_TEST_URP
        [Test]
        public void RegistryIncludesKeepTheirVirtualPackagePaths()
        {
            const string root = "Packages/com.unity.render-pipelines.universal/Shaders/Nature/";
            var tree = AssetDatabase.LoadAssetAtPath<Shader>(root + "SpeedTree8.shader");
            CollectionAssert.Contains(ShaderSource.Includes(root + "SpeedTree8.shader", ShaderSource.Read(tree)).ToArray(), root + "SpeedTree8Input.hlsl");
            CollectionAssert.Contains(ShaderSource.Includes(root + "SpeedTree8.shader", "#include \"../Nature/SpeedTree8Input.hlsl\"").ToArray(),
                root + "SpeedTree8Input.hlsl");
        }

        [Test]
        public void WebPipelineIncludesRendererFeatureMaterialsAndSelects2DPasses()
        {
            string path = dir + "/Feature.mat";
            var material = new Material(Shader);
            AssetDatabase.CreateAsset(material, path);
            var renderer = ScriptableObject.CreateInstance("Renderer2DData");
            var feature = ScriptableObject.CreateInstance("RenderObjects");
            AssetDatabase.CreateAsset(renderer, dir + "/Renderer.asset");
            AssetDatabase.AddObjectToAsset(feature, renderer);
            var featureData = new SerializedObject(feature);
            featureData.FindProperty("settings.overrideMode").intValue = 1;
            featureData.FindProperty("settings.overrideMaterialPassIndex").intValue = 0;
            featureData.FindProperty("settings.overrideMaterial").objectReferenceValue = material;
            featureData.ApplyModifiedPropertiesWithoutUndo();
            var rendererData = new SerializedObject(renderer);
            var features = rendererData.FindProperty("m_RendererFeatures");
            features.arraySize = 1;
            features.GetArrayElementAtIndex(0).objectReferenceValue = feature;
            rendererData.ApplyModifiedPropertiesWithoutUndo();
            var type = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime", true);
            var pipeline = (RenderPipelineAsset)type.GetMethod("Create", new[] { renderer.GetType().BaseType }).Invoke(null, new object[] { renderer });
            AssetDatabase.CreateAsset(pipeline, dir + "/WebPipeline.asset");
            AssetDatabase.SaveAssets();
            var inventory = new Inventory();
            inventory.CollectPipelineMaterials(pipeline);
            CollectionAssert.Contains(inventory.used, path);
            CollectionAssert.AreEquivalent(new[] { 0 }, inventory.featurePasses[material]);
            StringAssert.Contains("WebPipeline.asset", string.Join(" ", inventory.paths[path]));
            featureData.Update();
            featureData.FindProperty("m_Active").boolValue = false;
            featureData.ApplyModifiedPropertiesWithoutUndo();
            var disabled = new Inventory();
            disabled.CollectPipelineMaterials(pipeline);
            Assert.IsFalse(disabled.used.Contains(path));
            Assert.IsFalse(disabled.featurePasses.ContainsKey(material));
            featureData.FindProperty("m_Active").boolValue = true;
            featureData.FindProperty("settings.overrideMode").intValue = 2;
            featureData.FindProperty("settings.overrideShaderPassIndex").intValue = 1;
            featureData.FindProperty("settings.overrideShader").objectReferenceValue = Shader;
            featureData.ApplyModifiedPropertiesWithoutUndo();
            var indexed = new Inventory();
            indexed.CollectPipelineMaterials(pipeline);
            CollectionAssert.AreEquivalent(new[] { 1 }, indexed.shaderPasses[Shader]);
            Assert.IsFalse(indexed.used.Contains(path));
            StringAssert.Contains("shader override", string.Join(" ", indexed.paths[AssetDatabase.GetAssetPath(Shader)]));
            Import(Source.Replace("Name \"Color\"", "Name \"Color\" Tags { \"LightMode\"=\"Universal2D\" }")
                .Replace("#pragma target 4.5", "#pragma target 3.0").Replace("#pragma only_renderers d3d11", ""));
            Assert.IsNull(new WebCompiler(true, new[] { pipeline }).Check(Shader, Array.Empty<string>()));
            Import(Source.Replace("Name \"Color\"", "Name \"Color\" Tags { \"LightMode\"=\"CustomFullscreen\" }")
                .Replace("#pragma target 4.5", "#pragma target 3.0").Replace("#pragma only_renderers d3d11", ""));
            var compiler = new WebCompiler(true, new[] { pipeline });
            Assert.IsNotNull(compiler.Check(Shader, Array.Empty<string>()));
            Assert.IsNull(compiler.Check(Shader, Array.Empty<string>(), 0));
            StringAssert.Contains("missing pass index 2", compiler.Check(Shader, Array.Empty<string>(), 2));
        }
#endif

        [Test]
        public void DisabledMaterialBranchKeepsOriginalAndEnabledBranchConverts()
        {
            string code = Source.Replace("#pragma only_renderers d3d11", "").Replace("#pragma target 4.5",
                "#pragma shader_feature_local _ DETAIL_ON\n#pragma target 3.0\n#pragma target 4.5 DETAIL_ON");
            Import(code);
            var compiler = new WebCompiler(false);
            Assert.IsNull(compiler.Check(Shader, Array.Empty<string>()));
            Assert.IsNotNull(compiler.Check(Shader, new[] { "DETAIL_ON" }));
            string candidate = ShaderSource.Candidate(Shader, out _);
            StringAssert.Contains("#pragma target 3.5 DETAIL_ON", candidate);
            var shader = ShaderUtil.CreateShaderAsset(candidate, false);
            try { Assert.IsNull(compiler.Check(shader, new[] { "DETAIL_ON" })); }
            finally { UnityEngine.Object.DestroyImmediate(shader); }
        }

        [Test]
        public void ConditionalPragmasRespectLocalDefinesContinuationsAndUnknownIncludes()
        {
            const string code = "#define LEVEL 3\n#if LEVEL >= 4 || \\\n defined(SHADER_API_D3D11)\n#pragma target 5.0\n" +
                "#elif ! SHADER_API_GLES3\n#pragma require randomwrite\n#endif\n" +
                "#if VALUE_FROM_AN_INCLUDE > 2\n#pragma target 4.5\n#endif\n";
            Assert.IsFalse(ShaderSource.Restricted(code));
            Assert.IsEmpty(ShaderSource.UnsupportedRequirements(code));
            Assert.IsTrue(ShaderSource.Restricted(code.Replace("LEVEL 3", "LEVEL 4")));
        }

        [TestCase("!(LEVEL == (3))", false)]
        [TestCase("!LEVEL > 2", false)]
        [TestCase("(LEVEL >= (2)) && defined(SHADER_API_GLES3)", true)]
        [TestCase("1 < LEVEL == 1", true)]
        [TestCase("0 || (defined(UNKNOWN) && 0)", false)]
        [TestCase("(LEVEL & 2) != 0", true)]
        [TestCase("(LEVEL << 2) + 1 == 13", true)]
        [TestCase("LEVEL < 2 ? 0 : 1", true)]
        [TestCase("~LEVEL & 1", false)]
        public void NestedConditionsUseCOperatorPrecedence(string expression, bool restricted)
        {
            Assert.AreEqual(restricted, ShaderSource.Restricted("#define LEVEL 3\n#if " + expression + "\n#pragma target 5.0\n#endif"));
        }

        [TestCase(6, true)]
        [TestCase(4, false)]
        public void NestedHeadersAndFunctionMacrosSelectTheAuthoredFallback(int flags, bool usesFallback)
        {
            File.WriteAllText(dir + "/Flags.cginc", "#ifndef TEST_FLAGS_INCLUDED\n#define TEST_FLAGS_INCLUDED\n" +
                "#define FLAGS " + flags + "\n#define IS_SET(x, mask) (((x) & (mask)) != 0)\n#endif\n");
            File.WriteAllText(dir + "/Selector.cginc", "#include \"Flags.cginc\"\n#define FEATURE(x) IS_SET(FLAGS, x)\n");
            string code = Source.Replace("#pragma target 4.5", "#pragma target 3.0")
                .Replace("#pragma only_renderers d3d11", "#include \"Selector.cginc\"\n#if FEATURE(2)\n#pragma only_renderers d3d11\n#endif");
            Import(code.Substring(0, code.LastIndexOf('}')).TrimEnd() + " Fallback \"Unlit/Color\" }");
            using var compiler = new WebCompiler(false);
            var selected = new HashSet<string>();
            Assert.IsNull(compiler.Check(Shader, Array.Empty<string>(), selectedFallbacks: selected));
            Assert.AreEqual(usesFallback, selected.Contains("Unlit/Color"));
        }

        [Test]
        public void FallbackIsAShaderLevelDirective()
        {
            const string shader = "Shader \"Fallback\" { SubShader { Pass { CGPROGRAM\n" +
                "#define Fallback \"Ignored\"\nENDCG\n} } Fallback \"Authored\" }";
            Assert.AreEqual("Authored", ShaderSource.DeclaredFallback(shader));
        }

        [Test]
        public void HeaderGuardCannotOverrideAnEnabledKeyword()
        {
            var keys = new HashSet<string> { "DETAIL_ON" };
            const string code = "#ifndef DETAIL_ON\n#define DETAIL_ON 1\n#pragma target 5.0\n#endif";
            Assert.IsEmpty(ShaderSource.Restrictions(code, keys, keys));
            Assert.IsNotEmpty(ShaderSource.Restrictions(code, keys, new HashSet<string>()));
        }

        [Test]
        public void FragmentTextureBudgetIncludesArrayElementsAndSkipsVertexUniforms()
        {
            const string text = "#ifdef VERTEX\nuniform sampler2D atlas[8];\n#endif\n#ifdef FRAGMENT\n" +
                "uniform highp sampler2D atlas[15];\nuniform samplerCube sky;\nuniform isampler2D mask;\n#endif";
            Assert.AreEqual(17, IntegerSamplers.FragmentTextures(System.Text.Encoding.UTF8.GetBytes(text)));
        }

        [Test]
        public void RendererAndKeywordListsSpanPhysicalLines()
        {
            const string continuation = "\\" + "\n    ";
            string compatible = Source.Replace("#pragma target 4.5", "#pragma target 3.0")
                .Replace("only_renderers d3d11", "only_renderers d3d11 " + continuation + "gles3");
            Import(compatible);
            Assert.IsFalse(ShaderSource.Restricted(compatible));
            Assert.IsNull(new WebCompiler(false).Check(Shader, Array.Empty<string>()));
            string restricted = compatible.Replace(continuation + "gles3", continuation + "vulkan");
            Import(restricted);
            string code = ShaderSource.Candidate(Shader, out _);
            StringAssert.Contains("only_renderers d3d11 vulkan gles3", code);
            var groups = ShaderSource.RequiredKeywordSets("#pragma multi_compile FIRST " + continuation + "SECOND");
            CollectionAssert.AreEqual(new[] { "FIRST", "SECOND" }, groups.Single());
        }

        [Test]
        public void ConversionKeepsTheEarlierDesktopBranchOutOfTheWebPlayer()
        {
            string desktop = ShaderSource.Subshaders(Source).Single().text.Replace("target 4.5", "target 3.0").Replace("Name \"Color\"", "Name \"DesktopRed\"");
            string web = ShaderSource.Subshaders(Source).Single().text.Replace("only_renderers d3d11", "only_renderers gles3")
                .Replace("Name \"Color\"", "Name \"WebBlue\"");
            Import(Source.Replace(ShaderSource.Subshaders(Source).Single().text, desktop + "\n" + web));
            var audit = Audit.PreviewAsset(Shader);
            Assert.IsEmpty(audit.errors, audit.Text);
            StringAssert.Contains(desktop.Replace("\"Local.cginc\"", "\"" + dir + "/Local.cginc\""), audit.selectedCode);
            StringAssert.Contains("#pragma target 3.5", audit.selectedCode);
            StringAssert.DoesNotContain("only_renderers d3d11 gles3", audit.selectedCode);
        }

        [Test]
        public void AllExcludedPassesCanUseTheAuthorsExplicitShaderLabFallback()
        {
            Import(Source.Substring(0, Source.LastIndexOf('}')) + "Fallback \"Unlit/Color\"\n}");
            using var compiler = new WebCompiler(false);
            var selected = new HashSet<string>();
            Assert.IsNull(compiler.Check(Shader, Array.Empty<string>(), selectedFallbacks: selected));
            CollectionAssert.AreEquivalent(new[] { "Unlit/Color" }, selected);
        }

        [Test]
        public void NestedKeywordTargetUsesTheActualCompiledLanguageVersion()
        {
            Import(Source.Replace("#pragma only_renderers d3d11", "#pragma shader_feature_local _ DETAIL_ON")
                .Replace("#pragma target 4.5", "#pragma target 3.0\n#if defined(DETAIL_ON)\n#pragma target 4.5\n#endif"));
            var review = Audit.PreviewAsset(Shader);
            Assert.IsEmpty(review.errors, review.Text);
            if (review.selectedCode != null)
                StringAssert.Contains("#if defined(DETAIL_ON)\n#pragma target 3.5\n#endif", review.selectedCode);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SeparateSerializedShaderUsePreservesOriginalPrograms(bool embedded)
        {
            Import(Source.Replace("#pragma only_renderers d3d11", "").Replace("target 4.5", "target 3.0"));
            var material = new Material(Shader);
            var owner = ScriptableObject.CreateInstance<ShaderReferenceAsset>();
            AssetDatabase.CreateAsset(owner, dir + "/Owner.asset");
            if (embedded) AssetDatabase.AddObjectToAsset(material, owner);
            else AssetDatabase.CreateAsset(material, dir + "/Input.mat");
            owner.material = material;
            EditorUtility.SetDirty(owner);
            AssetDatabase.SaveAssets();
            var rule = new FallbackRule { material = material, fallback = Shader.Find("Unlit/Color"), alwaysUseOnWeb = true };
            var settings = BridgeSettings.instance;
            settings.fallbacks.Add(rule);
            settings.dynamicRoots.Add(owner);
            try
            {
                var materialOnly = Audit.Run(Array.Empty<string>(), true, false);
                Assert.IsFalse(materialOnly.programs[Shader].preserveOriginals);
                owner.shader = Shader;
                EditorUtility.SetDirty(owner);
                AssetDatabase.SaveAssetIfDirty(owner);
                var both = Audit.Run(Array.Empty<string>(), true, false);
                Assert.IsTrue(both.programs[Shader].preserveOriginals);
                StringAssert.Contains("Original shader: " + dir + "/Fix.shader", both.Text);
            }
            finally { settings.fallbacks.Remove(rule); settings.dynamicRoots.Remove(owner); }
        }

        [Test]
        public void ExplicitMappingsUseAWebOnlyFallbacksPropertyLayout()
        {
            var code = Source.Replace("target 4.5", "target 3.0").Replace("only_renderers d3d11", "only_renderers gles3")
                .Replace("BridgeTests/Fix", "BridgeTests/WebOnly").Replace("_Tint", "_WebTint").Replace("_Amount", "_Power");
            string path = dir + "/WebOnly.shader";
            File.WriteAllText(path, code);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var target = AssetDatabase.LoadAssetAtPath<Shader>(path);
            using var compiler = new WebCompiler(false);
            var input = new Material(Shader) { renderQueue = 2475 };
            input.SetColor("_Tint", Color.cyan);
            input.SetFloat("_Amount", .375f);
            var maps = new List<PropertyMap> {
                new PropertyMap { from = "_Tint", to = "_WebTint" }, new PropertyMap { from = "_Amount", to = "_Power" }
            };
            var result = compiler.BuildMaterial(input, target, maps, null, false);
            try
            {
                Assert.AreEqual(target, result.shader);
                Assert.AreEqual(2475, result.rawRenderQueue);
                using var data = new SerializedObject(result);
                SerializedProperty Saved(string list, string property)
                {
                    var values = data.FindProperty("m_SavedProperties." + list);
                    return Enumerable.Range(0, values.arraySize).Select(values.GetArrayElementAtIndex)
                        .Single(pair => pair.FindPropertyRelative("first").stringValue == property).FindPropertyRelative("second");
                }
                Assert.AreEqual(Color.cyan, Saved("m_Colors", "_WebTint").colorValue);
                Assert.AreEqual(.375f, Saved("m_Floats", "_Power").floatValue);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(result);
                UnityEngine.Object.DestroyImmediate(input);
            }
        }

        [Test]
        public void PureGlesShaderUsesItsAuthoredPassInTheDesktopEditor()
        {
            Import(Source.Replace("only_renderers d3d11", "only_renderers gles3").Replace("target 4.5", "target 3.0"));
            using var compiler = new WebCompiler(true, Array.Empty<RenderPipelineAsset>());
            Assert.IsNull(compiler.Check(Shader, Array.Empty<string>()));
            Assert.IsNotNull(compiler.Check(Shader, Array.Empty<string>(), 1));
            Assert.IsNull(Audit.PreviewAsset(Shader).selectedCode);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LinkedPassUsesTheWebDonorInEitherAuthoredOrder(bool webFirst)
        {
            string desktop = ShaderSource.Subshaders(Source).Single().text.Replace("target 4.5", "target 3.0");
            string web = desktop.Replace("only_renderers d3d11", "only_renderers gles3").Replace("return Ink();", "return float4(0,0,1,1);");
            string donor = "Shader \"Hidden/BridgeTests/Donor\" { " + (webFirst ? web + desktop : desktop + web) + " }";
            string path = dir + "/Donor.shader";
            File.WriteAllText(path, donor);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var proxy = ShaderSource.EditorProbe(donor, path, "d3d11", donor, ShaderSource.Subshaders(donor), _ => null, out _);
            StringAssert.Contains("return float4(0,0,1,1);", proxy);
            StringAssert.DoesNotContain("return Ink();", proxy);
            Import("Shader \"Hidden/BridgeTests/Fix\" { SubShader { UsePass \"Hidden/BridgeTests/Donor/COLOR\" } }");
            using var compiler = new WebCompiler(false);
            Assert.IsNull(compiler.Check(Shader, Array.Empty<string>()));
        }

        [Test]
        public void NewerGlslInEitherCompiledStageRequiresAFallback()
        {
            byte[] Encode(string text) => System.Text.Encoding.ASCII.GetBytes(text);
            Assert.IsTrue(WebCompiler.UsesWebGlsl(Encode("\0#version 300 es\nvoid main(){}\0#version 300 es")));
            Assert.IsFalse(WebCompiler.UsesWebGlsl(Encode("#version 300 es\n\0#version 310 es\n")));
            Assert.IsFalse(WebCompiler.UsesWebGlsl(Encode("#version\t320 es\n")));
        }

        [Test]
        public void ShaderLabLayoutIgnoresBracesInConditionalFunctionBodies()
        {
            string source = Source.Replace("Name \"Color\"\r", "Name \"Color\"").Replace("Name \"Color\"\nCGPROGRAM", "Name \"Color\" CGPROGRAM")
                .Replace("float4 F() : SV_Target { return Ink(); }",
                    "#if defined(SHADER_API_D3D11)\nfloat4 F() : SV_Target {\n#else\nfloat4 F() : SV_Target {\n#endif\nreturn Ink();\n}");
            Import(source);
            Assert.AreEqual(1, ShaderSource.Subshaders(source).Count);
            var audit = Audit.PreviewAsset(Shader);
            Assert.IsEmpty(audit.errors, audit.Text);
            StringAssert.Contains("only_renderers d3d11 gles3", audit.selectedCode);
        }

        [Test]
        public void DesktopOnlySubshaderFallsThroughToDrawableWebSubshader()
        {
            string original = Source.Replace("#pragma target 4.5", "#pragma target 3.0");
            string desktop = ShaderSource.Subshaders(original).Single().text.Replace("Name \"Color\"", "Tags { \"LightMode\"=\"DesktopFeature\" }");
            Import(original.Replace("#pragma only_renderers d3d11", "").Replace("SubShader", desktop + "\nSubShader"));
            Assert.IsNull(new WebCompiler(true, Array.Empty<RenderPipelineAsset>()).Check(Shader, Array.Empty<string>()));
        }

        [Test]
        public void ProjectMenuPreviewExportsTheVerifiedShaderWithoutApprovingABuild()
        {
            string before = File.ReadAllText(dir + "/Fix.shader");
            string plan = File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : null;
            var audit = Audit.PreviewAsset(Shader);
            Assert.IsEmpty(audit.errors, audit.Text);
            Assert.IsEmpty(audit.recipe.entries);
            Assert.IsNotEmpty(audit.selectedCode);
            string path = dir + "/Saved.shader";
            var exported = ShaderSource.SaveWebCopy(Shader, null, audit, path);
            Assert.IsTrue(exported.name.StartsWith("Web/"));
            StringAssert.Contains(dir + "/Local.cginc", File.ReadAllText(path));
            Assert.Throws<IOException>(() => ShaderSource.SaveWebCopy(Shader, null, audit, path));
            Assert.AreEqual(before, File.ReadAllText(dir + "/Fix.shader"));
            Assert.AreEqual(plan, File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : null);
            File.WriteAllText(dir + "/Local.cginc", "float4 Ink() { return 0; }");
            AssetDatabase.ImportAsset(dir + "/Local.cginc", ImportAssetOptions.ForceSynchronousImport);
            Assert.Throws<InvalidOperationException>(() => ShaderSource.SaveWebCopy(Shader, null, audit, dir + "/Stale.shader"));
            Assert.IsFalse(File.Exists(dir + "/Stale.shader"));
        }

        [Test]
        public void VisualFallbackCanOverrideACompilingMaterial()
        {
            Import(Source.Replace("#pragma only_renderers d3d11", "").Replace("#pragma target 4.5", "#pragma target 3.0"));
            var material = new Material(Shader);
            AssetDatabase.CreateAsset(material, dir + "/Visual.mat");
            var rule = new FallbackRule { material = material, fallback = Shader.Find("Unlit/Color") };
            var rules = BridgeSettings.instance.fallbacks;
            rules.Add(rule);
            try
            {
                var kept = Audit.PreviewAsset(material);
                Assert.IsEmpty(kept.errors, kept.Text);
                StringAssert.StartsWith("Original:", kept.rows.Single());
                StringAssert.Contains("original shader " + Shader.name, kept.selectedResult);
                rule.alwaysUseOnWeb = true;
                var manual = Audit.PreviewAsset(material);
                Assert.IsEmpty(manual.errors, manual.Text);
                StringAssert.StartsWith("Fallback:", manual.rows.Single());
                StringAssert.Contains("Web fallback for this material is " + rule.fallback.name, manual.selectedResult);
                Assert.AreEqual(Shader, material.shader);
            }
            finally { rules.Remove(rule); }
        }

        [Test]
        public void OptionalIntegerTextureReadsRequireAShaderRule()
        {
            string text = Source.Replace("#pragma only_renderers d3d11", "").Replace("#pragma target 4.5", "#pragma target 3.5")
                .Replace("#include \"Local.cginc\"", "Texture2D<int4> _OptionalIndices;")
                .Replace("return Ink();", "return float4(_OptionalIndices.Load(int3(0,0,0)));");
            Import(text);
            var original = Audit.PreviewAsset(Shader);
            Assert.IsEmpty(original.errors, original.Text);
            CollectionAssert.Contains(original.integerOptions, (Shader, "_OptionalIndices"));
            Assert.IsNull(original.selectedCode);
            var options = BridgeSettings.instance.optionalTextures;
            var rule = new OptionalTextureRule { shader = Shader, texture = "_OptionalIndices" };
            options.Add(rule);
            try
            {
                var approved = Audit.PreviewAsset(Shader);
                Assert.IsEmpty(approved.errors, approved.Text);
                StringAssert.Contains("FieldworkEmpty_OptionalIndices", approved.selectedCode);
                StringAssert.Contains("Load calls with zero", approved.Text);
                Assert.AreEqual(text, File.ReadAllText(dir + "/Fix.shader"));
                Assert.IsEmpty(approved.integerOptions);
            }
            finally { options.Remove(rule); }
        }

        [Test]
        public void InstancedMaterialAlsoChecksTheInstancingVariant()
        {
            Import(Source.Replace("#pragma only_renderers d3d11", "#pragma multi_compile_instancing")
                .Replace("#pragma target 4.5", "#pragma target 3.0\n#pragma target 4.5 INSTANCING_ON"));
            var material = new Material(Shader);
            try
            {
                Assert.IsNull(Audit.PreviewAsset(material).selectedCode);
                material.enableInstancing = true;
                var review = Audit.PreviewAsset(material);
                Assert.IsEmpty(review.errors, review.Text);
                StringAssert.Contains("#pragma target 3.5 INSTANCING_ON", review.selectedCode);
                StringAssert.Contains("INSTANCING_ON", review.Text);
            }
            finally { UnityEngine.Object.DestroyImmediate(material); }
        }

        [Test]
        public void OptionalTextureRuleRequiresOnlyTypedLoadCalls()
        {
            const string declaration = "Texture2D<uint4> _Flags; uint4 value = _Flags.Load(int3(1,0,0));";
            Assert.AreEqual("uint4", IntegerSamplers.LoadType(declaration, "_Flags"));
            Assert.IsNull(IntegerSamplers.LoadType(declaration + "_Flags.GetDimensions(w,h);", "_Flags"));
            Assert.IsNull(IntegerSamplers.LoadType(declaration.Replace("Texture2D<", "Texture2DArray<"), "_Flags"));
        }

        [Test]
        public void PreloadedPrefabBringsItsMaterialIntoTheBuildAudit()
        {
            string path = dir + "/Preloaded.mat";
            var mat = new Material(Shader);
            AssetDatabase.CreateAsset(mat, path);
            var obj = new GameObject("Preloaded");
            var original = PlayerSettings.GetPreloadedAssets();
            try
            {
                obj.AddComponent<MeshRenderer>().sharedMaterial = mat;
                var prefab = PrefabUtility.SaveAsPrefabAsset(obj, dir + "/Preloaded.prefab");
                PlayerSettings.SetPreloadedAssets(original.Append(prefab).ToArray());
                var inventory = Inventory.Collect(Array.Empty<string>(), false);
                CollectionAssert.Contains(inventory.used, path);
                Assert.IsTrue(inventory.paths[path].Any(owner => owner.Contains("Preloaded Assets")));
                StringAssert.Contains(path, string.Join("\n", Audit.Run(Array.Empty<string>(), false, false).errors));
            }
            finally
            {
                PlayerSettings.SetPreloadedAssets(original);
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }

        [Test]
        public void MultiCompileDefaultsRespectPassAndMaterialChoices()
        {
            string code = "#pragma multi_compile _IS_PASS_FWDBASE\n#pragma multi_compile_fragment COLD WARM\n" +
                "#pragma multi_compile_local _ OPTIONAL\n#pragma multi_compile __ FOG_ON\n" +
                "#pragma shader_feature_local GEOM_BRANCH GEOM_LEAF\n#pragma shader_feature_local EFFECT_BUMP\n" +
                "/* #pragma multi_compile IGNORED */\n// #pragma multi_compile NOPE\n";
            var groups = ShaderSource.RequiredKeywordSets(ShaderSource.WithoutComments(code));
            CollectionAssert.AreEqual(new[] { "COLD", "GEOM_BRANCH", "_IS_PASS_FWDBASE" }, ShaderSource.PassKeywords(groups, Array.Empty<string>()));
            CollectionAssert.AreEqual(new[] { "GEOM_LEAF", "WARM", "_IS_PASS_FWDBASE" }, ShaderSource.PassKeywords(groups, new[] { "WARM", "GEOM_LEAF", "_" }));
            Assert.IsTrue(WebCompiler.SkipPass("META"));
            Assert.IsTrue(WebCompiler.SkipPass("MotionVectors"));
            Assert.IsFalse(WebCompiler.SkipPass("Forward"));
        }

        [Test]
        public void KeywordRulesTranslateEnableAndDisableIndependently()
        {
            string code = Source.Replace("#pragma only_renderers d3d11",
                "#pragma shader_feature_local _ SOURCE_ON\n#pragma shader_feature_local _ DEST_ON\n#pragma shader_feature_local _ DETAIL_ON");
            File.WriteAllText(dir + "/Fix.shader", code);
            AssetDatabase.ImportAsset(dir + "/Fix.shader", ImportAssetOptions.ForceSynchronousImport);
            var original = new Material(Shader);
            try
            {
                original.EnableKeyword("SOURCE_ON");
                var rules = new List<KeywordMap> {
                    new KeywordMap { from="SOURCE_ON", to="DEST_ON" },
                    new KeywordMap { operation=KeywordMap.Operation.Disable, to="SOURCE_ON" },
                    new KeywordMap { operation=KeywordMap.Operation.Enable, to="DETAIL_ON" }
                };
                var maps = new List<PropertyMap>();
                var replacement = MaterialBuilder.Create(original, Shader, maps, rules);
                try
                {
                    Assert.IsTrue(replacement.IsKeywordEnabled("DEST_ON"));
                    Assert.IsTrue(replacement.IsKeywordEnabled("DETAIL_ON"));
                    Assert.IsFalse(replacement.IsKeywordEnabled("SOURCE_ON"));
                    Assert.IsTrue(original.IsKeywordEnabled("SOURCE_ON"));
                }
                finally { UnityEngine.Object.DestroyImmediate(replacement); }
                rules.Add(rules[0]);
                Assert.Throws<ArgumentException>(() => MaterialBuilder.Create(original, Shader, maps, rules));
                rules.RemoveAt(3);
                rules[0].from = "MISSING";
                Assert.Throws<ArgumentException>(() => MaterialBuilder.Create(original, Shader, maps, rules));
            }
            finally { UnityEngine.Object.DestroyImmediate(original); }
        }

        [Test]
        public void PlatformConditionsKeepDesktopBranchesIntact()
        {
            const string desktop = "#if defined(SHADER_API_D3D11) || defined(SHADER_API_METAL)\n#pragma target 4.5\n";
            Assert.IsFalse(ShaderSource.Restricted(desktop + "#elif defined(SHADER_API_GLES3)\n#pragma target 3.0\n#endif"));
            Assert.IsTrue(ShaderSource.Restricted(desktop + "#else\n#pragma only_renderers metal\n#endif"));
            string code = Source.Replace("#pragma target 4.5", desktop + "#else\n#pragma target 3.0\n#endif");
            File.WriteAllText(dir + "/Fix.shader", code);
            AssetDatabase.ImportAsset(dir + "/Fix.shader", ImportAssetOptions.ForceSynchronousImport);
            string candidate = ShaderSource.Candidate(Shader, out var diff);
            StringAssert.Contains(desktop, candidate);
            StringAssert.Contains("only_renderers d3d11 gles3", diff);
            Assert.IsFalse(ShaderSource.NeedsCustom("#pragma require derivatives 2darray : DETAIL_ON"));
            Assert.IsTrue(ShaderSource.NeedsCustom("#pragma require randomwrite"));
            Assert.IsFalse(ShaderSource.NeedsCustom("#ifdef SHADER_API_D3D11\nStructuredBuffer<float4> poses;\n#endif"));
            Assert.IsTrue(ShaderSource.NeedsCustom("#ifdef USE_SKINNING\nStructuredBuffer<float4> poses;\n#endif"));
            Assert.IsFalse(ShaderSource.NeedsCustom("#if (defined(SHADER_API_D3D11) || defined(SHADER_API_METAL)) && SHADER_TARGET >= 45\nStructuredBuffer<float4> poses;\n#endif"));
        }

        [Test]
        public void OnlyTheSelectedPipelineSubshaderIsRewritten()
        {
            int start = Source.IndexOf("SubShader", StringComparison.Ordinal);
            int end = Source.LastIndexOf('}');
            string builtin = Source.Substring(start, end - start);
            string foreign = builtin.Replace("SubShader {", "SubShader { Tags { \"RenderPipeline\"=\"HDRenderPipeline\" }");
            File.WriteAllText(dir + "/Fix.shader", Source.Substring(0, start) + foreign + builtin + "}");
            AssetDatabase.ImportAsset(dir + "/Fix.shader", ImportAssetOptions.ForceSynchronousImport);
            string code = ShaderSource.Candidate(Shader, out string change);
            StringAssert.Contains("Subshader 1", change);
            StringAssert.DoesNotContain("Subshader 0", change);
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(code, "#pragma target 4.5").Count);
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(code, "#pragma target 3.5").Count);
        }

        [Test]
        public void IncludeContentInvalidatesAnApprovalAcrossFreshAudits()
        {
            File.WriteAllText(dir + "/Color.hlsl", "float4 Ink() { return float4(1,0,0,1); }");
            File.WriteAllText(dir + "/Local.cginc", "#include \"Color.hlsl\"\n");
            AssetDatabase.ImportAsset(dir + "/Color.hlsl", ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(dir + "/Local.cginc", ImportAssetOptions.ForceSynchronousImport);
            var initial = new ShaderInputs().Fingerprint(Shader);
            File.WriteAllText(dir + "/Color.hlsl", "float4 Ink() { return float4(0,1,0,1); }");
            AssetDatabase.ImportAsset(dir + "/Color.hlsl", ImportAssetOptions.ForceSynchronousImport);
            Assert.AreNotEqual(initial, new ShaderInputs().Fingerprint(Shader));
        }

        [Test]
        public void CandidateKeepsSourceAndResolvesCustomInclude()
        {
            var code = ShaderSource.Candidate(Shader, out string diff);
            StringAssert.Contains("#pragma target 3.5", code);
            StringAssert.Contains("only_renderers d3d11 gles3", diff);
            StringAssert.Contains(dir + "/Local.cginc", code);
            Assert.AreEqual(Source, File.ReadAllText(dir + "/Fix.shader"));
        }

        [Test]
        public void ConditionalTargetOnlyReplacesTheMaterialThatEnablesIt()
        {
            string code = Source.Replace("#pragma target 4.5", "#pragma target 3.0\n#pragma target 4.5 DETAIL_ON")
                .Replace("#pragma only_renderers d3d11", "#pragma shader_feature_local _ DETAIL_ON");
            File.WriteAllText(dir + "/Fix.shader", code);
            AssetDatabase.ImportAsset(dir + "/Fix.shader", ImportAssetOptions.ForceSynchronousImport);
            var compiler = new WebCompiler(false);
            Assert.IsNull(compiler.Check(Shader, Array.Empty<string>()));
            Assert.IsNotNull(compiler.Check(Shader, new[] { "DETAIL_ON" }));
            string proposed = ShaderSource.Candidate(Shader, out var changes);
            StringAssert.Contains("#pragma target 3.5 DETAIL_ON", changes);
            var candidate = ShaderUtil.CreateShaderAsset(proposed, false);
            try { Assert.IsNull(compiler.Check(candidate, new[] { "DETAIL_ON" })); }
            finally { UnityEngine.Object.DestroyImmediate(candidate); }
        }

        [Test]
        public void RandomWriteRequirementIsReportedOnlyForItsKeyword()
        {
            string code = Source.Replace("#pragma target 4.5", "#pragma target 3.0\n#pragma require randomwrite : HEAVY")
                .Replace("#pragma only_renderers d3d11", "#pragma shader_feature_local _ HEAVY");
            File.WriteAllText(dir + "/Fix.shader", code);
            AssetDatabase.ImportAsset(dir + "/Fix.shader", ImportAssetOptions.ForceSynchronousImport);
            var compiler = new WebCompiler(false);
            Assert.IsNull(compiler.Check(Shader, Array.Empty<string>()));
            string issue = compiler.Check(Shader, new[] { "HEAVY" });
            StringAssert.Contains("[HEAVY]", issue);
            StringAssert.Contains("randomwrite", issue);
        }

        [Test]
        public void ConversionKeepsTextureAndTransformWithALinkedPass()
        {
            string code = Source.Replace("Properties {", "Properties { _Pattern (\"Pattern\", 2D) = \"white\" {} ")
                .Replace("} }\n}", "} UsePass \"Legacy Shaders/VertexLit/SHADOWCASTER\" }\n}");
            File.WriteAllText(dir + "/Fix.shader", code);
            AssetDatabase.ImportAsset(dir + "/Fix.shader", ImportAssetOptions.ForceSynchronousImport);
            var target = ShaderUtil.CreateShaderAsset(ShaderSource.Candidate(Shader, out _), false);
            var source = new Material(Shader);
            var texture = new Texture2D(2, 2);
            try
            {
                source.SetTexture("_Pattern", texture);
                source.SetTextureScale("_Pattern", new Vector2(2, 3));
                source.SetTextureOffset("_Pattern", new Vector2(.25f, .5f));
                var result = MaterialBuilder.Create(source, target, new List<PropertyMap>(), sameLayout: true);
                try
                {
                    Assert.AreSame(target, result.shader);
                    Assert.AreSame(texture, result.GetTexture("_Pattern"));
                    Assert.AreEqual(source.GetTextureScale("_Pattern"), result.GetTextureScale("_Pattern"));
                    Assert.AreEqual(source.GetTextureOffset("_Pattern"), result.GetTextureOffset("_Pattern"));
                }
                finally { UnityEngine.Object.DestroyImmediate(result); }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void FallbackKeepsAuthoredTagsPassStateAndQueue()
        {
            var source = new Material(Shader);
            source.SetOverrideTag("RenderType", "TransparentCutout");
            source.SetOverrideTag("CustomClassifier", "Foliage");
            source.SetShaderPassEnabled("ShadowCaster", false);
            source.renderQueue = 2475;
            var target = Shader.Find("Unlit/Color");
            var template = MaterialBuilder.Create(source, target, new List<PropertyMap>());
            var player = new Material(source);
            try
            {
                player.shader = template.shader;
                player.CopyPropertiesFromMaterial(template);
                Assert.AreEqual("TransparentCutout", player.GetTag("RenderType", false));
                Assert.AreEqual("Foliage", player.GetTag("CustomClassifier", false));
                Assert.IsFalse(player.GetShaderPassEnabled("ShadowCaster"));
                Assert.AreEqual(2475, player.rawRenderQueue);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(player);
                UnityEngine.Object.DestroyImmediate(template);
                UnityEngine.Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void ExplicitMapCopiesColorAndRejectsWrongTypes()
        {
            var m = new Material(Shader);
            try
            {
                m.SetColor("_Tint", Color.red);
                var maps = new List<PropertyMap> { new PropertyMap { from = "_Tint", to = "_Ink" } };
                var result = MaterialBuilder.Create(m, Shader, maps);
                try { Assert.AreEqual(Color.red, result.GetColor("_Ink")); }
                finally { UnityEngine.Object.DestroyImmediate(result); }
                maps[0].to = "_Amount";
                Assert.Throws<ArgumentException>(() => MaterialBuilder.Create(m, Shader, maps));
                maps[0].to = "_Missing";
                Assert.Throws<ArgumentException>(() => MaterialBuilder.Create(m, Shader, maps));
            }
            finally { UnityEngine.Object.DestroyImmediate(m); }
        }

        [Test]
        public void RuntimeRegistrationMakesAnUnreferencedMaterialABuildRoot()
        {
            var mat = new Material(Shader);
            AssetDatabase.CreateAsset(mat, dir + "/Dynamic.mat");
            var settings = BridgeSettings.instance;
            settings.dynamicRoots.Add(mat);
            try
            {
                var inventory = Inventory.Collect(Array.Empty<string>(), false);
                Assert.Contains(dir + "/Dynamic.mat", inventory.used.ToList());
                Assert.Contains(dir + "/Fix.shader", inventory.used.ToList());
            }
            finally { settings.dynamicRoots.Remove(mat); }
        }

        [Test]
        public void ShaderRuleAndMaterialOverrideCanShareASourceShader()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL) Assert.Ignore("Switch to Web to run the GLES compiler.");
            string fallbackCode = Source.Replace("BridgeTests/Fix", "BridgeTests/Web").Replace("#pragma target 4.5", "#pragma target 3.5")
                .Replace("#pragma only_renderers d3d11", "#pragma shader_feature_local _ GREEN_CARD");
            File.WriteAllText(dir + "/Web.shader", fallbackCode);
            AssetDatabase.ImportAsset(dir + "/Web.shader", ImportAssetOptions.ForceSynchronousImport);
            var target = AssetDatabase.LoadAssetAtPath<Shader>(dir + "/Web.shader");
            var first = new Material(Shader);
            var second = new Material(Shader);
            AssetDatabase.CreateAsset(first, dir + "/First.mat");
            AssetDatabase.CreateAsset(second, dir + "/Second.mat");
            var settings = BridgeSettings.instance;
            var shaderRule = new FallbackRule { shader = Shader, fallback = target };
            var materialRule = new FallbackRule
            {
                material = second,
                fallback = target,
                properties = { new PropertyMap { from = "_Tint", to = "_Ink" } }
            };
            settings.fallbacks.Add(shaderRule);
            settings.fallbacks.Add(materialRule);
            settings.dynamicRoots.Add(first);
            settings.dynamicRoots.Add(second);
            try
            {
                var audit = Audit.Run(Array.Empty<string>(), true, false);
                var entries = audit.recipe.entries.Where(e => e.shader.Key == AssetKey.Of(target).Key).ToArray();
                Assert.AreEqual(2, entries.Length, audit.Text);
                Assert.AreEqual(0, entries.Single(e => e.material.Key == AssetKey.Of(first).Key).properties.Count);
                Assert.AreEqual("_Ink", entries.Single(e => e.material.Key == AssetKey.Of(second).Key).properties[0].to);
            }
            finally
            {
                settings.dynamicRoots.Remove(first);
                settings.dynamicRoots.Remove(second);
                settings.fallbacks.Remove(shaderRule);
                settings.fallbacks.Remove(materialRule);
            }
        }

        [Test]
        public void InvalidCandidateAndMissingFallbackBlockUsedMaterials()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL) Assert.Ignore("Switch to Web to run the GLES compiler.");
            File.WriteAllText(dir + "/Fix.shader", Source.Replace("return Ink();", "\n#if defined(SHADER_API_GLES3)\nreturn missingFunction();\n#else\nreturn Ink();\n#endif\n"));
            AssetDatabase.ImportAsset(dir + "/Fix.shader", ImportAssetOptions.ForceSynchronousImport);
            var mat = new Material(Shader);
            AssetDatabase.CreateAsset(mat, dir + "/Broken.mat");
            var settings = BridgeSettings.instance;
            settings.dynamicRoots.Add(mat);
            var empty = new FallbackRule { material = mat, shader = Shader };
            try
            {
                var audit = Audit.Run(Array.Empty<string>(), true, false);
                Assert.IsTrue(audit.errors.Any(m => m.Contains("Broken.mat") && m.Contains("Candidate failed")), audit.Text);
                settings.fallbacks.Add(empty);
                audit = Audit.Run(Array.Empty<string>(), true, false);
                Assert.IsTrue(audit.errors.Any(m => m.Contains("Assign a Web raster fallback")), audit.Text);
            }
            finally { settings.dynamicRoots.Remove(mat); settings.fallbacks.Remove(empty); }
        }
    }
}
