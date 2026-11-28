using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Fieldwork.WebShaderBridge.Editor;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Tests
{
    public class UsabilityTests
    {
        const string Journal = "Library/WebShaderBridge/last-fix.json";
        const string Pending = "Library/WebShaderBridge/fix-in-progress.json";
        string directory;
        string previousJournal;

        [SetUp]
        public void SetUp()
        {
            directory = "Assets/WebBridgeTest-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(directory);
            AssetDatabase.Refresh();
            previousJournal = File.Exists(Journal) ? File.ReadAllText(Journal) : null;
        }

        [TearDown]
        public void TearDown()
        {
            if (previousJournal != null) Recipe.Write(Journal, previousJournal);
            else if (File.Exists(Journal)) File.Delete(Journal);
            AssetDatabase.DeleteAsset(directory);
        }

        [Test]
        public void ImportingAnEditedShaderInvalidatesTheWindow()
        {
            var window = ScriptableObject.CreateInstance<BridgeWindow>();
            try
            {
                string path = directory + "/Readiness.shader";
                File.WriteAllText(path, "Shader \"Hidden/WebReadiness\" { SubShader { Pass {} } }");
                AssetDatabase.ImportAsset(path);
                window.Run(true, new Audit());
                window.MarkPrepared();
                Assert.IsTrue(window.MaterialsPrepared);
                File.AppendAllText(path, "\n// Material input changed.\n");
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                Assert.IsFalse(window.MaterialsPrepared);
            }
            finally { Object.DestroyImmediate(window); }
        }

        [Test]
        public void EmptyBuildSceneListKeepsBuildAndRunDisabled()
        {
            var saved = EditorBuildSettings.scenes;
            if (UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile()) Assert.Ignore("Uses the shared scene list.");
            var window = ScriptableObject.CreateInstance<BridgeWindow>();
            try
            {
                EditorBuildSettings.scenes = Array.Empty<EditorBuildSettingsScene>();
                window.Run(true, new Audit());
                window.MarkPrepared();
                Assert.IsTrue(window.MaterialsPrepared);
                Assert.IsFalse(window.ReadyToBuild);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
                EditorBuildSettings.scenes = saved;
            }
        }

        [Test]
        public void OpeningAnOverrideKeepsTheSharedFallback()
        {
            var source = Shader.Find("Unlit/Color");
            var material = new Material(source);
            var shared = new FallbackRule { shader = source, fallback = Shader.Find("Unlit/Texture") };
            var settings = BridgeSettings.instance;
            var window = ScriptableObject.CreateInstance<BridgeWindow>();
            settings.fallbacks.Add(shared);
            try
            {
                int count = settings.fallbacks.Count;
                window.OpenRule(null, material);
                Assert.AreEqual(count, settings.fallbacks.Count);
                Assert.IsFalse(settings.fallbacks.Exists(rule => rule != null && rule.material == material));
            }
            finally
            {
                settings.fallbacks.Remove(shared);
                UnityEngine.Object.DestroyImmediate(window);
                UnityEngine.Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void BlockedWebCopyIsCountedOnce()
        {
            var audit = new Audit();
            var shader = Shader.Find("Unlit/Color");
            var blocked = new Material(shader);
            var original = new Material(shader);
            AssetDatabase.CreateAsset(blocked, directory + "/Blocked.mat");
            AssetDatabase.CreateAsset(original, directory + "/Original.mat");
            audit.buildMaterials.UnionWith(new[] {blocked, original});
            audit.unresolved.Add(blocked);
            var entry = new Entry { material = AssetKey.Of(blocked), shader = AssetKey.Of(shader) };
            audit.recipe.entries.Add(entry);
            Assert.AreEqual((1, 0, 1), WebPreparation.Counts(audit, audit.recipe.entries));
        }

        [Test]
        public void UnreadableRulePackExplainsTheFileType()
        {
            var error = Assert.Throws<InvalidDataException>(() => RulePacks.Read("{malformed"));
            StringAssert.Contains("rule pack", error.Message);
        }

        [Test]
        public void LongInstallPathRequiresAMissingFile()
        {
            string root = @"C:\Unity";
            Assert.IsNull(BridgeWindow.LongPathNote(root, "6000.5.11f1", _ => false));
            root += new string('a', 240);
            Assert.IsNull(BridgeWindow.LongPathNote(root, "6000.5.11f1", _ => true));
            StringAssert.Contains("SRP Core", BridgeWindow.LongPathNote(root, "6000.5.11f1", _ => false));
        }

        [Test]
        public void LightingUsesSettingsFromTheClosedBuildScene()
        {
            string path = directory + "/Light.unity";
            var settings = new LightingSettings { realtimeGI = true, bakedGI = true, directionalityMode = LightmapsMode.CombinedDirectional };
            AssetDatabase.CreateAsset(settings, directory + "/Lighting.asset");
            Assert.IsTrue(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(settings, out string guid, out long id));
            string package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(WebBuild).Assembly).resolvedPath;
            var sample = File.ReadAllText(Path.Combine(package, "Samples~/Color Cards/ColorCards.unity"));
            File.WriteAllText(path, sample);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var unbaked = new Inventory();
            unbaked.CollectSceneCameras(path, true);
            Assert.IsFalse(unbaked.lighting.Any(n => n.Contains("Directional lightmaps")), "Unity's default lighting resource is not a bake.");
            File.WriteAllText(path, sample.Replace("m_LightingSettings: {fileID: 0}",
                "m_LightingSettings: {fileID: " + id + ", guid: " + guid + ", type: 2}"));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var inventory = new Inventory();
            inventory.CollectSceneCameras(path, true);
            Assert.IsTrue(inventory.lighting.Any(n => n.Contains(path) && n.Contains("Realtime GI")));
            Assert.IsTrue(inventory.lighting.Any(n => n.Contains(path) && n.Contains("Directional lightmaps")));
            Assert.IsFalse(UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path).isLoaded);
        }

        [Test]
        public void ReportIncludesDiagnosticsAndRedactsProjectPaths()
        {
            var audit = new Audit();
            audit.errors.Add(Path.Combine(Directory.GetCurrentDirectory(), "Assets", "Bad.mat") + " pass 2");
            audit.qualityFindings.Add(new UrpFinding { title = "Decals", reason = "Use Screen Space" });
            string report = BridgeWindow.ProblemReport(audit, "Project");
            StringAssert.Contains("Bad.mat", report);
            StringAssert.Contains("pass 2", report);
            StringAssert.Contains("Use Screen Space", report);
            StringAssert.DoesNotContain(Directory.GetCurrentDirectory(), report);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FixAllSavesOnlySafeEntriesAndPreservesTheLastRevert(bool deletedApproval)
        {
            var audit = new Audit();
            string path = directory + "/Desktop.shader";
            File.WriteAllText(path, "Shader \"Hidden/WebFixAllTest\" { SubShader { Pass { CGPROGRAM\n" +
                "#pragma only_renderers d3d11\n#pragma vertex vert_img\n#pragma fragment frag\n#include \"UnityCG.cginc\"\n" +
                "float4 frag(v2f_img i):SV_Target{return 1;}\nENDCG\n} } }");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var source = AssetDatabase.LoadAssetAtPath<Shader>(path);
            var safe = new Material(source);
            var manual = new Material(source);
            AssetDatabase.CreateAsset(safe, directory + "/Safe.mat");
            AssetDatabase.CreateAsset(manual, directory + "/Manual.mat");
            audit.errors.Add("An unrelated material needs review.");
            audit.rendererOnly.Add(source);
            audit.recipe.entries.Add(new Entry { material = AssetKey.Of(safe), shader = AssetKey.Of(source), convert = true,
                properties = new System.Collections.Generic.List<PropertyMap>() });
            audit.recipe.entries.Add(new Entry { material = AssetKey.Of(manual), shader = AssetKey.Of(Shader.Find("Unlit/Color")),
                properties = new System.Collections.Generic.List<PropertyMap>() });
            string original = File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : "";
            string before = original;
            try
            {
                if (deletedApproval)
                {
                    var removed = new Material(source);
                    string removedPath = directory + "/Deleted.mat";
                    AssetDatabase.CreateAsset(removed, removedPath);
                    var old = original.Length == 0 ? new Recipe() : JsonUtility.FromJson<Recipe>(original);
                    old.entries.Add(new Entry { material = AssetKey.Of(removed), shader = AssetKey.Of(source), convert = true,
                        properties = new System.Collections.Generic.List<PropertyMap>() });
                    WebBuild.WritePlan(old);
                    before = File.ReadAllText(Recipe.PathName);
                    Assert.IsTrue(AssetDatabase.DeleteAsset(removedPath));
                }
                bool asked = false;
                Assert.Throws<OperationCanceledException>(() => WebFixes.Apply(() => audit, out _, confirm: summary =>
                {
                    asked = true;
                    StringAssert.Contains("Material plan changes:", summary);
                    return false;
                }));
                Assert.IsTrue(asked);
                Assert.AreEqual(before, File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : "");
                Assert.AreEqual(previousJournal, File.Exists(Journal) ? File.ReadAllText(Journal) : null);
                WebFixes.Apply(() => audit, out _);
                string saved = File.ReadAllText(Recipe.PathName);
                var entries = JsonUtility.FromJson<Recipe>(saved).entries;
                Assert.IsTrue(entries.Any(e => e.material.Key == AssetKey.Of(safe).Key));
                Assert.IsFalse(entries.Any(e => e.material.Key == AssetKey.Of(manual).Key));
                WebFixes.Apply(() => audit, out _);
                File.AppendAllText(Recipe.PathName, "\n");
                Assert.Throws<InvalidOperationException>(WebFixes.Revert);
                Recipe.Write(Recipe.PathName, saved);
                WebFixes.Revert();
                Assert.AreEqual(before, File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : "");
                Assert.AreSame(source, safe.shader);
            }
            finally { WebBuild.RestorePlan(original); }
        }

        static string SavedPlan() => File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : "";

        Entry Replacement(string name)
        {
            var material = new Material(Shader.Find("Unlit/Color"));
            AssetDatabase.CreateAsset(material, directory + "/" + name + ".mat");
            return new Entry { material = AssetKey.Of(material), shader = AssetKey.Of(Shader.Find("Sprites/Default")), properties = new List<PropertyMap>() };
        }

        [TestCase("completed")]
        [TestCase("failed")]
        [TestCase("interrupted")]
        public void FinalApprovalPreservesPreparationRevert(string outcome)
        {
            if (File.Exists(Pending)) Assert.Ignore("Use a test project with no interrupted preparation.");
            string original = SavedPlan();
            string preparation = Guid.NewGuid().ToString("N");
            var audit = new Audit();
            var first = Replacement("Prepared");
            audit.recipe.entries.Add(first);
            audit.errors.Add("Another material still needs work.");
            try
            {
                WebFixes.Apply(() => audit, out _, new Dictionary<Material, string> { { first.material.Load<Material>(), JsonUtility.ToJson(first) } },
                    preparationId: preparation);
                string prepared = SavedPlan();
                string previous = File.ReadAllText(Journal);
                var approved = JsonUtility.FromJson<Recipe>(prepared);
                approved.entries.Add(Replacement("Approved"));
                if (outcome == "completed")
                {
                    WebFixes.ApplyReviewed(approved, () => WebBuild.WritePlan(approved), WebFixes.PlanIdentity(), preparation);
                    Assert.AreEqual(approved.Json(), SavedPlan());
                }
                else
                {
                    string checkpoint = null;
                    Assert.Throws<IOException>(() => WebFixes.ApplyReviewed(approved, () =>
                    {
                        checkpoint = File.ReadAllText(Pending);
                        WebBuild.WritePlan(approved);
                        throw new IOException("Approval failed before committing its recovery record.");
                    }, WebFixes.PlanIdentity(), preparation));
                    Assert.AreEqual(prepared, SavedPlan());
                    Assert.AreEqual(previous, File.ReadAllText(Journal));
                    if (outcome == "interrupted")
                    {
                        WebBuild.WritePlan(approved);
                        Recipe.Write(Pending, checkpoint);
                        WebFixes.Revert();
                        Assert.AreEqual(prepared, SavedPlan());
                        Assert.AreEqual(previous, File.ReadAllText(Journal));
                    }
                }
                Assert.IsFalse(File.Exists(Pending));
                WebFixes.Revert();
                Assert.AreEqual(original, SavedPlan());
            }
            finally
            {
                if (File.Exists(Pending)) File.Delete(Pending);
                WebBuild.RestorePlan(original);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NewPreparationApprovalProtectsThePreviousPlan(bool editedAfterReview)
        {
            string original = SavedPlan();
            var prior = new Audit();
            var first = Replacement("EarlierApproval");
            prior.recipe.entries.Add(first);
            prior.errors.Add("Keep other previously approved materials.");
            try
            {
                var approval = new Dictionary<Material, string> { { first.material.Load<Material>(), JsonUtility.ToJson(first) } };
                WebFixes.Apply(() => prior, out _, approval, preparationId: "previous-preparation");
                string previousPlan = SavedPlan();
                string journal = File.ReadAllText(Journal);
                var later = new Audit();
                later.recipe.entries.Add(first);
                later.recipe.entries.Add(Replacement("LaterApproval"));
                WebFixes.Apply(() => later, out _, preparationId: "new-approval-only-preparation");
                Assert.AreEqual(journal, File.ReadAllText(Journal));
                Assert.AreEqual(previousPlan, SavedPlan());
                var reviewed = WebFixes.PlanIdentity();
                var recipe = JsonUtility.FromJson<Recipe>(previousPlan);
                recipe.entries.Add(later.recipe.entries[1]);
                if (editedAfterReview)
                {
                    File.AppendAllText(Recipe.PathName, "\n");
                    var error = Assert.Throws<InvalidOperationException>(() => WebFixes.ApplyReviewed(recipe,
                        () => Assert.Fail("The stale approval wrote a plan."), reviewed, "new-approval-only-preparation"));
                    StringAssert.Contains("changed since the review", error.Message);
                    Assert.AreEqual(previousPlan + "\n", SavedPlan());
                    Assert.AreEqual(journal, File.ReadAllText(Journal));
                }
                else
                {
                    WebFixes.ApplyReviewed(recipe, () => WebBuild.WritePlan(recipe), reviewed, "new-approval-only-preparation");
                    WebFixes.Revert();
                    Assert.AreEqual(previousPlan, SavedPlan());
                }
            }
            finally { WebBuild.RestorePlan(original); }
        }

        [Test]
        public void PackKeepsExistingSharedAndMaterialRules()
        {
            var pack = RulePacks.Read(AssetDatabase.LoadAssetAtPath<TextAsset>(RulePacks.Starter).text);
            Assert.AreEqual(3, pack.rules.Length);
            var source = Shader.Find("Unlit/Color");
            var target = Shader.Find("Sprites/Default");
            var mapped = new FallbackRule { shader = source, fallback = target, alwaysUseOnWeb = true };
            mapped.properties.Add(new PropertyMap { from = "_Color", to = "_Color" });
            var material = new Material(source);
            try
            {
                var custom = new FallbackRule { material = material, fallback = target };
                var imported = RulePacks.Read(RulePacks.Export(new[] { mapped, custom })).rules.Single();
                var restored = RulePacks.Resolve(imported, new[] { custom }, out var status);
                Assert.IsNotNull(restored, status);
                Assert.AreEqual(source, restored.shader);
                Assert.IsTrue(restored.alwaysUseOnWeb);
                Assert.AreEqual("_Color", restored.properties.Single().to);
                Assert.IsNull(RulePacks.Resolve(imported, new[] { mapped }, out status));
                StringAssert.Contains("already exists", status);
                imported.target = "Missing/Example";
                Assert.IsNull(RulePacks.Resolve(imported, Array.Empty<FallbackRule>(), out status));
                StringAssert.Contains("Install", status);
            }
            finally { Object.DestroyImmediate(material); }
        }

        [Test]
        public void ComparisonRendersTwoDistinctMaterialColors()
        {
            string path = directory + "/Preview.shader";
            File.WriteAllText(path, "Shader \"Hidden/BridgePreviewFixture\" { Properties { _Color (\"Color\", Color) = (1,1,1,1) } " +
                "SubShader { Pass { Cull Off CGPROGRAM\n#pragma vertex vert\n#pragma fragment frag\n#include \"UnityCG.cginc\"\n" +
                "float4 _Color; float4 vert(float4 p:POSITION):SV_POSITION{return UnityObjectToClipPos(p);} float4 frag():SV_Target{return _Color;}\nENDCG\n} } }");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            var first = new Material(shader) { color = Color.red };
            var second = new Material(shader) { color = Color.green };
            var mesh = Resources.GetBuiltinResource<Mesh>("New-Sphere.fbx");
            Texture2D a = null, b = null;
            try
            {
                a = SceneComparison.Render(first, mesh, 0);
                b = SceneComparison.Render(second, mesh, 0);
                var red = a.GetPixel(a.width / 2, a.height / 2);
                var green = b.GetPixel(b.width / 2, b.height / 2);
                Assert.Greater(red.r - red.g, .25f, red.ToString());
                Assert.Greater(green.g - green.r, .25f, green.ToString());
                Assert.AreEqual(Color.red, first.color);
            }
            finally
            {
                if (a) Object.DestroyImmediate(a);
                if (b) Object.DestroyImmediate(b);
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }

#if FIELDWORK_TEST_URP
        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(false, true)]
        public void CameraTextureRepairsRestoreQualityAndDesktopPipeline(bool cancel, bool approveAfterRepair)
        {
            var pipeline = GraphicsSettings.defaultRenderPipeline;
            if (!pipeline || pipeline.GetType().Name != "UniversalRenderPipelineAsset") Assert.Ignore("Requires a configured URP Web project.");
            var quality = QualitySettings.GetQualitySettings();
            string before = EditorJsonUtility.ToJson(quality);
            string originalPlan = SavedPlan();
            var audit = new Audit();
            using var data = new SerializedObject(pipeline);
            foreach (string field in new[] { "m_RequireDepthTexture", "m_RequireOpaqueTexture" })
            {
                var property = data.FindProperty(field);
                Assert.IsFalse(property.boolValue, field);
                audit.graphIssues.Add(new GraphIssue { blocking = true, setting = new UrpFinding { pipeline = pipeline, asset = pipeline, field = field, value = 1 } });
            }
            int scans = 0;
            var afterward = new Audit();
            afterward.errors.Add("An unrelated material still needs review.");
            Audit Scan()
            {
                if (++scans == 1) return audit;
                if (cancel) throw new OperationCanceledException();
                return afterward;
            }
            try
            {
                if (cancel) Assert.Throws<OperationCanceledException>(() => WebFixes.Apply(Scan, out _));
                else
                {
                    string preparation = Guid.NewGuid().ToString("N");
                    string summary = WebFixes.Apply(Scan, out _, preparationId: preparation);
                    StringAssert.Contains("Remaining issues: 1", summary);
                    Assert.AreNotEqual(before, EditorJsonUtility.ToJson(quality));
                    foreach (int row in Inventory.WebLevels())
                    {
                        var web = QualitySettings.GetRenderPipelineAssetAt(row);
                        Assert.AreNotEqual(pipeline, web);
                        using var settings = new SerializedObject(web);
                        Assert.IsTrue(settings.FindProperty("m_RequireDepthTexture").boolValue);
                        Assert.IsTrue(settings.FindProperty("m_RequireOpaqueTexture").boolValue);
                    }
                    if (approveAfterRepair)
                    {
                        var plan = originalPlan.Length == 0 ? new Recipe() : JsonUtility.FromJson<Recipe>(originalPlan);
                        plan.entries.Add(Replacement("TextureRepairApproval"));
                        WebFixes.ApplyReviewed(plan, () => WebBuild.WritePlan(plan), WebFixes.PlanIdentity(), preparation);
                        Assert.AreEqual(plan.Json(), SavedPlan());
                    }
                    WebFixes.Revert();
                }
                Assert.AreEqual(originalPlan, SavedPlan());
                Assert.AreEqual(before, EditorJsonUtility.ToJson(quality));
                Assert.AreEqual(pipeline, GraphicsSettings.defaultRenderPipeline);
                Assert.IsFalse(data.FindProperty("m_RequireDepthTexture").boolValue);
            }
            finally
            {
                if (approveAfterRepair && originalPlan != SavedPlan()) WebBuild.RestorePlan(originalPlan);
                if (before != EditorJsonUtility.ToJson(quality))
                {
                    EditorJsonUtility.FromJsonOverwrite(before, quality);
                    EditorUtility.SetDirty(quality);
                    AssetDatabase.SaveAssets();
                }
            }
        }
#endif
    }
}
