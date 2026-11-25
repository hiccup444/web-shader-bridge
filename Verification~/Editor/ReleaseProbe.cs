using System;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.UI;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class ReleaseProbe
    {
        static string Scene => AssetDatabase.GUIDToAssetPath("5a849720c3b290346b45f0caba49cc90");
        public static void Import()
        {
            var package = PackageInfo.FindForAssembly(typeof(WebBuild).Assembly);
            if (package.source != PackageSource.LocalTarball) throw new Exception("Expected a UPM tarball install, got " + package.source);
            if (!Sample.FindByPackage(package.name, package.version).Single().Import()) throw new Exception("Sample import failed.");
            Debug.Log("VERIFIED tarball install and sample import: " + package.packageId);
        }

        public static void Prepare()
        {
            var urp = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime");
            if (urp != null)
            {
                var data = ScriptableObject.CreateInstance("UniversalRendererData");
                AssetDatabase.CreateAsset(data, "Assets/Forward.asset");
                var asset = (RenderPipelineAsset)urp.GetMethod("Create", new[] {data.GetType().BaseType}).Invoke(null, new object[] {data});
                AssetDatabase.CreateAsset(asset, "Assets/Pipeline.asset");
                GraphicsSettings.defaultRenderPipeline = asset;
                Debug.Log("VERIFIED URP " + PackageInfo.FindForAssembly(urp.Assembly).version);
            }
            if (!EditorApplication.ExecuteMenuItem("Tools/Web Shader Bridge Samples/Configure Color Cards")) throw new Exception("Sample menu missing.");
            if (string.IsNullOrEmpty(Scene)) throw new Exception("Sample scene missing.");
            var native = Shader.Find(urp != null ? "Universal Render Pipeline/Lit" : "Standard");
            if (!native) throw new InvalidOperationException("Pipeline shader missing.");
            var nativeMaterial = new Material(native);
            AssetDatabase.CreateAsset(nativeMaterial, "Assets/PipelineMaterial.mat");
            BridgeSettings.instance.dynamicRoots.Add(nativeMaterial);
            BridgeSettings.instance.SaveRules();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] {GraphicsDeviceType.OpenGLES3});
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
            AssetDatabase.SaveAssets();
            var raw = Audit.Run(new[] {Scene}, false, true);
            if (raw.errors.Count != 2) throw new Exception("Expected two unresolved sample materials.\n" + raw.Text);
            var review = Audit.Run(new[] {Scene}, true, true);
            WebBuild.Check(review);
            if (review.recipe.entries.Count != 2 || review.recipe.entries.Count(e => e.convert) != 1)
                throw new Exception("Unexpected sample plan.\n" + review.Text);
            WebBuild.Apply(review);
            WebBuild.Verify();
        }

        public static void Build()
        {
            var target = EditorUserBuildSettings.activeBuildTarget;
            bool web = target == BuildTarget.WebGL;
            if (!web)
            {
                var table = AssetDatabase.LoadAssetAtPath<WebMaterialTable>(Recipe.PathName);
                if (!table || table.originals.Length != 0 || table.replacements.Length != 0) throw new Exception("Web references leaked into desktop.");
            }
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { target = target,
                scenes = new[] { Scene }, locationPathName = web ? "Players/Web" : "Players/Windows/Cards.exe",
                options = BuildOptions.None });
            Debug.Log("VERIFY BUILD " + target + " " + report.summary.result + " errors=" + report.summary.totalErrors);
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0) throw new Exception("Player build failed.");
        }

        public static void CheckFailure()
        {
            var settings = BridgeSettings.instance;
            var desktop = Shader.Find("Fieldwork/Color Cards/Desktop");
            var rule = settings.fallbacks.Single(r => r.shader == desktop);
            settings.fallbacks.Remove(rule);
            try
            {
                try { WebBuild.Verify(); }
                catch (BuildFailedException error)
                {
                    if (!error.Message.Contains("Fallback.mat")) throw;
                    var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { target = BuildTarget.WebGL,
                        scenes = new[] { Scene }, locationPathName = "Players/ExpectedFailure" });
                    if (report != null && report.summary.result == BuildResult.Succeeded)
                        throw new Exception("The player build ignored a missing fallback.");
                    Debug.Log("VERIFIED missing fallback blocks the affected material.");
                    return;
                }
                throw new Exception("An unresolved in-use material passed preflight.");
            }
            finally { settings.fallbacks.Add(rule); }
        }

        public static void Addressables()
        {
            if (!Inventory.Collect(new[] {Scene}, false).warnings.Any(w => w.StartsWith("Addressables detected.")))
                throw new Exception("Addressables scope diagnostic missing.");
            Debug.Log("VERIFIED Addressables " + PackageInfo.GetAllRegisteredPackages().Single(p => p.name == "com.unity.addressables").version);
        }
    }

    internal sealed class InterruptedBuildProbe : IPreprocessBuildWithReport
    {
        public int callbackOrder => 1000;
        public void OnPreprocessBuild(BuildReport report)
        {
            if (!File.Exists("Library/interrupt-web-build") || report.summary.platform != BuildTarget.WebGL) return;
            File.WriteAllText("Library/interrupt-web-build.ready", "inside player build");
            System.Threading.Thread.Sleep(TimeSpan.FromMinutes(2));
            throw new BuildFailedException("Interrupted build probe timed out.");
        }
    }
}
