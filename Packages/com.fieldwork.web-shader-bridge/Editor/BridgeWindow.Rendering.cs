using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed partial class BridgeWindow
    {
        readonly Dictionary<UrpFinding, int> tiers = new Dictionary<UrpFinding, int>();
        bool showOptions;
        string settingMessage;

        void DrawProjectFindings(Audit audit)
        {
            if (audit.errors.Any(e => e.Contains("HDRenderPipeline")) && GUILayout.Button("Open Unity's HDRP to URP guide"))
                Application.OpenURL(UrpSettings.MigrationGuide);
            foreach (var graph in audit.graphIssues.GroupBy(i => (i.graph, i.material, i.texture)))
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(graph.Key.graph.name, EditorStyles.boldLabel);
                    foreach (var issue in graph)
                    {
                        EditorGUILayout.LabelField(issue.message, EditorStyles.wordWrappedLabel);
                        if (issue.setting != null) DrawSettingAction(issue.setting);
                        if (GUILayout.Button("Confirm a custom texture provider for this draw"))
                        {
                            Undo.RecordObject(BridgeSettings.instance, "Confirm Web graph texture provider");
                            BridgeSettings.instance.graphTextureProviders.Add(new GraphTextureProvider { graph = issue.graph, material = issue.material, texture = issue.texture,
                                renderer = issue.renderer, camera = issue.camera, pipeline = issue.pipeline });
                            BridgeSettings.instance.SaveRules();
                            RefreshView();
                            GUIUtility.ExitGUI();
                        }
                    }
                }
            }
            if (!string.IsNullOrEmpty(settingMessage)) EditorGUILayout.HelpBox(settingMessage, MessageType.Warning);
            if (audit.qualityFindings.Count == 0)
            {
                if (audit.graphIssues.Count == 0 && !inspected) EditorGUILayout.LabelField("No rendering settings need review.", EditorStyles.wordWrappedLabel);
                return;
            }
            showOptions = EditorGUILayout.Foldout(showOptions, "Optional performance settings (" + audit.qualityFindings.Count + ")", true);
            if (!showOptions) return;
            foreach (var item in audit.qualityFindings)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(item.title, EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(item.reason, EditorStyles.wordWrappedLabel);
                    if (item.pipeline) DrawSettingAction(item);
                    if (GUILayout.Button("Inspect " + item.asset.name, EditorStyles.linkLabel)) Selection.activeObject = item.asset;
                }
            }
        }

        void DrawSettingAction(UrpFinding finding)
        {
            var levels = UrpSettings.Levels(finding.pipeline);
            if (levels.Length == 0) return;
            tiers.TryGetValue(finding, out int index);
            index = EditorGUILayout.Popup("Web quality", Mathf.Clamp(index, 0, levels.Length - 1), levels.Select(i => QualitySettings.names[i]).ToArray());
            tiers[finding] = index;
            if (!GUILayout.Button(finding.action + " for this Web quality")) return;
            if (!EditorUtility.DisplayDialog(finding.title, "Update " + QualitySettings.names[levels[index]] +
                " for Web using a copy of " + finding.pipeline.name + "? Shared quality levels get a separate Web level.", finding.action, "Cancel")) return;
            try
            {
                UrpSettings.Apply(finding, levels[index]);
                settingMessage = null;
                tiers.Clear();
                RefreshView();
            }
            catch (Exception ex) { settingMessage = ex.Message; }
            GUIUtility.ExitGUI();
        }

        void RefreshView()
        {
            if (inspected) PreviewAsset(); else Prepare();
        }
    }
}
