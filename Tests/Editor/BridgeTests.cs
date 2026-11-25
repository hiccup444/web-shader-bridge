using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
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
