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
    public class ReviewRegressionTests
    {
        string dir;
        const string Prefix = "Hidden/WebShaderBridge/Review/";
        const string Raster = "float4 V(float4 p : POSITION) : SV_POSITION { return p; }\n" +
            "float4 F() : SV_Target { return 1; }\n";

        [SetUp]
        public void SetUp()
        {
            dir = "Assets/Review-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(dir);

        static string Pass(string pragmas = "", string functions = Raster, string tags = "") =>
            "Pass { Name \"COLOR\" " + tags + "\nCGPROGRAM\n#pragma vertex V\n#pragma fragment F\n" +
            pragmas + "\n" + functions + "ENDCG\n}\n";

        Shader Import(string name, string passes, string fallback = "Off")
        {
            string path = dir + "/" + name + ".shader";
            File.WriteAllText(path, "Shader \"" + Prefix + name + "\" { SubShader {\n" + passes + "}\nFallback " + fallback + "\n}");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Shader>(path);
        }

        void AssertCollectionPasses(Audit audit, Shader shader)
        {
            Assert.IsTrue(audit.programs.TryGetValue(shader, out var uses) && uses.collection.Count > 0, audit.Text);
            Assert.IsEmpty(audit.errors.Where(e => e.Contains(dir) || e.Contains(shader.name)), audit.Text);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RegisteredVariantBlocksWebBuildWhenOnlyTheRuntimeKeywordNeedsGeometry(bool withMaterial)
        {
            const string key = "RUNTIME_GEOMETRY";
            var shader = Import("Runtime", Pass("#pragma multi_compile _ " + key + "\n#pragma require geometry : " + key));
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, dir + "/Default.mat");
            var variants = new ShaderVariantCollection();
            string path = dir + "/Runtime.shadervariants";
            AssetDatabase.CreateAsset(variants, path);
            var settings = BridgeSettings.instance;
            var preloaded = PlayerSettings.GetPreloadedAssets();
            try
            {
                if (withMaterial) settings.dynamicRoots.Add(material);
                PlayerSettings.SetPreloadedAssets(preloaded.Append(variants).ToArray());
                Assert.IsFalse(material.IsKeywordEnabled(key));
                Assert.IsTrue(variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.Normal)));
                AssetDatabase.SaveAssets();
                AssertCollectionPasses(Audit.Run(Array.Empty<string>(), false, false, writeReport: false), shader);

                Assert.IsTrue(variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.Normal, key)));
                EditorUtility.SetDirty(variants);
                AssetDatabase.SaveAssets();
                var audit = Audit.Run(Array.Empty<string>(), false, false, writeReport: false);
                var message = string.Join("\n", audit.errors);
                StringAssert.Contains(key, message);
                StringAssert.Contains(shader.name, message);
                StringAssert.Contains("Normal", message);
                StringAssert.Contains(path, message);
                if (!withMaterial) StringAssert.Contains(path, BridgeWindow.ShortReason(audit.errors.Single(e => e.Contains(key))));
                if (withMaterial) CollectionAssert.Contains(audit.unresolved, material);
                var failure = Assert.Throws<UnityEditor.Build.BuildFailedException>(() => WebBuild.Verify(Array.Empty<string>()));
                StringAssert.Contains(key, failure.Message);
            }
            finally
            {
                PlayerSettings.SetPreloadedAssets(preloaded);
                settings.dynamicRoots.Remove(material);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RegisteredShadowVariantChecksOnlyItsOwnPass(bool withMaterial)
        {
            const string group = "#pragma multi_compile _ RUNTIME_DETAIL";
            var shader = Import("PassBuckets", Pass(group + "\n#pragma require geometry : RUNTIME_DETAIL") +
                Pass(group, tags: "Tags { \"LightMode\"=\"ShadowCaster\" }"));
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, dir + "/Default.mat");
            var variants = new ShaderVariantCollection();
            Assert.IsTrue(variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.ShadowCaster, "RUNTIME_DETAIL")));
            AssetDatabase.CreateAsset(variants, dir + "/Shadow.shadervariants");
            var roots = BridgeSettings.instance.dynamicRoots;
            try
            {
                roots.Add(variants);
                if (withMaterial) roots.Add(material);
                var audit = Audit.Run(Array.Empty<string>(), false, false, writeReport: false);
                AssertCollectionPasses(audit, shader);
            }
            finally
            {
                roots.Remove(material);
                roots.Remove(variants);
            }
        }

        [Test]
        public void RegisteredVariantCanUseAWebOnlyPass()
        {
            const string group = "#pragma multi_compile _ WEB_DETAIL";
            var shader = Import("WebOnly", Pass(group));
            var variants = new ShaderVariantCollection();
            Assert.IsTrue(variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.Normal, "WEB_DETAIL")));
            AssetDatabase.CreateAsset(variants, dir + "/WebOnly.shadervariants");
            AssetDatabase.SaveAssets();
            var roots = BridgeSettings.instance.dynamicRoots;
            try
            {
                roots.Add(variants);
                foreach (string passes in new[] { Pass(group + "\n#pragma only_renderers gles3"),
                    Pass(group + "\n#pragma only_renderers d3d11") + Pass(group) })
                {
                    Import("WebOnly", passes);
                    var audit = Audit.Run(Array.Empty<string>(), false, false, writeReport: false);
                    AssertCollectionPasses(audit, shader);
                }
            }
            finally { roots.Remove(variants); }
        }

        [Test]
        public void RegisteredKeywordRemovedFromShaderDoesNotFallBackToDefault()
        {
            var shader = Import("Renamed", Pass("#pragma multi_compile _ OLD_NAME"));
            var variants = new ShaderVariantCollection();
            Assert.IsTrue(variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.Normal, "OLD_NAME")));
            AssetDatabase.CreateAsset(variants, dir + "/Old.shadervariants");
            AssetDatabase.SaveAssets();
            Import("Renamed", Pass("#pragma multi_compile _ NEW_NAME"));
            var roots = BridgeSettings.instance.dynamicRoots;
            try
            {
                roots.Add(variants);
                var run = Audit.Run(Array.Empty<string>(), false, false, writeReport: false);
                StringAssert.Contains("OLD_NAME", string.Join("\n", run.errors));
            }
            finally { roots.Remove(variants); }
        }

        [Test]
        public void RegisteredVariantOnDirectShaderStillBlocksWhenItsMaterialIsReplaced()
        {
            const string group = "#pragma multi_compile _ DETAIL";
            var shader = Import("Direct", Pass(group + "\n#pragma require geometry : DETAIL"));
            var fallback = Import("Replacement", Pass(group));
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, dir + "/Replaced.mat");
            var variants = new ShaderVariantCollection();
            Assert.IsTrue(variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.Normal, "DETAIL")));
            AssetDatabase.CreateAsset(variants, dir + "/Direct.shadervariants");
            var rule = new FallbackRule { material = material, fallback = fallback };
            var settings = BridgeSettings.instance;
            try
            {
                settings.dynamicRoots.Add(variants);
                settings.dynamicRoots.Add(material);
                settings.fallbacks.Add(rule);
                var replaced = Audit.Run(Array.Empty<string>(), true, false, writeReport: false);
                AssertCollectionPasses(replaced, shader);
                Assert.IsTrue(replaced.recipe.entries.Any(e => e.material.Key == AssetKey.Of(material).Key));
                settings.dynamicRoots.Add(shader);
                var direct = Audit.Run(Array.Empty<string>(), true, false, writeReport: false);
                StringAssert.Contains("DETAIL", string.Join("\n", direct.errors));
            }
            finally
            {
                settings.dynamicRoots.Remove(shader);
                settings.dynamicRoots.Remove(material);
                settings.dynamicRoots.Remove(variants);
                settings.fallbacks.Remove(rule);
            }
        }

        [Test]
        public void RegisteredEmptyLightModeAndUntaggedPassHaveDifferentPassTypes()
        {
            const string group = "#pragma multi_compile _ SHARED";
            var shader = Import("EmptyMode", Pass(group + "\n#pragma require geometry : SHARED") +
                Pass(group, tags: "Tags { \"LightMode\"=\"\" }"));
            using var compiler = new WebCompiler(false);
            string Check(PassType pass) => compiler.Check(shader, new[] { "SHARED" }, featureDraw: true, collectionPass: pass);
            Assert.IsNull(Check(PassType.ScriptableRenderPipeline));
            StringAssert.Contains("geometry", Check(PassType.Normal));
        }

        [Test]
        public void RegisteredCustomPassSkipsSiblingWithoutTheKeyword()
        {
            var shader = Import("CustomPasses", Pass("#pragma multi_compile _ SAFE", tags: "Tags { \"LightMode\"=\"CustomA\" }") +
                Pass("#pragma multi_compile _ EXPENSIVE\n#pragma require geometry", tags: "Tags { \"LightMode\"=\"CustomB\" }"));
            var variants = new ShaderVariantCollection();
            Assert.IsTrue(variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.ScriptableRenderPipeline, "SAFE")));
            AssetDatabase.CreateAsset(variants, dir + "/Custom.shadervariants");
            var roots = BridgeSettings.instance.dynamicRoots;
            try
            {
                roots.Add(variants);
                var audit = Audit.Run(Array.Empty<string>(), false, false, writeReport: false);
                AssertCollectionPasses(audit, shader);
                Assert.IsTrue(variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.ScriptableRenderPipeline, "EXPENSIVE")));
                StringAssert.Contains("EXPENSIVE", string.Join("\n", Audit.Run(Array.Empty<string>(), false, false, writeReport: false).errors));
            }
            finally { roots.Remove(variants); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RegisteredFallbackRimOnlyAffectsItsForwardPass(bool requireRim)
        {
            const string forward = "Tags { \"LightMode\"=\"ForwardBase\" }";
            const string shadow = "Tags { \"LightMode\"=\"ShadowCaster\" }";
            var source = Import("RimSource", Pass(tags: forward) + Pass(tags: shadow));
            var target = Import("RimTarget", Pass("#pragma multi_compile _ RIM", tags: forward) +
                Pass(requireRim ? "#pragma multi_compile _ RIM" : "", tags: shadow));
            var uses = new ProgramUses();
            foreach (var pass in new[] { PassType.ForwardBase, PassType.ShadowCaster })
                uses.Register(new RuntimeVariant { pass = pass, keywords = Array.Empty<string>() });
            var maps = new List<KeywordMap> { new KeywordMap { operation = KeywordMap.Operation.Enable, to = "RIM" } };
            using var compiler = new WebCompiler(false);
            var rows = Audit.ReplacementVariants(compiler, source, target, uses, new[] { "RIM" }, maps, false);
            Assert.AreEqual(2, rows.Length);
            CollectionAssert.AreEqual(new[] { "RIM" }, rows.Single(v => v.pass == PassType.ForwardBase).keywords);
            CollectionAssert.AreEqual(requireRim ? new[] { "RIM" } : Array.Empty<string>(), rows.Single(v => v.pass == PassType.ShadowCaster).keywords);
        }

        [Test]
        public void RegisteredFallbackProjectsMaterialKeywordsForSiblingPasses()
        {
            const string tag = "Tags { \"LightMode\"=\"UniversalForward\" }";
            var source = Import("SiblingSource", Pass(tags: tag));
            var target = Import("SiblingTarget", Pass("#pragma multi_compile _ RIM", tags: tag) + Pass("#pragma multi_compile _ DETAIL", tags: tag));
            var uses = new ProgramUses();
            uses.Register(new RuntimeVariant { pass = PassType.ScriptableRenderPipeline, keywords = Array.Empty<string>() });
            using var compiler = new WebCompiler(false);
            var rows = Audit.ReplacementVariants(compiler, source, target, uses, new[] { "RIM", "DETAIL" }, null, false);
            CollectionAssert.AreEquivalent(new[] { "RIM", "DETAIL" }, rows.Select(v => string.Join(" ", v.keywords)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RegisteredShadowKeywordMustExistOnTheFallbackShadowPass(bool rename)
        {
            const string shadow = "Tags { \"LightMode\"=\"ShadowCaster\" }";
            var source = Import("KeySource", Pass("#pragma multi_compile _ OLD", tags: shadow));
            var target = Import("KeyTarget", Pass("#pragma multi_compile _ " + (rename ? "RIM" : "OLD")) + Pass(tags: shadow));
            var uses = new ProgramUses();
            uses.Register(new RuntimeVariant { pass = PassType.ShadowCaster, keywords = new[] { "OLD" } });
            var maps = rename ? new List<KeywordMap> { new KeywordMap { from = "OLD", to = "RIM" } } : null;
            using var compiler = new WebCompiler(false);
            var error = Assert.Throws<ArgumentException>(() => Audit.ReplacementVariants(compiler, source, target, uses, Array.Empty<string>(), maps, false));
            StringAssert.Contains("ShadowCaster", error.Message);
            StringAssert.Contains("OLD", error.Message);
        }

        [Test]
        public void RegisteredFallbackUsesTheShadowSubshaderThatCompiles()
        {
            const string shadow = "Tags { \"LightMode\"=\"ShadowCaster\" }";
            var source = Import("ShadowSource", Pass(tags: shadow));
            var target = Import("ShadowTarget", Pass("#pragma multi_compile _ RIM\n#pragma require geometry : RIM", tags: shadow) +
                "}\nSubShader { Tags { \"Queue\"=\"Transparent\" }\n" + Pass(tags: shadow));
            var uses = new ProgramUses();
            uses.Register(new RuntimeVariant { pass = PassType.ShadowCaster, keywords = Array.Empty<string>() });
            using var compiler = new WebCompiler(false);
            var draws = new List<RuntimeVariant>();
            var rows = Audit.ReplacementVariants(compiler, source, target, uses, new[] { "RIM" }, null, false, draws);
            Assert.IsEmpty(rows.Single().keywords);
            var draw = draws.Single();
            Assert.IsNull(compiler.CheckQueue(target, draw.keywords, out int queue, featureDraw: true, collectionPass: draw.pass, materialKeys: draw.materialKeys));
            Assert.AreEqual((int)RenderQueue.Transparent, queue);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RuntimeVariantsFollowFallbackKeywordsAndMaterialState(bool detail)
        {
            var source = Import("Before", Pass("#pragma shader_feature_local _ GAME_RED"));
            var target = Import("After", Pass("#pragma shader_feature_local _ WEB_RED\n#pragma shader_feature_local _ DETAIL"));
            var uses = new ProgramUses();
            foreach (var keys in new[] { new[] { "GAME_RED" }, new[] { "GAME_RED" }, Array.Empty<string>() })
                uses.Register(new RuntimeVariant { pass = PassType.Normal, keywords = keys });
            var maps = new List<KeywordMap> { new KeywordMap { from = "GAME_RED", to = "WEB_RED" } };
            using var compiler = new WebCompiler(false);
            var rows = Audit.ReplacementVariants(compiler, source, target, uses, detail ? new[] { "DETAIL" } : Array.Empty<string>(), maps, false);
            Assert.AreEqual(2, rows.Length);
            Assert.IsTrue(rows.All(r => r.pass == PassType.Normal && r.keywords.Contains("DETAIL") == detail));
            Assert.AreEqual(1, rows.Count(r => r.keywords.Contains("WEB_RED")));
            Assert.IsFalse(rows.Any(r => r.keywords.Contains("GAME_RED")));
        }

        [TestCase(PassType.Normal, "MISSING_KEYWORD")]
        [TestCase(PassType.ShadowCaster, "")]
        public void RuntimeVariantReportsAnIncompatibleFallback(PassType pass, string keyword)
        {
            var source = Import("Before", Pass());
            var target = Import("After", Pass());
            var uses = new ProgramUses();
            uses.Register(new RuntimeVariant { pass = pass, keywords = keyword.Length == 0 ? Array.Empty<string>() : new[] { keyword } });
            using var compiler = new WebCompiler(false);
            var error = Assert.Throws<ArgumentException>(() => Audit.ReplacementVariants(compiler, source, target, uses, Array.Empty<string>(), null, false));
            StringAssert.Contains(source.name, error.Message);
            StringAssert.Contains(target.name, error.Message);
            StringAssert.Contains(pass.ToString(), error.Message);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DuplicateUsePassChecksTheSelectedDonorKeywords(bool expensiveFirst)
        {
            string Group(string key, bool expensive) => Pass("#pragma multi_compile _ " + key +
                (expensive ? "\n#pragma target 4.5 " + key : ""));
            Import("Donor", Group("FIRST", expensiveFirst) + Group("LAST", !expensiveFirst));
            var consumer = Import("Linked", "UsePass \"" + Prefix + "Donor/COLOR\"\n");
            using var compiler = new WebCompiler(false);
            var keys = new[] { expensiveFirst ? "FIRST" : "LAST" };
            Assert.IsNull(compiler.Check(consumer, new[] { expensiveFirst ? "LAST" : "FIRST" }));
            int slots = ShaderUtil.GetShaderData(consumer).GetSerializedSubshader(0).PassCount;
            if (slots == 2)
            {
                Assert.IsNull(compiler.Check(consumer, keys, expensiveFirst ? 1 : 0));
                StringAssert.Contains("higher shader target", compiler.Check(consumer, keys, expensiveFirst ? 0 : 1));
            }
            string issue = compiler.Check(consumer, keys);
            if (slots == 1 && expensiveFirst) Assert.IsNull(issue);
            else
            {
                Assert.IsNotNull(issue, "The selected COLOR pass requires a higher target for " + keys[0]);
                StringAssert.Contains("higher shader target", issue);
            }
        }

        [TestCase("geometry")]
        [TestCase("tessellation")]
        public void HardwareOnlyPassUsesAuthoredRasterFallback(string stage)
        {
            var raster = Import("Raster", Pass());
            string pragmas = stage == "geometry" ? "#pragma geometry G" : "#pragma hull H\n#pragma domain D";
            string functions = stage == "geometry" ? Raster +
                "[maxvertexcount(3)] void G(triangle float4 v[3] : SV_POSITION, inout TriangleStream<float4> s) " +
                "{ s.Append(v[0]); s.Append(v[1]); s.Append(v[2]); }\n" :
                "struct P { float4 pos : INTERNALTESSPOS; }; struct T { float e[3] : SV_TessFactor; float i : SV_InsideTessFactor; };\n" +
                "P V(float4 p : POSITION) { P v; v.pos=p; return v; }\n" +
                "T Factors(InputPatch<P,3> p) { T t; t.e[0]=t.e[1]=t.e[2]=t.i=1; return t; }\n" +
                "[domain(\"tri\")][partitioning(\"integer\")][outputtopology(\"triangle_cw\")][outputcontrolpoints(3)][patchconstantfunc(\"Factors\")]\n" +
                "P H(InputPatch<P,3> p, uint i : SV_OutputControlPointID) { return p[i]; }\n" +
                "[domain(\"tri\")] float4 D(T t, const OutputPatch<P,3> p, float3 b : SV_DomainLocation) : SV_POSITION " +
                "{ return p[0].pos*b.x+p[1].pos*b.y+p[2].pos*b.z; }\nfloat4 F() : SV_Target { return 1; }\n";
            var shader = Import("Hardware", Pass(pragmas, functions), "\"" + raster.name + "\"");
            var selected = new HashSet<string>();
            using var compiler = new WebCompiler(false);
            Assert.IsNull(compiler.Check(shader, Array.Empty<string>(), selectedFallbacks: selected));
            CollectionAssert.Contains(selected, raster.name);
        }

        [Test]
        public void RasterCompilerErrorSurvivesAuthoredFallback()
        {
            var raster = Import("Raster", Pass());
            var broken = Import("Broken", Pass("", "#if defined(SHADER_API_GLES3)\n#error REVIEW_RASTER_ERROR\n#endif\n" + Raster),
                "\"" + raster.name + "\"");
            var selected = new HashSet<string>();
            using var compiler = new WebCompiler(false);
            StringAssert.Contains("REVIEW_RASTER_ERROR", compiler.Check(broken, Array.Empty<string>(), selectedFallbacks: selected));
            Assert.IsEmpty(selected);
        }

#if FIELDWORK_TEST_URP
        [TestCase(false)]
        [TestCase(true)]
        public void RegisteredSoftParticlesCheckDepthForTheAvailableDrawContext(bool withMaterial)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var material = new Material(shader) { renderQueue = 3000 };
            AssetDatabase.CreateAsset(material, dir + "/Soft.mat");
            var variants = new ShaderVariantCollection();
            Assert.IsTrue(variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.Normal, "_SOFTPARTICLES_ON", "_SURFACE_TYPE_TRANSPARENT")));
            AssetDatabase.CreateAsset(variants, dir + "/Soft.shadervariants");
            var pipeline = Pipeline(ScriptableObject.CreateInstance("BridgeShaderConsumer"));
            using var data = new SerializedObject(pipeline);
            var depth = data.FindProperty("m_RequireDepthTexture");
            depth.boolValue = false;
            data.ApplyModifiedPropertiesWithoutUndo();
            var previous = GraphicsSettings.defaultRenderPipeline;
            var roots = BridgeSettings.instance.dynamicRoots;
            try
            {
                GraphicsSettings.defaultRenderPipeline = pipeline;
                if (withMaterial) roots.Add(material);
                Audit Check() => Audit.Run(Array.Empty<string>(), true, false, writeReport: false);
                bool Missing(Audit audit) => audit.graphIssues.Any(i => i.graph == shader && i.material == (withMaterial ? material : null) &&
                    i.pipeline == pipeline && i.texture == GraphResources.Depth && i.blocking);
                Assert.IsFalse(Missing(Check()));
                roots.Add(variants);
                var run = Check();
                Assert.AreEqual(withMaterial, Missing(run), run.Text);
                if (!withMaterial) Assert.IsTrue(run.notes.Any(n => n.Contains("Soft.shadervariants") && n.Contains("_CameraDepthTexture")), run.Text);
                depth.boolValue = true;
                data.ApplyModifiedPropertiesWithoutUndo();
                Assert.IsFalse(Missing(Check()));
            }
            finally
            {
                roots.Remove(material);
                roots.Remove(variants);
                GraphicsSettings.defaultRenderPipeline = previous;
            }
        }

        [Test]
        public void RuntimeSoftParticlesRequireDepthOnTheReplacement()
        {
            var source = Import("RuntimeCameraSource", Pass("#pragma only_renderers d3d11\n#pragma shader_feature_local _ _SOFTPARTICLES_ON\n#pragma shader_feature_local_fragment _ _SURFACE_TYPE_TRANSPARENT"));
            var material = new Material(source) { renderQueue = 3000 };
            AssetDatabase.CreateAsset(material, dir + "/Particles.mat");
            var variants = new ShaderVariantCollection();
            variants.Add(new ShaderVariantCollection.ShaderVariant(source, PassType.Normal, "_SOFTPARTICLES_ON", "_SURFACE_TYPE_TRANSPARENT"));
            AssetDatabase.CreateAsset(variants, dir + "/Runtime.shadervariants");
            var pipeline = Pipeline(ScriptableObject.CreateInstance("BridgeShaderConsumer"));
            using var data = new SerializedObject(pipeline);
            var depth = data.FindProperty("m_RequireDepthTexture");
            depth.boolValue = false;
            data.ApplyModifiedPropertiesWithoutUndo();
            var previous = GraphicsSettings.defaultRenderPipeline;
            var settings = BridgeSettings.instance;
            var rule = new FallbackRule { material = material, fallback = Shader.Find("Universal Render Pipeline/Particles/Unlit") };
            try
            {
                GraphicsSettings.defaultRenderPipeline = pipeline;
                settings.dynamicRoots.Add(material);
                settings.fallbacks.Add(rule);
                Audit Check() => Audit.Run(Array.Empty<string>(), true, false, writeReport: false);
                var initial = Check();
                Assert.IsTrue(initial.recipe.entries.Any(e => e.material.Key == AssetKey.Of(material).Key), initial.Text);
                Assert.IsFalse(initial.graphIssues.Any(i => i.material == material && i.blocking));
                settings.dynamicRoots.Add(variants);
                var runtime = Check();
                Assert.IsTrue(runtime.graphIssues.Any(i => i.material == material && i.pipeline == pipeline && i.texture == GraphResources.Depth && i.blocking), runtime.Text);
                depth.boolValue = true;
                data.ApplyModifiedPropertiesWithoutUndo();
                Assert.IsFalse(Check().graphIssues.Any(i => i.material == material && i.pipeline == pipeline && i.texture == GraphResources.Depth && i.blocking));
            }
            finally
            {
                settings.dynamicRoots.Remove(material);
                settings.dynamicRoots.Remove(variants);
                settings.fallbacks.Remove(rule);
                GraphicsSettings.defaultRenderPipeline = previous;
            }
        }

        RenderPipelineAsset Pipeline(ScriptableObject feature)
        {
            var renderer = ScriptableObject.CreateInstance("UniversalRendererData");
            AssetDatabase.CreateAsset(renderer, dir + "/Renderer.asset");
            AssetDatabase.AddObjectToAsset(feature, renderer);
            using var data = new SerializedObject(renderer);
            var list = data.FindProperty("m_RendererFeatures");
            list.arraySize = 1;
            list.GetArrayElementAtIndex(0).objectReferenceValue = feature;
            data.ApplyModifiedPropertiesWithoutUndo();
            var type = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime", true);
            var pipeline = (RenderPipelineAsset)type.GetMethod("Create", new[] { renderer.GetType().BaseType }).Invoke(null, new object[] { renderer });
            AssetDatabase.CreateAsset(pipeline, dir + "/Pipeline.asset");
            AssetDatabase.SaveAssets();
            return pipeline;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ActiveCustomFeatureProtectsOriginalShaderWhenMaterialIsReplaced(bool builtIn)
        {
            var shader = builtIn ? Shader.Find("Unlit/Color") : Import("Feature", Pass("#pragma multi_compile _ FEATURE_TINT", tags: "Tags { \"LightMode\"=\"CustomBlit\" }"));
            var fallback = Import("Fallback", Pass());
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, dir + "/Replaced.mat");
            var feature = ScriptableObject.CreateInstance("BridgeShaderConsumer");
            var pipeline = Pipeline(feature);
            using var data = new SerializedObject(feature);
            var renderer = AssetDatabase.LoadAssetAtPath<ScriptableObject>(dir + "/Renderer.asset");
            var dormant = ScriptableObject.CreateInstance("BridgeShaderConsumer");
            AssetDatabase.AddObjectToAsset(dormant, renderer);
            var unused = Import("Dormant", Pass());
            using var disabled = new SerializedObject(dormant);
            disabled.FindProperty("m_Active").boolValue = false;
            disabled.FindProperty("effect").objectReferenceValue = unused;
            disabled.ApplyModifiedPropertiesWithoutUndo();
            using var rendererData = new SerializedObject(renderer);
            var siblings = rendererData.FindProperty("m_RendererFeatures");
            siblings.arraySize = 2;
            siblings.GetArrayElementAtIndex(1).objectReferenceValue = dormant;
            rendererData.ApplyModifiedPropertiesWithoutUndo();
            data.FindProperty("effect").objectReferenceValue = shader;
            data.FindProperty("owner").objectReferenceValue = renderer;
            data.ApplyModifiedPropertiesWithoutUndo();
            var settings = BridgeSettings.instance;
            var rule = new FallbackRule { material = material, fallback = fallback, alwaysUseOnWeb = true };
            var previous = GraphicsSettings.defaultRenderPipeline;
            try
            {
                GraphicsSettings.defaultRenderPipeline = pipeline;
                settings.dynamicRoots.Add(material);
                settings.fallbacks.Add(rule);
                foreach (bool active in new[] { false, true })
                {
                    data.FindProperty("m_Active").boolValue = active;
                    data.ApplyModifiedPropertiesWithoutUndo();
                    var run = Audit.Run(Array.Empty<string>(), true, false);
                    var uses = run.programs[shader];
                    Assert.IsNotEmpty(uses.replaced, run.Text);
                    Assert.IsEmpty(run.errors, run.Text);
                    Assert.AreEqual(active, uses.preserveOriginals, run.Text);
                    Assert.IsFalse(run.programs.ContainsKey(unused), run.Text);
                }
            }
            finally
            {
                settings.dynamicRoots.Remove(material);
                settings.fallbacks.Remove(rule);
                GraphicsSettings.defaultRenderPipeline = previous;
            }
        }

        [TestCase("Resources")]
        [TestCase("Preloaded")]
        [TestCase("Dynamic")]
        [TestCase("Renderer")]
        [TestCase("Scene")]
        [TestCase("OverriddenPrefab")]
        public void ExplicitFeaturePassRespectsMaterialDrawContext(string source)
        {
            var shader = Import("Fullscreen", Pass(tags: "Tags { \"LightMode\"=\"CustomFullscreen\" }"));
            var material = new Material(shader);
            string folder = source == "Resources" ? dir + "/Resources" : dir;
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            AssetDatabase.CreateAsset(material, folder + "/Effect.mat");
            var feature = ScriptableObject.CreateInstance("FullScreenPassRendererFeature");
            var pipeline = Pipeline(feature);
            using var data = new SerializedObject(feature);
            data.FindProperty("passMaterial").objectReferenceValue = material;
            data.FindProperty("passIndex").intValue = 0;
            data.ApplyModifiedPropertiesWithoutUndo();
            var preloaded = PlayerSettings.GetPreloadedAssets();
            var settings = BridgeSettings.instance;
            var previous = GraphicsSettings.defaultRenderPipeline;
            UnityEngine.Object dynamicRoot = material;
            var scenes = Array.Empty<string>();
            try
            {
                GraphicsSettings.defaultRenderPipeline = pipeline;
                if (source == "Preloaded") PlayerSettings.SetPreloadedAssets(preloaded.Append(material).ToArray());
                if (source == "Renderer")
                {
                    var mesh = new GameObject("Mesh", typeof(MeshRenderer));
                    try
                    {
                        mesh.GetComponent<Renderer>().sharedMaterial = material;
                        dynamicRoot = PrefabUtility.SaveAsPrefabAsset(mesh, dir + "/Mesh.prefab");
                    }
                    finally { UnityEngine.Object.DestroyImmediate(mesh); }
                }
                if (source == "Scene")
                {
                    string package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(WebBuild).Assembly).resolvedPath;
                    string template = File.ReadAllText(Path.Combine(package, "Samples~/Color Cards/ColorCards.unity"));
                    string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(material));
                    scenes = new[] { dir + "/Renderer.unity" };
                    File.WriteAllText(scenes[0], System.Text.RegularExpressions.Regex.Replace(template,
                        @"(fileID: 2100000, guid: )[a-f0-9]{32}", m => m.Groups[1].Value + guid));
                    AssetDatabase.ImportAsset(scenes[0], ImportAssetOptions.ForceSynchronousImport);
                }
                if (source == "OverriddenPrefab")
                {
                    var mesh = new GameObject("Template", typeof(MeshRenderer));
                    GameObject prefab;
                    try
                    {
                        mesh.GetComponent<MeshRenderer>().sharedMaterial = material;
                        prefab = PrefabUtility.SaveAsPrefabAsset(mesh, dir + "/Template.prefab");
                    }
                    finally { UnityEngine.Object.DestroyImmediate(mesh); }
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(prefab.GetComponent<MeshRenderer>(), out string id, out long rendererId);
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(prefab.transform, out _, out long transformId);
                    scenes = new[] { dir + "/Override.unity" };
                    File.WriteAllText(scenes[0], "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!1001 &1001\nPrefabInstance:\n" +
                        "  serializedVersion: 2\n  m_Modification:\n    serializedVersion: 3\n    m_TransformParent: {fileID: 0}\n" +
                        "    m_Modifications:\n    - target: {fileID: " + rendererId + ", guid: " + id + ", type: 3}\n" +
                        "      propertyPath: m_Materials.Array.data[0]\n      value: \n      objectReference: {fileID: 0}\n" +
                        "  m_SourcePrefab: {fileID: 100100000, guid: " + id + ", type: 3}\n--- !u!4 &1002 stripped\nTransform:\n" +
                        "  m_CorrespondingSourceObject: {fileID: " + transformId + ", guid: " + id + ", type: 3}\n" +
                        "  m_PrefabInstance: {fileID: 1001}\n  m_PrefabAsset: {fileID: 0}\n" +
                        "--- !u!1660057539 &9223372036854775807\nSceneRoots:\n  m_ObjectHideFlags: 0\n  m_Roots:\n  - {fileID: 1002}\n");
                    AssetDatabase.ImportAsset(scenes[0], ImportAssetOptions.ForceSynchronousImport);
                    var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(scenes[0]);
                    try { Assert.IsNull(scene.GetRootGameObjects().Single().GetComponent<MeshRenderer>().sharedMaterial); }
                    finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
                }
                if (source == "Dynamic" || source == "Renderer") settings.dynamicRoots.Add(dynamicRoot);
                var inv = Inventory.Collect(scenes, false);
                CollectionAssert.Contains(inv.featurePasses[material], 0);
                var audit = Audit.Run(scenes, false, false);
                bool ordinaryDraw = source == "Renderer" || source == "Scene";
                Assert.AreEqual(ordinaryDraw, audit.unresolved.Contains(material), audit.Text);
                if (ordinaryDraw) StringAssert.Contains("no color pass", audit.Text);
            }
            finally
            {
                settings.dynamicRoots.Remove(dynamicRoot);
                if (source == "Preloaded") PlayerSettings.SetPreloadedAssets(preloaded);
                GraphicsSettings.defaultRenderPipeline = previous;
            }
        }
#endif
    }
}
