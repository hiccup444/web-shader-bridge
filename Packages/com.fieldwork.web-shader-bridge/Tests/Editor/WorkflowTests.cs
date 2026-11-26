using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Fieldwork.WebShaderBridge.Editor;

namespace Fieldwork.WebShaderBridge.Tests
{
    public class WorkflowTests
    {
        string directory;

        [SetUp]
        public void SetUp()
        {
            directory = "Assets/WebWorkflow-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(directory);
            AssetDatabase.Refresh();
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(directory);

        [TestCase("DecalScreenSpaceProjector", "DecalScreenSpaceProjector", true)]
        [TestCase("DecalScreenSpaceProjector", "UniversalForward", false)]
        [TestCase("DecalScreenSpaceMesh", "DecalScreenSpaceProjector", false)]
        public void ProjectorRequiresTheNamedAndTaggedPass(string pass, string mode, bool accepted)
        {
            string path = directory + "/Projector.shader";
            File.WriteAllText(path, "Shader \"Hidden/WebShaderBridge/ProjectorPass\" { SubShader { Tags { \"RenderPipeline\"=\"UniversalPipeline\" } " +
                "Pass { Name \"" + pass + "\" Tags { \"LightMode\"=\"" + mode + "\" } HLSLPROGRAM\n" +
                "#pragma vertex v\n#pragma fragment f\nfloat4 v(float4 p:POSITION):SV_POSITION{return p;} float4 f():SV_Target{return 1;}\nENDHLSL\n} } }");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            using var compiler = new WebCompiler(true, Array.Empty<UnityEngine.Rendering.RenderPipelineAsset>());
            string issue = compiler.Check(shader, Array.Empty<string>(), projector: true);
            if (accepted)
            {
                Assert.IsNull(issue);
                Assert.IsNotNull(compiler.Check(shader, Array.Empty<string>()));
            }
            else StringAssert.Contains("DecalScreenSpaceProjector", issue);
        }

#if FIELDWORK_TEST_URP
        [Test]
        public void ReadyMeshDoesNotHideAnEarlyFeatureReadingSceneColor()
        {
            var pipeline = Inventory.WebPipelines().FirstOrDefault();
            if (!pipeline || pipeline.GetType().Name != "UniversalRenderPipelineAsset") Assert.Ignore("Requires the URP fixture.");
            var graph = Import("");
            var camera = GraphCamera.Default;
            camera.color = 1;
            var inputs = new GraphResources(new[] { pipeline });
            var ready = new GraphDraw(3000);
            var early = new GraphDraw(-1, 250);
            foreach (var draws in new[] { new[] { ready, early }, new[] { early, ready } })
            {
                var issue = inputs.Check(graph, new[] { GraphResources.Color }, new[] { camera }, sampledDraws: (p, c, t) => draws).Single();
                Assert.IsTrue(issue.blocking);
                StringAssert.Contains("renderer feature draws before", issue.message);
            }
            Assert.IsEmpty(inputs.Check(graph, new[] { GraphResources.Color }, new[] { camera },
                sampledDraws: (p, c, t) => new[] { ready, new GraphDraw(-1, GraphDraw.BeforeTransparents) }));
        }

#endif

        Shader Import(string pragmas, string properties = "")
        {
            string path = directory + "/Test.shader";
            File.WriteAllText(path, "Shader \"Hidden/WebShaderBridge/Workflow\" { Properties { " + properties +
                " } SubShader { Pass {\nCGPROGRAM\n#pragma vertex vert_img\n#pragma fragment Frag\n" + pragmas +
                "\n#include \"UnityCG.cginc\"\nfloat4 Frag(v2f_img i) : SV_Target {\n#if SHADER_TARGET >= 45\nreturn float4(1,0,0,1);" +
                "\n#else\nreturn float4(0,1,0,1);\n#endif\n}\nENDCG\n} } Fallback Off }");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Shader>(path);
        }

        [TestCase("#pragma only_renderers d3d11", true)]
        [TestCase("#pragma exclude_renderers gles3", true)]
        [TestCase("#pragma target 4.5", false)]
        [TestCase("#pragma only_renderers d3d11\n#pragma target 4.5", false)]
        public void OnlyRendererListChangesCanSkipAppearanceReview(string pragmas, bool safe)
        {
            var shader = Import(pragmas);
            var audit = Audit.PreviewAsset(shader);
            Assert.IsNotNull(audit.selectedCode, audit.Text);
            Assert.AreEqual(safe, audit.rendererOnly.Contains(shader), audit.Text);
        }

        [Test]
        public void QueueComesFromTheWebSubshader()
        {
            var shader = Import("");
            string path = AssetDatabase.GetAssetPath(shader);
            var source = File.ReadAllText(path).Replace("SubShader {",
                "SubShader { Tags { \"RenderPipeline\"=\"HDRenderPipeline\" \"Queue\"=\"Geometry\" } Pass {} } " +
                "SubShader { Tags { \"Queue\"=\"Transparent-10\" }");
            File.WriteAllText(path, source);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            using var compiler = new WebCompiler(false);
            Assert.IsNull(compiler.CheckQueue(shader, Array.Empty<string>(), out int queue));
            Assert.AreEqual(2990, queue);
            Assert.IsNull(compiler.CheckQueue(shader, Array.Empty<string>(), out int cachedQueue));
            Assert.AreEqual(queue, cachedQueue);
            string otherPath = directory + "/Other.shader";
            File.WriteAllText(otherPath, source.Replace("Transparent-10", "Geometry+12"));
            AssetDatabase.ImportAsset(otherPath, ImportAssetOptions.ForceSynchronousImport);
            var other = AssetDatabase.LoadAssetAtPath<Shader>(otherPath);
            Assert.AreEqual(shader.name, other.name);
            Assert.IsNull(compiler.CheckQueue(other, Array.Empty<string>(), out int otherQueue));
            Assert.AreEqual(2012, otherQueue);
            Assert.AreEqual(2500, GraphResources.QueueIndex("Geometry+500"));
            Assert.AreEqual(2501, GraphResources.QueueIndex("Geometry+501"));
            Assert.AreEqual(2000, GraphResources.QueueIndex(null));
        }

        [Test]
        public void ApprovalTracksTheVerifiedMaterialEntry()
        {
            var shader = Import("");
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, directory + "/Source.mat");
            var entry = new Entry { material = AssetKey.Of(material), shader = AssetKey.Of(shader), inputHash = "first" };
            var audit = new Audit();
            audit.recipe.entries.Add(entry);
            var accepted = new System.Collections.Generic.Dictionary<Material, string> { [material] = JsonUtility.ToJson(entry) };
            Assert.IsEmpty(WebPreparation.NeedsReview(audit, accepted));
            entry.inputHash = "changed";
            CollectionAssert.AreEqual(new[] { entry }, WebPreparation.NeedsReview(audit, accepted));
        }

#if FIELDWORK_TEST_URP
        [TestCase("Legacy Shaders/Transparent/Diffuse", 3000, false)]
        [TestCase("Legacy Shaders/Transparent/Cutout/Diffuse", 2450, true)]
        public void LegacyDiffuseUsesTheSourceOpacityAndTextureTransform(string sourceName, int queue, bool cutout)
        {
            var source = new Material(Shader.Find(sourceName));
            Material copy = null;
            try
            {
                source.SetColor("_Color", new Color(.3f, .7f, .5f, .64f));
                source.SetTexture("_MainTex", Texture2D.grayTexture);
                source.SetTextureScale("_MainTex", new Vector2(2, .75f));
                source.SetTextureOffset("_MainTex", new Vector2(.1f, .2f));
                if (cutout) source.SetFloat("_Cutoff", .62f);
                var target = FallbackSuggestions.Targets(source)[0];
                Assert.AreEqual("Universal Render Pipeline/Simple Lit", target.name);
                var rule = FallbackSuggestions.Suggest(source, target);
                Assert.IsTrue(rule.legacyDiffuse);
                copy = MaterialBuilder.Create(source, target, rule.properties, rule.keywords, legacyDiffuse: true);
                Assert.AreEqual(queue, copy.renderQueue);
                Assert.AreEqual(cutout ? 1 : 0, copy.GetFloat("_ZWrite"));
                Assert.AreEqual(cutout, copy.IsKeywordEnabled("_ALPHATEST_ON"));
                Assert.AreEqual(!cutout, copy.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
                Assert.IsFalse(copy.IsKeywordEnabled("_SPECULAR_COLOR"));
                Assert.IsFalse(copy.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON"));
                Assert.AreEqual(source.GetColor("_Color"), copy.GetColor("_BaseColor"));
                Assert.AreSame(Texture2D.grayTexture, copy.GetTexture("_BaseMap"));
                Assert.AreEqual(source.GetTextureScale("_MainTex"), copy.GetTextureScale("_BaseMap"));
                Assert.AreEqual(source.GetTextureOffset("_MainTex"), copy.GetTextureOffset("_BaseMap"));
                if (cutout) Assert.AreEqual(.62f, copy.GetFloat("_Cutoff"));
                Assert.IsFalse(FallbackSuggestions.Suggest(source, Shader.Find("Universal Render Pipeline/Lit")).legacyDiffuse);
                Assert.AreEqual(-1, source.rawRenderQueue);
            }
            finally
            {
                if (copy) UnityEngine.Object.DestroyImmediate(copy);
                UnityEngine.Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void LegacyDiffuseUpgradeKeepsCompatibleOverridesAndLeavesTheEarlierRuleAlone()
        {
            var source = new Material(Shader.Find("Legacy Shaders/Transparent/Cutout/Diffuse"));
            try
            {
                var old = new FallbackRule { shader = source.shader, fallback = Shader.Find("Universal Render Pipeline/Lit"), alwaysUseOnWeb = true };
                old.properties.Add(new PropertyMap { from = "_Color", to = "_EmissionColor" });
                var rules = new System.Collections.Generic.List<FallbackRule> { old };
                Assert.AreSame(old, FallbackSuggestions.EarlierMapping(source, rules));
                Assert.AreSame(LegacyDiffuse.TargetShader(), FallbackSuggestions.Targets(source, true)[0]);
                var upgrade = FallbackSuggestions.UpgradeStandard(source, old);
                Assert.IsTrue(upgrade.legacyDiffuse && upgrade.alwaysUseOnWeb);
                Assert.AreSame(source, upgrade.material);
                Assert.IsTrue(upgrade.properties.Exists(m => m.from == "_Color" && m.to == "_EmissionColor"));
                Assert.IsFalse(old.legacyDiffuse);
                old.keywords.Add(new KeywordMap { to = "_ALPHATEST_ON", operation = KeywordMap.Operation.Disable });
                Assert.IsFalse(LegacyDiffuse.CanKeepOverrides(source, old));
                Assert.Throws<ArgumentException>(() => FallbackSuggestions.UpgradeStandard(source, old));
                Assert.AreEqual(1, old.keywords.Count);
                old.keywords.Clear();
                old.properties.Add(new PropertyMap { from = "_Cutoff", to = "_Metallic" });
                Assert.IsFalse(LegacyDiffuse.CanKeepOverrides(source, old));
                Assert.Throws<ArgumentException>(() => FallbackSuggestions.UpgradeStandard(source, old));
                Assert.AreEqual(2, old.properties.Count);
            }
            finally { UnityEngine.Object.DestroyImmediate(source); }
        }

        [TestCase("Legacy Shaders/Particles/VertexLit Blended", true)]
        [TestCase("Mobile/Particles/VertexLit Blended", false)]
        public void VertexLitParticleReplacementKeepsTransparencyAndTexturedEmission(string sourceName, bool emission)
        {
            var source = new Material(Shader.Find(sourceName));
            Material copy = null;
            try
            {
                Color color = emission ? new Color(.2f, .4f, .1f, 0) : Color.black;
                source.SetColor("_EmisColor", color);
                source.SetTexture("_MainTex", Texture2D.grayTexture);
                var shader = Shader.Find("Universal Render Pipeline/Particles/Lit");
                var before = new FallbackRule { material = source, fallback = shader };
                var rule = FallbackSuggestions.UpgradeStandard(source, before);
                Assert.IsFalse(before.standardParticles);
                Assert.IsTrue(rule.standardParticles);
                StringAssert.Contains("per pixel", StandardParticles.Description(source));
                copy = MaterialBuilder.Create(source, shader, rule.properties, rule.keywords, standardParticles: true);
                Assert.AreEqual(3000, copy.renderQueue);
                Assert.AreEqual(1, copy.GetFloat("_Surface"));
                Assert.AreEqual(0, copy.GetFloat("_ZWrite"));
                Assert.AreEqual(0, copy.GetFloat("_Cull"));
                Assert.AreEqual((int)UnityEngine.Rendering.BlendMode.SrcAlpha, copy.GetFloat("_SrcBlend"));
                Assert.AreEqual((int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha, copy.GetFloat("_DstBlend"));
                Assert.IsTrue(copy.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
                Assert.AreEqual(emission, copy.IsKeywordEnabled("_EMISSION"));
                Assert.AreEqual(color, copy.GetColor("_EmissionColor"));
                Assert.AreSame(Texture2D.grayTexture, copy.GetTexture("_EmissionMap"));
                Assert.AreSame(Texture2D.grayTexture, copy.GetTexture("_BaseMap"));
                Assert.AreEqual(sourceName, source.shader.name);
                Assert.AreEqual(-1, source.rawRenderQueue);
                Assert.IsFalse(FallbackSuggestions.Suggest(source, Shader.Find("Universal Render Pipeline/Particles/Unlit")).standardParticles);
            }
            finally
            {
                if (copy) UnityEngine.Object.DestroyImmediate(copy);
                UnityEngine.Object.DestroyImmediate(source);
            }
        }

        [TestCase("Particles/Standard Unlit", "Unlit", 0, 0, 0)]
        [TestCase("Particles/Standard Unlit", "Unlit", 1, 0, 0)]
        [TestCase("Particles/Standard Unlit", "Unlit", 2, 1, 0)]
        [TestCase("Particles/Standard Unlit", "Unlit", 3, 1, 1)]
        [TestCase("Particles/Standard Unlit", "Unlit", 4, 1, 2)]
        [TestCase("Particles/Standard Unlit", "Unlit", 5, 1, 2)]
        [TestCase("Particles/Standard Unlit", "Unlit", 6, 1, 3)]
        [TestCase("Particles/Standard Surface", "Lit", 2, 1, 0)]
        [TestCase("Particles/Standard Surface", "Lit", 4, 1, 2)]
        [TestCase("Particles/Standard Surface", "Lit", 5, 1, 2)]
        public void StandardParticlesUseTheSelectedSurfaceAndBlend(string sourceName, string targetName, int mode, int surface, int blend)
        {
            var source = new Material(Shader.Find(sourceName));
            var target = Shader.Find("Universal Render Pipeline/Particles/" + targetName);
            Material copy = null;
            try
            {
                source.SetFloat("_Mode", mode);
                source.SetFloat("_FlipbookMode", 1);
                source.SetFloat("_CameraFadingEnabled", 1);
                source.SetFloat("_SoftParticlesEnabled", 1);
                source.SetFloat("_EmissionEnabled", 0);
                source.SetColor("_EmissionColor", Color.red);
                source.renderQueue = 3117;
                var rule = FallbackSuggestions.Suggest(source, target);
                Assert.IsTrue(rule.standardParticles);
                copy = MaterialBuilder.Create(source, target, rule.properties, rule.keywords, standardParticles: true);
                Assert.AreEqual(surface, copy.GetFloat("_Surface"));
                Assert.AreEqual(blend, copy.GetFloat("_Blend"));
                Assert.AreEqual(mode == 1, copy.IsKeywordEnabled("_ALPHATEST_ON"));
                Assert.AreEqual(surface == 1, copy.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
                Assert.AreEqual(surface == 1, copy.IsKeywordEnabled("_SOFTPARTICLES_ON"));
                Assert.IsTrue(copy.IsKeywordEnabled("_FLIPBOOKBLENDING_ON"));
                Assert.IsFalse(copy.IsKeywordEnabled("_EMISSION"));
                Assert.AreEqual(3117, copy.rawRenderQueue);
                Assert.AreEqual((int)(mode == 5 ? UnityEngine.Rendering.BlendOp.ReverseSubtract : UnityEngine.Rendering.BlendOp.Add), copy.GetFloat("_BlendOp"));
                if (mode == 2 || mode == 4 || mode == 5) Assert.AreEqual((int)UnityEngine.Rendering.BlendMode.SrcAlpha, copy.GetFloat("_SrcBlend"));
            }
            finally
            {
                if (copy) UnityEngine.Object.DestroyImmediate(copy);
                UnityEngine.Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void UpgradedParticleRuleKeepsExplicitPropertyAndKeywordOverrides()
        {
            var source = new Material(Shader.Find("Particles/Standard Unlit"));
            Material result = null;
            try
            {
                source.SetFloat("_Mode", 2);
                source.SetFloat("_CameraFadingEnabled", 1);
                source.SetFloat("_EmissionEnabled", 0);
                var earlier = new FallbackRule { material = source, fallback = Shader.Find("Universal Render Pipeline/Particles/Unlit"), alwaysUseOnWeb = true };
                earlier.properties.Add(new PropertyMap { from = "_Mode", to = "_BlendOp" });
                earlier.properties.Add(new PropertyMap { from = "_CameraFadingEnabled", to = "_DistortionEnabled" });
                earlier.keywords.Add(new KeywordMap { operation = KeywordMap.Operation.Enable, to = "_EMISSION" });
                var upgrade = FallbackSuggestions.UpgradeStandard(source, earlier);
                Assert.IsFalse(earlier.standardParticles);
                Assert.IsTrue(upgrade.standardParticles);
                Assert.IsTrue(upgrade.alwaysUseOnWeb);
                result = MaterialBuilder.Create(source, upgrade.fallback, upgrade.properties, upgrade.keywords, standardParticles: true);
                Assert.AreEqual((float)UnityEngine.Rendering.BlendOp.Add, result.GetFloat("_BlendOp"));
                Assert.AreEqual(1f, result.GetFloat("_DistortionEnabled"));
                Assert.IsTrue(result.IsKeywordEnabled("_DISTORTION_ON"));
                Assert.IsTrue(result.IsKeywordEnabled("_EMISSION"));
                Assert.AreEqual(0f, source.GetFloat("_DistortionEnabled"));
            }
            finally
            {
                if (result) UnityEngine.Object.DestroyImmediate(result);
                UnityEngine.Object.DestroyImmediate(source);
            }
        }

        [TestCase(7f)]
        [TestCase(2.5f)]
        public void CustomParticleBlendNeedsAnExplicitReplacement(float mode)
        {
            var source = new Material(Shader.Find("Particles/Standard Unlit"));
            try
            {
                source.SetFloat("_Mode", mode);
                var rule = FallbackSuggestions.Suggest(source, Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                Assert.IsTrue(StandardParticles.IsSource(source));
                Assert.IsFalse(rule.standardParticles);
                StringAssert.Contains("custom Web replacement", StandardParticles.Description(source));
            }
            finally { UnityEngine.Object.DestroyImmediate(source); }
        }

        [TestCase(0, 2000)]
        [TestCase(1, 2450)]
        [TestCase(2, 3000)]
        [TestCase(3, 3000)]
        public void StandardReplacementUsesTheUrpSurfaceState(int mode, int queue)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var source = new Material(Shader.Find("Standard"));
            Material copy = null;
            try
            {
                source.SetFloat("_Mode", mode);
                source.SetFloat("_Glossiness", 0.86f);
                source.SetFloat("_Cutoff", 0.31f);
                var rule = FallbackSuggestions.Suggest(source, shader);
                Assert.IsTrue(rule.standardLit);
                copy = MaterialBuilder.Create(source, shader, rule.properties, rule.keywords, standardLit: rule.standardLit);
                Assert.AreEqual(0.86f, copy.GetFloat("_Smoothness"));
                Assert.AreEqual(0.31f, copy.GetFloat("_Cutoff"));
                Assert.AreEqual(mode >= 2, copy.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
                Assert.AreEqual(mode == 1, copy.IsKeywordEnabled("_ALPHATEST_ON"));
                Assert.AreEqual(mode == 3, copy.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON"));
                Assert.AreEqual(mode >= 2 ? 1 : 0, copy.GetFloat("_Surface"));
                Assert.AreEqual(mode == 2 ? 5 : 1, copy.GetFloat("_SrcBlend"));
                Assert.AreEqual(mode >= 2 ? 10 : 0, copy.GetFloat("_DstBlend"));
                Assert.AreEqual(mode < 2 ? 1 : 0, copy.GetFloat("_ZWrite"));
                Assert.AreEqual(mode < 2, copy.GetShaderPassEnabled("DepthOnly"));
                Assert.AreEqual(mode < 2, copy.GetShaderPassEnabled("ShadowCaster"));
                Assert.AreEqual(queue, copy.renderQueue);
                Assert.AreEqual(-1, source.rawRenderQueue);
            }
            finally
            {
                if (copy) UnityEngine.Object.DestroyImmediate(copy);
                UnityEngine.Object.DestroyImmediate(source);
            }
        }

        [TestCase("Standard", "_MetallicGlossMap")]
        [TestCase("Standard (Specular setup)", "_SpecGlossMap")]
        public void StandardGlossMapsAndCustomQueueSurviveReplacement(string name, string map)
        {
            var target = Shader.Find("Universal Render Pipeline/Lit");
            var source = new Material(Shader.Find(name)) { renderQueue = 3117 };
            Material copy = null;
            try
            {
                source.SetTexture(map, Texture2D.whiteTexture);
                source.SetFloat("_GlossMapScale", 0.72f);
                source.SetFloat("_Glossiness", 0.15f);
                source.SetShaderPassEnabled("ShadowCaster", false);
                var rule = FallbackSuggestions.Suggest(source, target);
                copy = MaterialBuilder.Create(source, target, rule.properties, rule.keywords, standardLit: rule.standardLit);
                Assert.AreEqual(0.72f, copy.GetFloat("_Smoothness"));
                Assert.AreSame(Texture2D.whiteTexture, copy.GetTexture(map));
                Assert.IsTrue(copy.IsKeywordEnabled("_METALLICSPECGLOSSMAP"));
                Assert.AreEqual(name != "Standard", copy.IsKeywordEnabled("_SPECULAR_SETUP"));
                Assert.AreEqual(3117, copy.rawRenderQueue);
                Assert.IsFalse(copy.GetShaderPassEnabled("ShadowCaster"));
            }
            finally
            {
                if (copy) UnityEngine.Object.DestroyImmediate(copy);
                UnityEngine.Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void UpgradeReplacesOldSurfaceMappingsAndKeepsAuthoredOverrides()
        {
            var source = new Material(Shader.Find("Standard"));
            Material copy = null;
            try
            {
                var earlier = new FallbackRule { shader = source.shader, fallback = Shader.Find("Universal Render Pipeline/Lit") };
                earlier.properties.Add(new PropertyMap { from = "_Mode", to = "_Surface" });
                earlier.properties.Add(new PropertyMap { from = "_Glossiness", to = "_OcclusionStrength" });
                earlier.keywords.Add(new KeywordMap { from = "_ALPHATEST_ON", to = "_ALPHATEST_ON" });
                earlier.keywords.Add(new KeywordMap { to = "_EMISSION", operation = KeywordMap.Operation.Enable });
                source.SetFloat("_Mode", 2);
                source.SetFloat("_Glossiness", 0.34f);
                var rule = FallbackSuggestions.UpgradeStandard(source, earlier);
                Assert.AreSame(source, rule.material);
                Assert.IsFalse(rule.alwaysUseOnWeb);
                Assert.AreEqual(1, rule.keywords.Count);
                Assert.AreEqual(2, earlier.properties.Count);
                copy = MaterialBuilder.Create(source, rule.fallback, rule.properties, rule.keywords, standardLit: rule.standardLit);
                Assert.AreEqual(1, copy.GetFloat("_Surface"));
                Assert.IsTrue(copy.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
                Assert.IsTrue(copy.IsKeywordEnabled("_EMISSION"));
                Assert.AreEqual(0.34f, copy.GetFloat("_OcclusionStrength"));
            }
            finally
            {
                if (copy) UnityEngine.Object.DestroyImmediate(copy);
                UnityEngine.Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void StandardDetailTilingKeepsUv0AndIdentifiesUv1()
        {
            var source = new Material(Shader.Find("Standard"));
            Material copy = null;
            try
            {
                source.SetTexture("_DetailAlbedoMap", Texture2D.whiteTexture);
                source.SetTextureScale("_MainTex", new Vector2(2, 4));
                source.SetTextureOffset("_MainTex", new Vector2(0.25f, 0.5f));
                source.SetTextureScale("_DetailAlbedoMap", new Vector2(6, 8));
                source.SetTextureOffset("_DetailAlbedoMap", new Vector2(1, 2));
                var target = Shader.Find("Universal Render Pipeline/Lit");
                var rule = FallbackSuggestions.Suggest(source, target);
                copy = MaterialBuilder.Create(source, target, rule.properties, rule.keywords, standardLit: rule.standardLit);
                Assert.AreEqual(new Vector2(3, 2), copy.GetTextureScale("_DetailAlbedoMap"));
                Assert.AreEqual(new Vector2(0.25f, 1), copy.GetTextureOffset("_DetailAlbedoMap"));
                source.SetFloat("_UVSec", 1);
                StringAssert.Contains("UV1", StandardLit.Description(source));
            }
            finally
            {
                if (copy) UnityEngine.Object.DestroyImmediate(copy);
                UnityEngine.Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void TransparentStandardCanUseAlbedoAlphaForSmoothness()
        {
            var source = new Material(Shader.Find("Standard"));
            Material copy = null;
            try
            {
                source.SetFloat("_Mode", 2);
                source.SetFloat("_SmoothnessTextureChannel", 1);
                source.SetFloat("_GlossMapScale", 0.69f);
                var target = Shader.Find("Universal Render Pipeline/Lit");
                var rule = FallbackSuggestions.Suggest(source, target);
                copy = MaterialBuilder.Create(source, target, rule.properties, rule.keywords, standardLit: rule.standardLit);
                Assert.IsTrue(copy.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
                Assert.IsTrue(copy.IsKeywordEnabled("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A"));
                Assert.AreEqual(0.69f, copy.GetFloat("_Smoothness"));
            }
            finally
            {
                if (copy) UnityEngine.Object.DestroyImmediate(copy);
                UnityEngine.Object.DestroyImmediate(source);
            }
        }

        [TestCase(0, true, false)]
        [TestCase(1, true, false)]
        [TestCase(2, false, false)]
        [TestCase(2, true, true)]
        public void BrowserRiskRequiresForwardPlusAndAdditionalShadows(int mode, bool shadows, bool expectRisk)
        {
            var type = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime");
            var renderer = ScriptableObject.CreateInstance("UniversalRendererData");
            AssetDatabase.CreateAsset(renderer, directory + "/Renderer.asset");
            var pipeline = (UnityEngine.Rendering.RenderPipelineAsset)type.GetMethod("Create", new[] { renderer.GetType().BaseType }).Invoke(null, new object[] { renderer });
            AssetDatabase.CreateAsset(pipeline, directory + "/Pipeline.asset");
            using var asset = new SerializedObject(pipeline);
            using var data = new SerializedObject(renderer);
            data.FindProperty("m_RenderingMode").intValue = mode;
            data.ApplyModifiedPropertiesWithoutUndo();
            asset.FindProperty("m_AdditionalLightShadowsSupported").boolValue = shadows;
            asset.FindProperty("m_SupportsHDR").boolValue = true;
            asset.FindProperty("m_MSAA").intValue = 4;
            asset.ApplyModifiedPropertiesWithoutUndo();
            var findings = UrpSettings.Review(pipeline).ToArray();
            var risks = findings.Where(f => f.issues.Length != 0).ToArray();
            Assert.AreEqual(expectRisk ? 1 : 0, risks.Length);
            Assert.IsTrue(findings.Any(f => f.field == "m_SupportsHDR" && f.issues.Length == 0));
            Assert.IsTrue(findings.Any(f => f.field == "m_MSAA" && f.issues.Length == 0));
            if (expectRisk)
            {
                CollectionAssert.AreEqual(new[]
                {
                    ("UUM-79248", "https://issuetracker.unity.com/issues/22047"),
                    ("UUM-111609", "https://issuetracker.unity.com/issues/13594")
                }, risks[0].issues);
                Assert.AreEqual("m_RenderingMode", risks[0].field);
                Assert.AreEqual("m_AdditionalLightShadowsSupported", risks[0].alternative.field);
                Assert.IsFalse(findings.Any(f => f.issues.Length == 0 && f.field == risks[0].alternative.field));
            }
        }

        [Test]
        public void GraphProviderBelongsToOneCameraAndMaterial()
        {
            var urp = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime");
            var renderer = ScriptableObject.CreateInstance("UniversalRendererData");
            AssetDatabase.CreateAsset(renderer, directory + "/Renderer.asset");
            var pipeline = (UnityEngine.Rendering.RenderPipelineAsset)urp.GetMethod("Create", new[] { renderer.GetType().BaseType }).Invoke(null, new object[] { renderer });
            AssetDatabase.CreateAsset(pipeline, directory + "/Pipeline.asset");
            var shader = Import("");
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, directory + "/Graph.mat");
            var resources = new GraphResources(new[] { pipeline });
            var a = new GraphCamera { id = "scene/0", name = "Camera", color = 0, depth = 0, renderer = -1 };
            var b = new GraphCamera { id = "scene/1", name = "Camera", color = 0, depth = 0, renderer = -1 };
            var rule = new GraphTextureProvider { graph = shader, material = material, pipeline = pipeline, camera = a.id, renderer = -1, texture = GraphResources.Depth };
            BridgeSettings.instance.graphTextureProviders.Add(rule);
            try
            {
                var issues = resources.Check(shader, new[] { GraphResources.Depth }, new[] { a, b }, material).ToArray();
                Assert.AreEqual(1, issues.Length);
                Assert.AreEqual(b.id, issues[0].camera);
                Assert.IsTrue(issues[0].blocking);
                Assert.AreEqual(2, resources.Check(shader, new[] { GraphResources.Depth }, new[] { a, b }).Count());
                a.depth = 1;
                Assert.IsEmpty(resources.Check(shader, new[] { GraphResources.Depth }, new[] { a }));
                a.overlay = true;
                Assert.IsFalse(resources.Check(shader, new[] { GraphResources.Depth }, new[] { a }).Single().blocking);
            }
            finally { BridgeSettings.instance.graphTextureProviders.Remove(rule); }
        }

        [Test]
        public void SuggestedReplacementCopiesMainAttributesAndDeclaredKeywords()
        {
            var target = Shader.Find("Universal Render Pipeline/Lit");
            var shader = Import("#pragma multi_compile_local _ _ALPHATEST_ON", "[MainColor] _Ink(\"Ink\",Color)=(1,1,1,1)\n" +
                "[MainTexture] _Art(\"Art\",2D)=\"white\"{}\n_BumpMap(\"Normal\",2D)=\"bump\"{}\n");
            var material = new Material(shader);
            Material replacement = null;
            try
            {
                material.SetColor("_Ink", Color.cyan);
                material.SetTexture("_Art", Texture2D.blackTexture);
                material.SetTextureScale("_Art", new Vector2(2, 4));
                material.EnableKeyword("_ALPHATEST_ON");
                var rule = FallbackSuggestions.Suggest(material, target);
                CollectionAssert.Contains(rule.properties.Select(p => p.from + ":" + p.to), "_Art:_BaseMap");
                CollectionAssert.Contains(rule.properties.Select(p => p.from + ":" + p.to), "_Ink:_BaseColor");
                CollectionAssert.Contains(rule.properties.Select(p => p.from + ":" + p.to), "_BumpMap:_BumpMap");
                replacement = MaterialBuilder.Create(material, target, rule.properties, rule.keywords);
                Assert.AreEqual(Color.cyan, replacement.GetColor("_BaseColor"));
                Assert.AreSame(Texture2D.blackTexture, replacement.GetTexture("_BaseMap"));
                Assert.AreEqual(new Vector2(2, 4), replacement.GetTextureScale("_BaseMap"));
                Assert.IsTrue(replacement.IsKeywordEnabled("_ALPHATEST_ON"));
                Assert.AreSame(shader, material.shader);
            }
            finally
            {
                if (replacement) UnityEngine.Object.DestroyImmediate(replacement);
                UnityEngine.Object.DestroyImmediate(material);
            }
        }
#endif
    }
}
