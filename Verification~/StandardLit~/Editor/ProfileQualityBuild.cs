using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class ProfileQualityBuild
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        const string Selected = "Assets/Browser.asset", Sibling = "Assets/OtherWeb.asset", Desktop = "Assets/Desktop.asset";
        const string Scene = "Assets/Profile.unity";

        static BuildProfile Profile(string path) => AssetDatabase.LoadAssetAtPath<BuildProfile>(path);
        static Object Override(BuildProfile profile) => AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(profile))
            .SingleOrDefault(o => o && o.GetType().Name == "BuildProfileQualitySettings");

        static BuildProfile Create(string path, BuildTarget target, string[] levels)
        {
            var assembly = typeof(BuildProfile).Assembly;
            var context = assembly.GetType("UnityEditor.Build.Profile.BuildProfileContext", true);
            var classic = (BuildProfile)context.GetMethod("GetActiveOrClassicBuildProfile", Any)
                .Invoke(null, new object[] { target, StandaloneBuildSubtarget.Default, null });
            var profile = Object.Instantiate(classic);
            profile.hideFlags = HideFlags.None;
            AssetDatabase.CreateAsset(profile, path);
            var create = assembly.GetType("UnityEditor.Build.Profile.BuildProfileModuleUtil", true).GetMethod("CreateQualitySettings", Any);
            if (create == null) return profile;
            create.Invoke(null, new object[] { profile });
            using var data = new SerializedObject(Override(profile));
            var list = data.FindProperty("m_QualityLevels");
            list.arraySize = levels.Length;
            for (int i = 0; i < levels.Length; i++) list.GetArrayElementAtIndex(i).stringValue = levels[i];
            data.FindProperty("m_DefaultQualityLevel").stringValue = levels[0];
            data.ApplyModifiedPropertiesWithoutUndo();
            return profile;
        }

        public static void Prepare()
        {
            ReviewProject.Configure();
            var names = QualitySettings.names;
            var levels = QualitySettings.GetActiveQualityLevelsForPlatform("WebGL");
            var chosen = new[] { names[levels[1]], names[levels[0]] };
            var web = Create(Selected, BuildTarget.WebGL, chosen);
            Create(Sibling, BuildTarget.WebGL, chosen);
            Create(Desktop, BuildTarget.StandaloneWindows64, chosen);
            AssetDatabase.SaveAssets();
            BuildProfile.SetActiveBuildProfile(web);
            File.WriteAllLines("before-levels.txt", new[] { chosen[0], chosen[1], PlatformLevels("WebGL"), PlatformLevels("Standalone") });
            File.WriteAllBytes("other-web.bytes", File.ReadAllBytes(Sibling));
            File.WriteAllBytes("desktop.bytes", File.ReadAllBytes(Desktop));
            File.WriteAllBytes("original-pipeline.bytes", File.ReadAllBytes("Assets/Pipeline.asset"));
        }

        static string PlatformLevels(string target) => string.Join("|", QualitySettings.GetActiveQualityLevelsForPlatform(target).Select(i => QualitySettings.names[i]));
        static void Require(bool value, string message) { if (!value) throw new Exception(message); }

        public static void Repair()
        {
            var web = BuildProfile.GetActiveBuildProfile();
            Require(web == Profile(Selected), "The Web profile must be active.");
            var before = File.ReadAllLines("before-levels.txt");
            var original = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Pipeline.asset");
            UrpSettings.Apply(new UrpFinding { pipeline = original, asset = original, field = "m_RequireOpaqueTexture", value = 1 }, Array.IndexOf(QualitySettings.names, before[0]));
            bool overrideList = Override(web);
            string clone = Inventory.WebLevels().Select(i => QualitySettings.names[i]).Single(n => !before[2].Split('|').Contains(n));
            int index = Array.IndexOf(QualitySettings.names, clone);
            var copy = QualitySettings.GetRenderPipelineAssetAt(index);
            Require(copy && copy != original, "Expected a dedicated pipeline.");
            using var d = new SerializedObject(copy);
            Require(d.FindProperty("m_RequireOpaqueTexture").boolValue, "The repair was not applied.");
            if (overrideList)
            {
                Require(PlatformLevels("WebGL") == before[2], "Classic Web levels changed.");
                using var profile = new SerializedObject(Override(web));
                var list = profile.FindProperty("m_QualityLevels");
                Require(list.arraySize == 2 && list.GetArrayElementAtIndex(0).stringValue == clone && list.GetArrayElementAtIndex(1).stringValue == before[1], "Unexpected profile membership or order.");
                Require(profile.FindProperty("m_DefaultQualityLevel").stringValue == clone, "The profile lost its default.");
            }
            var count = QualitySettings.names.Length;
            UrpSettings.Apply(new UrpFinding { pipeline = copy, asset = copy, field = "m_RequireDepthTexture", value = 1 }, index);
            Require(QualitySettings.names.Length == count && Inventory.WebLevels().Contains(index), "A second repair duplicated the quality row.");
            Require(PlatformLevels("Standalone") == before[3], "Classic desktop assignments changed.");
            Require(File.ReadAllBytes(Sibling).SequenceEqual(File.ReadAllBytes("other-web.bytes")) &&
                File.ReadAllBytes(Desktop).SequenceEqual(File.ReadAllBytes("desktop.bytes")), "An unrelated profile changed.");
            Require(File.ReadAllBytes("Assets/Pipeline.asset").SequenceEqual(File.ReadAllBytes("original-pipeline.bytes")), "Source pipeline changed.");
            File.WriteAllLines("after-levels.txt", new[] { clone, QualitySettings.GetRenderPipelineAssetAt(index).name });
            Debug.Log("PROFILE_REPAIR PASS override=" + overrideList + " selected=" + clone);
        }

        public static void Reopen()
        {
            var web = BuildProfile.GetActiveBuildProfile();
            var after = File.ReadAllLines("after-levels.txt");
            int index = Array.IndexOf(QualitySettings.names, after[0]);
            Require(web == Profile(Selected) && Inventory.WebLevels().Contains(index) && QualitySettings.GetRenderPipelineAssetAt(index).name == after[1], "Quality changes did not persist after reopening.");
            Debug.Log("PROFILE_REOPEN PASS " + after[0]);
        }

#if FIELDWORK_PROFILE_LIGHTING
        public static void Lighting()
        {
            var original = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Pipeline.asset");
            var renderer = AssetDatabase.LoadMainAssetAtPath("Assets/Forward.asset");
            using var pipelineData = new SerializedObject(original);
            using var rendererData = new SerializedObject(renderer);
            pipelineData.FindProperty("m_AdditionalLightShadowsSupported").boolValue = true;
            rendererData.FindProperty("m_RenderingMode").intValue = 2;
            pipelineData.ApplyModifiedPropertiesWithoutUndo();
            rendererData.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            var sourcePipeline = File.ReadAllBytes("Assets/Pipeline.asset");
            var sourceRenderer = File.ReadAllBytes("Assets/Forward.asset");
            var levels = UrpSettings.Levels(original);
            Require(levels.Length >= 2, "This fixture needs two tiers using the source pipeline.");
            var finding = UrpSettings.Review(original).Single(f => f.alternative?.field == "m_AdditionalLightShadowsSupported");
            for (int i = 0; i < 2; i++)
            {
                var before = Inventory.WebPipelines();
                UrpSettings.Apply(i == 0 ? finding : finding.alternative, levels[i]);
                var edited = Inventory.WebPipelines().Except(before).Single();
                Require(!UrpSettings.Review(edited).Any(f => f.alternative?.field == "m_AdditionalLightShadowsSupported"), "The browser risk remained after a repair.");
                using var state = new SerializedObject(edited);
                var target = state.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue;
                using var mode = new SerializedObject(target);
                Require(state.FindProperty("m_AdditionalLightShadowsSupported").boolValue == (i == 0), "Unexpected additional light shadows.");
                Require(mode.FindProperty("m_RenderingMode").intValue == (i == 0 ? 0 : 2), "Unexpected rendering mode.");
            }
            Require(sourcePipeline.SequenceEqual(File.ReadAllBytes("Assets/Pipeline.asset")) && sourceRenderer.SequenceEqual(File.ReadAllBytes("Assets/Forward.asset")), "A workaround edited a source asset.");
            Debug.Log("PROFILE_LIGHTING PASS Forward with shadows, Forward+ without additional light shadows");
        }
#endif

#if UNITY_6000_3_OR_NEWER
        public static void Edges()
        {
            var web = Profile(Selected);
            using var profile = new SerializedObject(Override(web));
            var levels = profile.FindProperty("m_QualityLevels");
            string defaultName = profile.FindProperty("m_DefaultQualityLevel").stringValue;
            string other = levels.GetArrayElementAtIndex(1).stringValue;
            var original = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Pipeline.asset");
            var repair = new UrpFinding { pipeline = original, asset = original, field = "m_RequireOpaqueTexture", value = 1 };
            var path = AssetDatabase.GetAssetPath(web);
            var bytes = File.ReadAllBytes(path);
            var quality = File.ReadAllBytes("ProjectSettings/QualitySettings.asset");
            var flags = File.GetAttributes(path);
            try
            {
                File.SetAttributes(path, flags | FileAttributes.ReadOnly);
                try { UrpSettings.Apply(repair, Array.IndexOf(QualitySettings.names, other)); throw new Exception("Read-only profile changed."); }
                catch (IOException) { }
            }
            finally { File.SetAttributes(path, flags); }
            Require(bytes.SequenceEqual(File.ReadAllBytes(path)) && quality.SequenceEqual(File.ReadAllBytes("ProjectSettings/QualitySettings.asset")), "A refused repair changed settings.");
            UrpSettings.Apply(repair, Array.IndexOf(QualitySettings.names, other));
            profile.Update();
            Require(profile.FindProperty("m_DefaultQualityLevel").stringValue == defaultName && levels.GetArrayElementAtIndex(1).stringValue != other, "A non-default repair switched the default.");
            using var desktop = new SerializedObject(Override(Profile(Desktop)));
            desktop.FindProperty("m_QualityLevels").GetArrayElementAtIndex(1).stringValue = defaultName;
            desktop.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            var desktopBefore = File.ReadAllBytes(Desktop);
            int sharedIndex = Array.IndexOf(QualitySettings.names, defaultName);
            var sharedPipeline = QualitySettings.GetRenderPipelineAssetAt(sharedIndex);
            using var settings = new SerializedObject(sharedPipeline);
            int hdr = settings.FindProperty("m_SupportsHDR").boolValue ? 0 : 1;
            UrpSettings.Apply(new UrpFinding { pipeline = sharedPipeline, asset = sharedPipeline, field = "m_SupportsHDR", value = hdr }, sharedIndex);
            profile.Update();
            Require(profile.FindProperty("m_DefaultQualityLevel").stringValue != defaultName && QualitySettings.GetRenderPipelineAssetAt(sharedIndex) == sharedPipeline,
                "A desktop profile's explicit quality assignment was overwritten.");
            levels.ClearArray();
            profile.FindProperty("m_DefaultQualityLevel").stringValue = "";
            profile.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            var inherited = Inventory.WebLevels();
            string classic = PlatformLevels("WebGL");
            UrpSettings.Apply(repair, inherited[0]);
            profile.Update();
            Require(levels.arraySize == inherited.Length && Inventory.WebLevels()[0] != inherited[0] && PlatformLevels("WebGL") == classic, "An empty override lost inherited levels.");
            Require(File.ReadAllBytes(Sibling).SequenceEqual(File.ReadAllBytes("other-web.bytes")) && File.ReadAllBytes(Desktop).SequenceEqual(desktopBefore), "A sibling profile changed.");
            Debug.Log("PROFILE_EDGES PASS read-only, non-default, explicit desktop assignment, empty override");
        }

        public static void Build()
        {
            Reopen();
            var web = BuildProfile.GetActiveBuildProfile();
            var before = File.ReadAllLines("before-levels.txt");
            var after = File.ReadAllLines("after-levels.txt");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            var probe = camera.gameObject.AddComponent<ProfileQualityPlayer>();
            probe.original = before[0]; probe.expectedDefault = after[0]; probe.expectedPipeline = after[1]; probe.levels = 2;
            EditorSceneManager.SaveScene(scene, Scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "BuildTimes");
            Directory.CreateDirectory("Players");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions { buildProfile = web, locationPathName = "Players/Web" });
            Require(report.summary.result == BuildResult.Succeeded && report.summary.totalErrors == 0, "Profile player build failed.");
        }
#endif
    }
}
