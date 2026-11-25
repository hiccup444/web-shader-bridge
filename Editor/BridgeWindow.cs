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
        string report = "";
        bool rules;
        Material[][] unresolved = Array.Empty<Material[]>();
        readonly HashSet<int> expanded = new HashSet<int>();
        [MenuItem("Tools/Web Shader Bridge")]
        static void Open() => GetWindow<BridgeWindow>("Web Shader Bridge");

        void OnEnable()
        {
            BridgeSettings.instance.hideFlags &= ~HideFlags.NotEditable;
            settings = new SerializedObject(BridgeSettings.instance);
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
            DrawUnresolved();
            rules = EditorGUILayout.Foldout(rules, "Rules and dynamic assets", true);
            if (rules)
            {
                settings.Update();
                EditorGUILayout.PropertyField(settings.FindProperty("fallbacks"), true);
                EditorGUILayout.PropertyField(settings.FindProperty("dynamicRoots"), true);
                EditorGUILayout.PropertyField(settings.FindProperty("guardedCompute"), true);
                if (settings.ApplyModifiedProperties()) { BridgeSettings.instance.SaveRules(); review = null; }
            }
            if (report.Length == 0) EditorGUILayout.HelpBox("Switch to the Web build profile, then scan the project.", MessageType.Info);
            else EditorGUILayout.TextArea(report, EditorStyles.wordWrappedLabel, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }

        void Run(bool preview)
        {
            review = null;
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
            settings.Update();
            var list = settings.FindProperty("fallbacks");
            list.isExpanded = true;
            list.GetArrayElementAtIndex(index).isExpanded = true;
        }
    }
}
