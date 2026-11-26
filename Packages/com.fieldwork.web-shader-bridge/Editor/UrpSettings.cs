using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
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
    }

    internal static class UrpSettings
    {
        internal const string MigrationGuide = "https://docs.unity.com/en-us/engine/6000.6/manual/render-pipelines/universal-render-pipeline/introduction/installing-and-configuring-urp/migrating-from-hdrp/convert-hdrp-shaders-to-urp";

        internal static IEnumerable<UrpFinding> Review(RenderPipelineAsset pipeline)
        {
            using var asset = new SerializedObject(pipeline);
            UrpFinding Setting(string field, string title, string reason, string button, int value) =>
                new UrpFinding { pipeline = pipeline, asset = pipeline, field = field, title = title, reason = reason, action = button, value = value };
            if (asset.FindProperty("m_SupportsHDR")?.boolValue == true)
                yield return Setting("m_SupportsHDR", "HDR is enabled", "A lower precision color buffer can save bandwidth. Bloom and exposure can look different.", "Turn off HDR", 0);
            if (asset.FindProperty("m_MSAA")?.intValue > 1)
                yield return Setting("m_MSAA", "Multisample anti-aliasing is enabled", "Fewer samples reduce bandwidth at the cost of rougher edges.", "Use one sample", 1);
            if (asset.FindProperty("m_AdditionalLightShadowsSupported")?.boolValue == true)
                yield return Setting("m_AdditionalLightShadowsSupported", "Additional lights cast shadows", "Extra shadow maps cost draw calls. The main light can still cast shadows.", "Turn off additional light shadows", 0);
            var list = asset.FindProperty("m_RendererDataList");
            for (int i = 0; list != null && i < list.arraySize; i++)
            {
                var source = list.GetArrayElementAtIndex(i).objectReferenceValue;
                if (!source) continue;
                using var data = new SerializedObject(source);
                UrpFinding Renderer(string field, string title, string reason, string action) =>
                    new UrpFinding { pipeline = pipeline, asset = source, renderer = i, field = field, title = title, reason = reason, action = action };
                var mode = data.FindProperty("m_RenderingMode");
                if (mode != null && mode.intValue != 0)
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
                    var f = Renderer("m_Active", name == "DecalRendererFeature" ? "Decals are enabled" : "Screen space ambient occlusion is enabled",
                        name == "DecalRendererFeature" ? "Check the decal technique in the renderer. Disabling this feature removes its decals." :
                        "The occlusion pass uses screen textures. Disabling it removes contact shading.", "Turn off this feature");
                    f.asset = feature;
                    f.feature = j;
                    yield return f;
                }
            }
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

        internal static void Apply(UrpFinding finding, int level)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL || !Levels(finding.pipeline).Contains(level))
                throw new InvalidOperationException("The active Web quality settings changed. Prepare again.");
            if (Inventory.ProfileOverride("BuildProfileQualitySettings"))
                throw new InvalidOperationException("This build profile overrides quality levels. Assign a dedicated Web quality level in the profile, then edit its own pipeline copy in the Inspector.");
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
            Object sourceRenderer = null;
            if (finding.renderer >= 0)
            {
                using var data = new SerializedObject(finding.pipeline);
                var slots = data.FindProperty("m_RendererDataList");
                if (slots == null || finding.renderer >= slots.arraySize) throw new InvalidOperationException("The renderer list changed. Prepare again.");
                sourceRenderer = slots.GetArrayElementAtIndex(finding.renderer).objectReferenceValue;
                if (!sourceRenderer || finding.feature < 0 && sourceRenderer != finding.asset)
                    throw new InvalidOperationException("The selected renderer changed. Prepare again.");
                if (finding.feature >= 0)
                {
                    using var rendererData = new SerializedObject(sourceRenderer);
                    var features = rendererData.FindProperty("m_RendererFeatures");
                    if (features == null || finding.feature >= features.arraySize || features.GetArrayElementAtIndex(finding.feature).objectReferenceValue != finding.asset)
                        throw new InvalidOperationException("The selected renderer feature changed. Prepare again.");
                }
            }
            using (var current = new SerializedObject(finding.asset))
            {
                var property = current.FindProperty(finding.field);
                if (property == null) throw new InvalidOperationException("The selected setting changed. Prepare again.");
                if (property.propertyType == SerializedPropertyType.Boolean ? property.boolValue == (finding.value != 0) : property.intValue == finding.value) return;
            }
            string label = existing.FindPropertyRelative("name").stringValue;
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
            otherPlatforms.Remove("WebGL");
            var exclusions = existing.FindPropertyRelative("excludedTargetPlatforms");
            bool exclusive = otherPlatforms.All(g => Enumerable.Range(0, exclusions.arraySize)
                .Any(i => exclusions.GetArrayElementAtIndex(i).stringValue == g));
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
            try
            {
                var pipeline = AssetDatabase.LoadMainAssetAtPath(Copy(finding.pipeline));
                Object edit = pipeline;
                if (finding.renderer >= 0)
                {
                    using var copy = new SerializedObject(pipeline);
                    var slot = copy.FindProperty("m_RendererDataList").GetArrayElementAtIndex(finding.renderer);
                    var renderer = AssetDatabase.LoadMainAssetAtPath(Copy(slot.objectReferenceValue));
                    slot.objectReferenceValue = renderer;
                    copy.ApplyModifiedPropertiesWithoutUndo();
                    edit = renderer;
                    if (finding.feature >= 0)
                    {
                        using var data = new SerializedObject(renderer);
                        edit = data.FindProperty("m_RendererFeatures").GetArrayElementAtIndex(finding.feature).objectReferenceValue;
                        if (!edit || AssetDatabase.GetAssetPath(edit) != AssetDatabase.GetAssetPath(renderer))
                            throw new InvalidOperationException("This feature is stored separately. Duplicate it in the Web renderer before editing it.");
                    }
                }
                using (var data = new SerializedObject(edit))
                {
                    var field = data.FindProperty(finding.field);
                    if (field == null) throw new InvalidOperationException("Unity changed this setting. Prepare again.");
                    if (field.propertyType == SerializedPropertyType.Boolean) field.boolValue = finding.value != 0;
                    else field.intValue = finding.value;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                if (!exclusive)
                {
                    int last = rows.arraySize;
                    // Append a copy without changing the indices of existing quality levels.
                    rows.InsertArrayElementAtIndex(level);
                    rows.MoveArrayElement(level, last);
                    var clone = rows.GetArrayElementAtIndex(last);
                    var names = new HashSet<string>(QualitySettings.names);
                    string webName = label + " (Web)";
                    for (int n = 2; names.Contains(webName); n++) webName = label + " (Web " + n + ")";
                    clone.FindPropertyRelative("name").stringValue = webName;
                    var excluded = clone.FindPropertyRelative("excludedTargetPlatforms");
                    var others = otherPlatforms.OrderBy(k => k, StringComparer.Ordinal).ToArray();
                    excluded.arraySize = others.Length;
                    for (int i = 0; i < others.Length; i++) excluded.GetArrayElementAtIndex(i).stringValue = others[i];
                    var original = rows.GetArrayElementAtIndex(level).FindPropertyRelative("excludedTargetPlatforms");
                    original.InsertArrayElementAtIndex(original.arraySize);
                    original.GetArrayElementAtIndex(original.arraySize - 1).stringValue = "WebGL";
                    if (groups["WebGL"].intValue == level) groups["WebGL"].intValue = last;
                    level = last;
                }
                rows.GetArrayElementAtIndex(level).FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipeline;
                settings.ApplyModifiedProperties();
                created.Clear();
                AssetDatabase.SaveAssets();
            }
            finally
            {
                foreach (string path in created) AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
