using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed class UrpFinding
    {
        internal RenderPipelineAsset pipeline;
        internal Object asset;
        internal int renderer = -1, feature = -1, value;
        internal string title, reason, field, action;
        internal (string id, string url)[] issues = Array.Empty<(string, string)>();
        internal bool webIncompatible;
        internal UrpFinding alternative;
    }

    internal static class UrpSettings
    {
        internal const string MigrationGuide = "https://docs.unity.com/en-us/engine/6000.6/manual/render-pipelines/universal-render-pipeline/introduction/installing-and-configuring-urp/migrating-from-hdrp/convert-hdrp-shaders-to-urp";

        internal static (RenderPipelineAsset pipeline, string keyword)[] ProjectorBlends(RenderPipelineAsset[] pipelines,
            IEnumerable<GraphCamera> cameras, bool preview, Action<RenderPipelineAsset, GraphCamera> missing = null)
        {
            var draws = new HashSet<(RenderPipelineAsset, string)>();
            foreach (var pipeline in pipelines.Where(p => p))
                foreach (var camera in cameras)
                {
                    string blend = DecalBlend(pipeline, camera.renderer);
                    if (blend != null) draws.Add((pipeline, blend));
                    else missing?.Invoke(pipeline, camera);
                }
            if (preview && draws.Count == 0)
                foreach (var pipeline in pipelines.Where(p => p)) draws.Add((pipeline, "_DECAL_NORMAL_BLEND_LOW"));
            return draws.ToArray();
        }

        internal static string DecalBlend(RenderPipelineAsset pipeline, int renderer)
        {
            using var asset = new SerializedObject(pipeline);
            var source = Inventory.RendererData(asset, renderer, out _);
            if (!source || source.GetType().Name != "UniversalRendererData") return null;
            using var data = new SerializedObject(source);
            var features = data.FindProperty("m_RendererFeatures");
            for (int i = 0; features != null && i < features.arraySize; i++)
            {
                var feature = features.GetArrayElementAtIndex(i).objectReferenceValue;
                if (!feature || feature.GetType().FullName != "UnityEngine.Rendering.Universal.DecalRendererFeature") continue;
                using var state = new SerializedObject(feature);
                string blend = DecalBlend(state);
                if (blend != null) return blend;
            }
            return null;
        }

        internal static string DecalBlend(SerializedObject feature)
        {
            if (feature.FindProperty("m_Active")?.boolValue != true) return null;
            int technique = feature.FindProperty("m_Settings.technique")?.intValue ?? -1;
            if (technique == 0) return "_DECAL_NORMAL_BLEND_LOW";
            if (technique != 2) return null;
            switch (feature.FindProperty("m_Settings.screenSpaceSettings.normalBlend")?.intValue)
            {
                case 0: return "_DECAL_NORMAL_BLEND_LOW";
                case 1: return "_DECAL_NORMAL_BLEND_MEDIUM";
                case 2: return "_DECAL_NORMAL_BLEND_HIGH";
                default: return null;
            }
        }

        internal static IEnumerable<UrpFinding> Review(RenderPipelineAsset pipeline)
        {
            using var asset = new SerializedObject(pipeline);
            UrpFinding Setting(string field, string title, string reason, string button, int value) =>
                new UrpFinding { pipeline = pipeline, asset = pipeline, field = field, title = title, reason = reason, action = button, value = value };
            if (asset.FindProperty("m_SupportsHDR")?.boolValue == true)
                yield return Setting("m_SupportsHDR", "HDR is enabled", "A lower precision color buffer can save bandwidth. Bloom and exposure can look different.", "Turn off HDR", 0);
            if (asset.FindProperty("m_MSAA")?.intValue > 1)
                yield return Setting("m_MSAA", "Multisample anti-aliasing is enabled", "Fewer samples reduce bandwidth at the cost of rougher edges.", "Use one sample", 1);
            bool shadows = asset.FindProperty("m_AdditionalLightShadowsSupported")?.boolValue == true;
            bool warnedAboutShadows = false;
            var list = asset.FindProperty("m_RendererDataList");
            for (int i = 0; list != null && i < list.arraySize; i++)
            {
                var source = list.GetArrayElementAtIndex(i).objectReferenceValue;
                if (!source) continue;
                using var data = new SerializedObject(source);
                UrpFinding Renderer(string field, string title, string reason, string action) =>
                    new UrpFinding { pipeline = pipeline, asset = source, renderer = i, field = field, title = title, reason = reason, action = action };
                var mode = data.FindProperty("m_RenderingMode");
                if (mode?.intValue == 2 && shadows)
                {
                    var risk = Renderer("m_RenderingMode", "Forward+ with additional light shadows",
                        pipeline.name + " / " + source.name + ": Unity reported freezes and missing lit objects on affected Windows Chrome versions. Switch this renderer to Forward to keep shadows, or keep Forward+ and turn off additional light shadows for this quality.", "Use Forward");
                    risk.issues = new[]
                    {
                        ("UUM-79248", "https://issuetracker.unity.com/issues/22047"),
                        ("UUM-111609", "https://issuetracker.unity.com/issues/13594")
                    };
                    risk.alternative = Setting("m_AdditionalLightShadowsSupported", "Keep Forward+ without additional light shadows", "", "Turn off additional light shadows", 0);
                    warnedAboutShadows = true;
                    yield return risk;
                }
                else if (mode != null && mode.intValue != 0)
                    yield return Renderer("m_RenderingMode", source.name + " requests " + mode.enumDisplayNames[mode.enumValueIndex],
                        "Forward is an alternative for Web. Switching paths changes light selection and can affect renderer features.", "Use Forward");
                if (data.FindProperty("m_DepthPrimingMode")?.intValue > 0)
                    yield return Renderer("m_DepthPrimingMode", source.name + " requests depth priming",
                        "Check depth ordering on Web if an effect relies on a depth prepass.", "Turn off depth priming");
                var features = data.FindProperty("m_RendererFeatures");
                for (int j = 0; features != null && j < features.arraySize; j++)
                {
                    var feature = features.GetArrayElementAtIndex(j).objectReferenceValue;
                    if (!feature) continue;
                    using var state = new SerializedObject(feature);
                    if (state.FindProperty("m_Active")?.boolValue != true) continue;
                    string name = feature.GetType().Name;
                    if (name != "ScreenSpaceAmbientOcclusion" && name != "DecalRendererFeature") continue;
                    if (name == "DecalRendererFeature" && state.FindProperty("m_Settings.technique")?.intValue == 1)
                    {
                        var decal = Renderer("m_Settings.technique", "DBuffer decals disappear on WebGL 2",
                            "URP skips DBuffer decals on OpenGL ES. Screen Space projects decals over opaque surfaces and can change how normals blend.", "Use Screen Space decals");
                        decal.asset = feature;
                        decal.feature = j;
                        decal.value = 2;
                        decal.webIncompatible = true;
                        yield return decal;
                        continue;
                    }
                    var f = Renderer("m_Active", name == "DecalRendererFeature" ? "Decals are enabled" : "Screen space ambient occlusion is enabled",
                        name == "DecalRendererFeature" ? "Check the decal technique in the renderer. Disabling this feature removes its decals." :
                        "The occlusion pass uses screen textures. Disabling it removes contact shading.", "Turn off this feature");
                    f.asset = feature;
                    f.feature = j;
                    yield return f;
                }
            }
            if (shadows && !warnedAboutShadows)
                yield return Setting("m_AdditionalLightShadowsSupported", "Additional lights cast shadows", "Extra shadow maps cost draw calls. The main light can still cast shadows.", "Turn off additional light shadows", 0);
        }

        internal static IEnumerable<UrpFinding> Volumes(Object profile)
        {
            using var data = new SerializedObject(profile);
            var components = data.FindProperty("components");
            for (int i = 0; components != null && i < components.arraySize; i++)
            {
                var effect = components.GetArrayElementAtIndex(i).objectReferenceValue;
                if (!effect) continue;
                string name = effect.GetType().Name;
                if (name != "Bloom" && name != "DepthOfField" && name != "MotionBlur") continue;
                using var settings = new SerializedObject(effect);
                string field = name == "DepthOfField" ? "mode" : "intensity";
                var param = settings.FindProperty(field);
                var value = param?.FindPropertyRelative("m_Value");
                if (settings.FindProperty("active")?.boolValue != true || value == null ||
                    param.FindPropertyRelative("m_OverrideState")?.boolValue != true ||
                    (name == "DepthOfField" ? value.intValue == 0 : value.floatValue <= 0)) continue;
                yield return new UrpFinding { asset = profile, title = name + " in " + profile.name,
                    reason = "This volume requests extra post-processing. Inspect its strength and test a lighter volume in your Web scenes." };
            }
        }

        internal static int[] Levels(RenderPipelineAsset pipeline) => Inventory.WebLevels().Where(i =>
            (QualitySettings.GetRenderPipelineAssetAt(i) ?? GraphicsSettings.defaultRenderPipeline) == pipeline).ToArray();

        static bool OtherProfileUses(string level, Object activeOverride)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:BuildProfile"))
                foreach (var custom in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
                {
                    if (!custom || custom == activeOverride || custom.GetType().Name != "BuildProfileQualitySettings") continue;
                    using var data = new SerializedObject(custom);
                    var names = data.FindProperty("m_QualityLevels");
                    if (names == null || Enumerable.Range(0, names.arraySize).Any(i => names.GetArrayElementAtIndex(i).stringValue == level)) return true;
                }
            return false;
        }

        internal static void Apply(UrpFinding finding, int level) =>
            ApplyGroup(new[] { finding }, level, null);

        internal static void ApplyGroup(IReadOnlyList<UrpFinding> findings, int level, List<string> copies, Action checkpoint = null)
        {
            var finding = findings[0];
            if (findings.Any(f => f.pipeline != finding.pipeline))
                throw new ArgumentException("Select settings from a single Web pipeline.");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL || !Levels(finding.pipeline).Contains(level))
                throw new InvalidOperationException("The active Web quality settings changed. Prepare again.");
            var custom = Inventory.ProfileOverride("BuildProfileQualitySettings");
            using var profile = custom ? new SerializedObject(custom) : null;
            var selected = profile?.FindProperty("m_QualityLevels");
            var profileDefault = profile?.FindProperty("m_DefaultQualityLevel");
            var quality = QualitySettings.GetQualitySettings();
            using var settings = new SerializedObject(quality);
            var rows = settings.FindProperty("m_QualitySettings");
            var platforms = settings.FindProperty("m_PerPlatformDefaultQuality");
            if (rows == null || platforms == null || !platforms.isArray) throw new InvalidOperationException("Open Project Settings > Quality to configure this Web level.");
            var existing = rows.GetArrayElementAtIndex(level);
            var groups = new Dictionary<string, SerializedProperty>();
            for (int i = 0; i < platforms.arraySize; i++)
            {
                var pair = platforms.GetArrayElementAtIndex(i);
                groups.Add(pair.FindPropertyRelative("first").stringValue, pair.FindPropertyRelative("second"));
            }
            if (!groups.ContainsKey("WebGL") || !groups.ContainsKey("Standalone")) throw new InvalidOperationException("Unity did not expose the Web and desktop quality defaults.");
            var active = new List<UrpFinding>();
            foreach (var item in findings)
            {
                if (item.renderer >= 0)
                {
                    using var data = new SerializedObject(item.pipeline);
                    var slots = data.FindProperty("m_RendererDataList");
                    if (slots == null || item.renderer >= slots.arraySize) throw new InvalidOperationException("The renderer list changed. Prepare again.");
                    var renderer = slots.GetArrayElementAtIndex(item.renderer).objectReferenceValue;
                    if (!renderer || item.feature < 0 && renderer != item.asset) throw new InvalidOperationException("The selected renderer changed.");
                    if (item.feature >= 0)
                    {
                        using var rendererData = new SerializedObject(renderer);
                        var features = rendererData.FindProperty("m_RendererFeatures");
                        if (features == null || item.feature >= features.arraySize || features.GetArrayElementAtIndex(item.feature).objectReferenceValue != item.asset)
                            throw new InvalidOperationException("The selected renderer feature changed.");
                    }
                }
                using var current = new SerializedObject(item.asset);
                var property = current.FindProperty(item.field);
                if (property == null) throw new InvalidOperationException("The selected setting changed.");
                if (property.propertyType == SerializedPropertyType.Boolean ? property.boolValue != (item.value != 0) : property.intValue != item.value)
                    active.Add(item);
            }
            if (active.Count == 0) return;
            string label = existing.FindPropertyRelative("name").stringValue;
            var names = QualitySettings.names;
            string[] selection = null;
            string defaultName = null;
            if (custom)
            {
                if (selected == null || !selected.isArray || profileDefault == null)
                    throw new InvalidOperationException("Unity could not read the active profile's quality list. Reopen Build Profiles and prepare again.");
                selection = selected.arraySize == 0 ? QualitySettings.GetActiveQualityLevelsForPlatform("WebGL").Select(i => names[i]).ToArray() :
                    Enumerable.Range(0, selected.arraySize).Select(i => selected.GetArrayElementAtIndex(i).stringValue).ToArray();
                if (selection.Distinct().Count() != selection.Length || selection.Any(n => names.Count(q => q == n) != 1) || !selection.Contains(label))
                    throw new InvalidOperationException("The active profile has missing or duplicate quality names. Update its Quality list in Build Profiles.");
                int globalDefault = groups["WebGL"].intValue;
                string inherited = globalDefault >= 0 && globalDefault < names.Length && selection.Contains(names[globalDefault]) ?
                    names[globalDefault] : selection[0];
                defaultName = selected.arraySize == 0 ? inherited : profileDefault.stringValue;
                if (!string.IsNullOrEmpty(defaultName) && !selection.Contains(defaultName))
                    throw new InvalidOperationException("Select a default from this profile's Quality list in Build Profiles.");
            }
            void CheckWritable(string path)
            {
                if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                    throw new IOException("Check out " + path + " before editing its Web quality.");
            }
            CheckWritable("ProjectSettings/QualitySettings.asset");
            if (custom) CheckWritable(AssetDatabase.GetAssetPath(custom));
            void SaveSettings()
            {
                if (custom) AssetDatabase.SaveAssetIfDirty(custom);
                AssetDatabase.SaveAssetIfDirty(quality);
                // Project settings can have no asset GUID.
                if (EditorUtility.IsDirty(quality)) AssetDatabase.SaveAssets();
                if (EditorUtility.IsDirty(quality) || custom && EditorUtility.IsDirty(custom))
                    throw new IOException("Unity could not save the Web quality settings. Check the project files are writable.");
            }
            var otherPlatforms = new HashSet<string>(groups.Keys);
            foreach (BuildTargetGroup group in Enum.GetValues(typeof(BuildTargetGroup)))
            {
                try
                {
                    string platform = NamedBuildTarget.FromBuildTargetGroup(group).TargetName;
                    if (!string.IsNullOrEmpty(platform)) otherPlatforms.Add(platform);
                }
                catch (ArgumentException) { }
            }
            if (!custom) otherPlatforms.Remove("WebGL");
            var exclusions = existing.FindPropertyRelative("excludedTargetPlatforms");
            bool exclusive = otherPlatforms.All(g => Enumerable.Range(0, exclusions.arraySize)
                .Any(i => exclusions.GetArrayElementAtIndex(i).stringValue == g));
            exclusive = exclusive && !groups.Any(g => (custom || g.Key != "WebGL") && g.Value.intValue == level) && !OtherProfileUses(label, custom);
            var created = new List<string>();
            string Copy(Object source)
            {
                string dir = "Assets/WebShaderBridge/Quality";
                Directory.CreateDirectory(dir);
                AssetDatabase.Refresh();
                string path = AssetDatabase.GenerateUniqueAssetPath(dir + "/" + Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(source)) + "-Web.asset");
                if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source), path)) throw new IOException("Unity could not copy " + source.name);
                created.Add(path);
                return path;
            }
            int undo = -1;
            try
            {
                var pipeline = AssetDatabase.LoadMainAssetAtPath(Copy(finding.pipeline));
                var renderers = new Dictionary<int, Object>();
                foreach (var item in active)
                {
                    Object edit = pipeline;
                    if (item.renderer >= 0)
                    {
                        if (!renderers.TryGetValue(item.renderer, out var renderer))
                        {
                            using var copy = new SerializedObject(pipeline);
                            var slot = copy.FindProperty("m_RendererDataList").GetArrayElementAtIndex(item.renderer);
                            renderer = AssetDatabase.LoadMainAssetAtPath(Copy(slot.objectReferenceValue));
                            slot.objectReferenceValue = renderer;
                            copy.ApplyModifiedPropertiesWithoutUndo();
                            renderers.Add(item.renderer, renderer);
                        }
                        edit = renderer;
                        if (item.feature >= 0)
                        {
                            using var rendererData = new SerializedObject(renderer);
                            edit = rendererData.FindProperty("m_RendererFeatures").GetArrayElementAtIndex(item.feature).objectReferenceValue;
                            if (!edit || AssetDatabase.GetAssetPath(edit) != AssetDatabase.GetAssetPath(renderer))
                                throw new InvalidOperationException("This feature is stored separately. Duplicate it in the Web renderer before editing it.");
                        }
                    }
                    using var data = new SerializedObject(edit);
                    var field = data.FindProperty(item.field);
                    if (field == null) throw new InvalidOperationException("Unity changed this setting. Prepare again.");
                    if (field.propertyType == SerializedPropertyType.Boolean) field.boolValue = item.value != 0;
                    else field.intValue = item.value;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                if (!exclusive)
                {
                    int last = rows.arraySize;
                    // Append a copy without changing the indices of existing quality levels.
                    rows.InsertArrayElementAtIndex(level);
                    rows.MoveArrayElement(level, last);
                    var clone = rows.GetArrayElementAtIndex(last);
                    string scope = custom ? BuildProfile.GetActiveBuildProfile().name + " Web" : "Web";
                    string webName = label + " (" + scope + ")";
                    for (int n = 2; names.Contains(webName); n++) webName = label + " (" + scope + " " + n + ")";
                    clone.FindPropertyRelative("name").stringValue = webName;
                    var excluded = clone.FindPropertyRelative("excludedTargetPlatforms");
                    var others = otherPlatforms.OrderBy(k => k, StringComparer.Ordinal).ToArray();
                    excluded.arraySize = others.Length;
                    for (int i = 0; i < others.Length; i++) excluded.GetArrayElementAtIndex(i).stringValue = others[i];
                    if (custom)
                    {
                        selected.arraySize = selection.Length;
                        for (int i = 0; i < selection.Length; i++)
                            selected.GetArrayElementAtIndex(i).stringValue = selection[i] == label ? webName : selection[i];
                        profileDefault.stringValue = defaultName == label ? webName : defaultName;
                    }
                    else
                    {
                        var original = rows.GetArrayElementAtIndex(level).FindPropertyRelative("excludedTargetPlatforms");
                        original.InsertArrayElementAtIndex(original.arraySize);
                        original.GetArrayElementAtIndex(original.arraySize - 1).stringValue = "WebGL";
                        if (groups["WebGL"].intValue == level) groups["WebGL"].intValue = last;
                    }
                    level = last;
                }
                rows.GetArrayElementAtIndex(level).FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipeline;
                foreach (string path in created) AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(path));
                if (copies == null)
                {
                    Undo.IncrementCurrentGroup();
                    undo = Undo.GetCurrentGroup();
                    Undo.RegisterCompleteObjectUndo(custom ? new Object[] { quality, custom } : new Object[] { quality }, "Update Web quality");
                }
                else
                    copies.AddRange(created);
                settings.ApplyModifiedPropertiesWithoutUndo();
                profile?.ApplyModifiedPropertiesWithoutUndo();
                checkpoint?.Invoke();
                SaveSettings();

                created.Clear();
                if (undo >= 0) Undo.CollapseUndoOperations(undo);
            }
            catch
            {
                if (undo >= 0)
                {
                    try
                    {
                        Undo.RevertAllDownToGroup(undo);
                        SaveSettings();
                    }
                    catch
                    {
                        // Keep copies alive if Unity still has references to them.
                        created.Clear();
                        throw;
                    }
                }
                throw;
            }
            finally
            {
                foreach (string path in created)
                    if (copies == null || !copies.Contains(path)) AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
