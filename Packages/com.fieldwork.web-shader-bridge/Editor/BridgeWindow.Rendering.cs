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
            if (audit.errors.Any(e => e.Contains("HDRenderPipeline")))
            {
                EditorGUILayout.HelpBox("Assign a URP pipeline for each Web quality level, then migrate the affected materials and scan again.", MessageType.Warning);
                if (GUILayout.Button("Open Quality settings")) SettingsService.OpenProjectSettings("Project/Quality");
                if (GUILayout.Button("Open Graphics settings")) SettingsService.OpenProjectSettings("Project/Graphics");
                if (GUILayout.Button("Open Unity's HDRP to URP guide")) Application.OpenURL(UrpSettings.MigrationGuide);
            }
            if (audit.lighting.Count != 0) EditorGUILayout.LabelField("Scene lighting", EditorStyles.boldLabel);
            foreach (string item in audit.lighting) EditorGUILayout.HelpBox(item, MessageType.Warning);
            if (!string.IsNullOrEmpty(settingMessage)) EditorGUILayout.HelpBox(settingMessage, MessageType.Warning);
            var incompatible = audit.qualityFindings.Where(f => f.webIncompatible).ToArray();
            if (incompatible.Length != 0) EditorGUILayout.LabelField("Effects unavailable on WebGL 2", EditorStyles.boldLabel);
            foreach (var item in incompatible) DrawFinding(item);
            if (audit.projectorSetup.Count > 0) EditorGUILayout.LabelField("Projector visibility", EditorStyles.boldLabel);
            foreach (string setup in audit.projectorSetup.OrderBy(s => s)) EditorGUILayout.LabelField(setup, EditorStyles.wordWrappedLabel);
            var risks = audit.qualityFindings.Where(f => f.issues.Length != 0).ToArray();
            if (risks.Length != 0) EditorGUILayout.LabelField("Likely to break on affected browsers", EditorStyles.boldLabel);
            foreach (var item in risks) DrawFinding(item);
            if (audit.graphIssues.Any(i => i.blocking)) EditorGUILayout.LabelField("Required for this build", EditorStyles.boldLabel);
            DrawGraphIssues(audit.graphIssues.Where(i => i.blocking));
            if (audit.graphIssues.Any(i => !i.blocking)) EditorGUILayout.LabelField("Check these camera draws", EditorStyles.boldLabel);
            DrawGraphIssues(audit.graphIssues.Where(i => !i.blocking));
            var options = audit.qualityFindings.Where(f => f.issues.Length == 0 && !f.webIncompatible).ToArray();
            if (options.Length != 0)
            {
                showOptions = EditorGUILayout.Foldout(showOptions, "Optional speedups (" + options.Length + ")", true);
                if (showOptions) foreach (var item in options) DrawFinding(item);
            }
            else if (incompatible.Length == 0 && risks.Length == 0 && audit.projectorSetup.Count == 0 && audit.graphIssues.Count == 0 && audit.lighting.Count == 0 && audit.errors.Count == 0 && !inspected)
                EditorGUILayout.LabelField("No rendering settings need review.", EditorStyles.wordWrappedLabel);
        }

        void DrawGraphIssues(IEnumerable<GraphIssue> issues)
        {
            foreach (var graph in issues.GroupBy(i => (i.graph, i.material, i.texture)))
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
        }

        void DrawFinding(UrpFinding item)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(item.title, EditorStyles.boldLabel);
                EditorGUILayout.LabelField(item.reason, EditorStyles.wordWrappedLabel);
                foreach (var issue in item.issues)
                    if (GUILayout.Button("Unity issue " + issue.id, EditorStyles.linkLabel)) Application.OpenURL(issue.url);
                if (item.pipeline) DrawSettingAction(item);
                if (GUILayout.Button("Inspect " + item.asset.name, EditorStyles.linkLabel)) Selection.activeObject = item.asset;
            }
        }

        void DrawSettingAction(UrpFinding finding)
        {
            var levels = UrpSettings.Levels(finding.pipeline);
            if (levels.Length == 0) return;
            tiers.TryGetValue(finding, out int index);
            index = EditorGUILayout.Popup("Web quality", Mathf.Clamp(index, 0, levels.Length - 1), levels.Select(i => QualitySettings.names[i]).ToArray());
            tiers[finding] = index;
            if (!GUILayout.Button(finding.action + " for this Web quality"))
            {
                if (finding.alternative == null || !GUILayout.Button(finding.alternative.action + " for this Web quality")) return;
                finding = finding.alternative;
            }
            string scope = Inventory.ProfileOverride("BuildProfileQualitySettings") ?
                "The edited level will be assigned to " + UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile().name + "." :
                "This changes the Web platform level used by profiles that inherit project settings.";
            if (!EditorUtility.DisplayDialog(finding.title, "Update " + QualitySettings.names[levels[index]] +
                " using a Web copy of " + finding.pipeline.name + "? " + scope, finding.action, "Cancel")) return;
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
