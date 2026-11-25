using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed class BridgeWindow : EditorWindow
    {
        SerializedObject settings;
        Vector2 scroll;
        Audit review;
        Audit assetReview;
        [SerializeField] UnityEngine.Object inspected;
        [SerializeField] bool numbered;
        [SerializeField] int pass;
        string report = "";
        bool rules;
        bool showFallback;
        Material[][] unresolved = Array.Empty<Material[]>();
        readonly HashSet<int> expanded = new HashSet<int>();
        [MenuItem("Tools/Web Shader Bridge")]
        static void Open() => GetWindow<BridgeWindow>("Web Shader Bridge");

        [MenuItem("Assets/Web Shader Bridge/Preview for WebGL 2", true)]
        static bool CanPreviewAsset() => Selection.activeObject is Shader || Selection.activeObject is Material;

        [MenuItem("Assets/Web Shader Bridge/Preview for WebGL 2", false, 2070)]
        static void OpenSelection()
        {
            var window = GetWindow<BridgeWindow>("Web Shader Bridge");
            window.inspected = Selection.activeObject;
            window.numbered = false;
            window.PreviewAsset();
        }

        void OnEnable()
        {
            BridgeSettings.instance.hideFlags &= ~HideFlags.NotEditable;
            settings = new SerializedObject(BridgeSettings.instance);
            if (inspected && EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL) EditorApplication.delayCall += RestorePreview;
        }

        void OnDisable() => EditorApplication.delayCall -= RestorePreview;

        void RestorePreview()
        {
            if (inspected) { PreviewAsset(); Repaint(); }
        }

        void OnGUI()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (GUILayout.Button("Scan", EditorStyles.toolbarButton)) Run(false);
            if (GUILayout.Button("Preview", EditorStyles.toolbarButton)) Run(true);
            using (new EditorGUI.DisabledScope(review == null || review.errors.Count != 0))
                if (GUILayout.Button("Apply", EditorStyles.toolbarButton))
                {
                    try { WebBuild.Apply(review); report = "Applied the reviewed Web material plan.\n\n" + review.Text; }
                    catch (Exception ex) { report = ex.Message; }
                    review = null;
                }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL &&
                BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL) && GUILayout.Button("Switch to Web build target"))
                EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            DrawAsset();
            DrawUnresolved();
            var displayed = inspected ? assetReview : review;
            if (displayed != null)
                foreach (var shader in displayed.primaryOptions.OrderBy(s => s.name, StringComparer.Ordinal))
                {
                    var preferred = BridgeSettings.instance.primaryShaders;
                    bool active = preferred.Contains(shader);
                    if (!GUILayout.Button((active ? "Use the authored fallback for " : "Try the original passes for ") + shader.name)) continue;
                    Undo.RecordObject(BridgeSettings.instance, "Choose Web shader passes");
                    if (active) preferred.Remove(shader); else preferred.Add(shader);
                    BridgeSettings.instance.SaveRules();
                    if (inspected) PreviewAsset(); else Run(true);
                    break;
                }
            if (displayed != null && displayed.webRendererOptions.Count > 1 &&
                GUILayout.Button("Try WebGL-only copies for all " + displayed.webRendererOptions.Count + " affected shaders"))
            {
                Undo.RecordObject(BridgeSettings.instance, "Try WebGL-only shader copies");
                BridgeSettings.instance.webOnlyShaders.AddRange(displayed.webRendererOptions);
                BridgeSettings.instance.SaveRules();
                Run(true);
                displayed = review;
            }
            if (displayed != null && displayed.unclusteredOptions.Count > 1 &&
                GUILayout.Button("Use unclustered Web lighting for all " + displayed.unclusteredOptions.Count + " affected shaders"))
            {
                Undo.RecordObject(BridgeSettings.instance, "Use unclustered Web lighting");
                foreach (var shader in displayed.unclusteredOptions)
                    BridgeSettings.instance.optionalTextures.Add(new OptionalTextureRule { shader = shader, texture = IntegerSamplers.ClusterMask });
                BridgeSettings.instance.SaveRules();
                Run(true);
                displayed = review;
            }
            if (displayed != null)
                foreach (var shader in displayed.webRendererOptions.OrderBy(s => s.name, StringComparer.Ordinal))
                    if (GUILayout.Button("Try a WebGL-only copy of " + shader.name))
                    {
                        Undo.RecordObject(BridgeSettings.instance, "Try WebGL-only shader copy");
                        BridgeSettings.instance.webOnlyShaders.Add(shader);
                        BridgeSettings.instance.SaveRules();
                        if (inspected) PreviewAsset(); else Run(true);
                        break;
                    }
            if (displayed != null)
                foreach (var option in displayed.integerOptions.OrderBy(p => p.shader.name, StringComparer.Ordinal).ThenBy(p => p.texture, StringComparer.Ordinal))
                    if (GUILayout.Button(option.texture == IntegerSamplers.ClusterMask && displayed.unclusteredOptions.Contains(option.shader) ?
                        "Use unclustered Web lighting in " + option.shader.name : "Use zero for " + option.texture + " in " + option.shader.name))
                    {
                        Undo.RecordObject(BridgeSettings.instance, "Use zero for optional Web texture");
                        BridgeSettings.instance.optionalTextures.Add(new OptionalTextureRule { shader = option.shader, texture = option.texture });
                        BridgeSettings.instance.SaveRules();
                        if (inspected) PreviewAsset(); else Run(true);
                        break;
                    }
            rules = EditorGUILayout.Foldout(rules, "Rules and dynamic assets", true);
            if (rules)
            {
                settings.Update();
                EditorGUILayout.PropertyField(settings.FindProperty("fallbacks"), true);
                EditorGUILayout.PropertyField(settings.FindProperty("dynamicRoots"), true);
                EditorGUILayout.PropertyField(settings.FindProperty("guardedCompute"), true);
                EditorGUILayout.PropertyField(settings.FindProperty("optionalTextures"), true);
                EditorGUILayout.PropertyField(settings.FindProperty("webOnlyShaders"), true);
                EditorGUILayout.PropertyField(settings.FindProperty("primaryShaders"), true);
                if (settings.ApplyModifiedProperties()) { BridgeSettings.instance.SaveRules(); review = null; assetReview = null; }
            }
            if (report.Length == 0) EditorGUILayout.HelpBox("Switch to the Web build profile, then scan the project.", MessageType.Info);
            else EditorGUILayout.TextArea(report, EditorStyles.wordWrappedLabel, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }

        void Run(bool preview)
        {
            review = null;
            assetReview = null;
            inspected = null;
            unresolved = Array.Empty<Material[]>();
            try
            {
                var audit = Audit.Run(Inventory.Scenes(), preview, true, true);
                if (preview)
                    unresolved = audit.unresolved.OrderBy(m => AssetDatabase.GetAssetPath(m), StringComparer.Ordinal)
                        .GroupBy(m => m.shader).OrderBy(g => g.Key ? g.Key.name : "", StringComparer.Ordinal)
                        .Select(g => g.ToArray()).ToArray();
                report = (preview ? "Preview" : "Scan") + " - " + audit.errors.Count + " unresolved\n\n" + audit.Text;
                if (preview) review = audit;
            }
            catch (OperationCanceledException) { report = "Scan canceled. The approved plan is still active."; }
            catch (Exception ex) { report = ex.ToString(); }
        }

        void DrawAsset()
        {
            if (!inspected)
            {
                using (new EditorGUI.DisabledScope(!CanPreviewAsset()))
                    if (GUILayout.Button("Try selected shader or material")) OpenSelection();
                return;
            }
            EditorGUILayout.LabelField("Single asset preview", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField(inspected, typeof(UnityEngine.Object), false);
            EditorGUI.BeginChangeCheck();
            numbered = EditorGUILayout.Toggle("Draw by pass index", numbered);
            if (numbered) pass = Mathf.Max(0, EditorGUILayout.IntField("Pass index", pass));
            if (EditorGUI.EndChangeCheck()) { assetReview = null; report = "Preview the selected pass."; }
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Preview asset")) PreviewAsset();
            if (assetReview?.selectedCode != null && GUILayout.Button("Save Web shader copy..."))
            {
                string path = EditorUtility.SaveFilePanelInProject("Save Web shader copy", inspected.name.Split('/').Last() + "-Web",
                    "shader", "Choose a new file for the reviewed shader.");
                if (!string.IsNullOrEmpty(path))
                    try
                    {
                        var shader = ShaderSource.SaveWebCopy(inspected, numbered ? pass : (int?)null, assetReview, path);
                        EditorGUIUtility.PingObject(shader);
                        report = "Saved and verified " + path + "\n\n" + assetReview.Text;
                    }
                    catch (Exception ex) { report = ex.Message; }
            }
            if (GUILayout.Button("Preview project")) Run(true);
            EditorGUILayout.EndHorizontal();
            if (assetReview != null && inspected && EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL)
            {
                if (assetReview.errors.Count == 0)
                {
                    showFallback = EditorGUILayout.Foldout(showFallback, "Fallback options", true);
                    if (!showFallback) return;
                }
                var shader = inspected is Material material ? material.shader : inspected as Shader;
                if (shader && GUILayout.Button("Edit shader fallback")) OpenRule(shader, null);
                if (inspected is Material selected && GUILayout.Button("Edit material fallback")) OpenRule(null, selected);
            }
        }

        void PreviewAsset()
        {
            review = null;
            assetReview = null;
            unresolved = Array.Empty<Material[]>();
            try
            {
                assetReview = Audit.PreviewAsset(inspected, numbered ? pass : (int?)null, true);
                report = assetReview.Text;
            }
            catch (OperationCanceledException) { report = "Shader preview canceled."; }
            catch (Exception ex) { report = ex.Message; }
        }

        void DrawUnresolved()
        {
            if (unresolved.Length == 0) return;
            EditorGUILayout.LabelField("Unresolved in this build", EditorStyles.boldLabel);
            foreach (var group in unresolved)
            {
                if (!group[0]) continue;
                Shader shader = group[0].shader;
                int key = shader ? shader.GetInstanceID() : 0;
                EditorGUILayout.BeginHorizontal();
                bool show = EditorGUILayout.Foldout(expanded.Contains(key), (shader ? shader.name : "Missing shader") + " (" + group.Length + ")", true);
                if (shader && GUILayout.Button("Shader rule", GUILayout.Width(90))) OpenRule(shader, null);
                EditorGUILayout.EndHorizontal();
                if (!show) { expanded.Remove(key); continue; }
                expanded.Add(key);
                foreach (var material in group.Where(m => m))
                {
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button(new GUIContent(material.name, AssetDatabase.GetAssetPath(material)), EditorStyles.linkLabel))
                        EditorGUIUtility.PingObject(material);
                    if (GUILayout.Button("Material rule", GUILayout.Width(90))) OpenRule(null, material);
                    EditorGUILayout.EndHorizontal();
                }
            }
        }

        void OpenRule(Shader shader, Material material)
        {
            var project = BridgeSettings.instance;
            int index = project.fallbacks.FindIndex(r => r != null && (material ? r.material == material : !r.material && r.shader == shader));
            if (index < 0)
            {
                Undo.RecordObject(project, "Add Web shader rule");
                index = project.fallbacks.Count;
                project.fallbacks.Add(new FallbackRule { shader = shader, material = material });
                project.SaveRules();
            }
            rules = true;
            review = null;
            assetReview = null;
            settings.Update();
            var list = settings.FindProperty("fallbacks");
            list.isExpanded = true;
            list.GetArrayElementAtIndex(index).isExpanded = true;
        }
    }
}
