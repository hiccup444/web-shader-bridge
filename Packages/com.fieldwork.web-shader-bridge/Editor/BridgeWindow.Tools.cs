using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed partial class BridgeWindow
    {
        const string Converter = "Resources/PackageManager/BuiltInPackages/com.unity.render-pipelines.core/Editor-PrivateShared/Tools/Converter/ReadonlyMaterialConverter/ReadonlyMaterialConverter.MaterialReferenceChanger.cs";
        readonly SceneComparison comparison = new SceneComparison();
        bool module, setupOpen, revertAvailable, packsOpen;
        string installNote, feedbackText, errorDetails;
        MessageType feedbackType;
        string message
        {
            get => feedbackText;
            set { feedbackText = value; feedbackType = MessageType.Info; errorDetails = null; }
        }

        void ShowError(Exception error)
        {
            message = error.Message;
            feedbackType = MessageType.Error;
            errorDetails = error.ToString();
        }
        RulePack pack;
        readonly List<(PackRule entry, FallbackRule rule, string status)> packRows = new List<(PackRule, FallbackRule, string)>();

        internal static string LongPathNote(string contents, string version, Func<string, bool> exists)
        {
            string path = Path.Combine(contents, Converter);
            if (path.Length < 260 || exists(path)) return null;
            return version.StartsWith("6000.5.", StringComparison.Ordinal)
                ? "A bundled SRP Core file is missing at a long install path. If the Editor reports a missing converter, reinstall Unity and Web Build Support under a short path such as C:\\Unity."
                : "This Editor install path can exceed 259 characters for bundled files. Use a shorter install path if Unity reports missing package files.";
        }

        void ReadSetup()
        {
            ReadPipeline();
            module = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            installNote = Application.platform == RuntimePlatform.WindowsEditor ?
                LongPathNote(EditorApplication.applicationContentsPath, Application.unityVersion, File.Exists) : null;
            setupOpen = !module || EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL || installNote != null;
            revertAvailable = WebFixes.CanRevert;
        }

        void DrawSetup()
        {
            setupOpen = EditorGUILayout.Foldout(setupOpen, "Web setup", true);
            if (!setupOpen) return;
            bool web = EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL;
            EditorGUILayout.LabelField(module ? "Web Build Support installed" : "Web Build Support missing");
            if (!module && GUILayout.Button("How to add Web Build Support"))
                Application.OpenURL("https://docs.unity3d.com/hub/manual/AddModules.html");
            EditorGUILayout.LabelField(web ? "Web build target active" : "Active target: " + EditorUserBuildSettings.activeBuildTarget);
            if (module && !web && GUILayout.Button("Switch to Web")) EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            if (installNote != null) EditorGUILayout.HelpBox(installNote, MessageType.Warning);
            else if (Application.platform == RuntimePlatform.WindowsEditor) EditorGUILayout.LabelField("Editor install path checked");
            if (GUILayout.Button("Check setup again", EditorStyles.linkLabel)) ReadSetup();
        }

        void DrawFixes()
        {
            if (buildScenes.Length == 0)
            {
                EditorGUILayout.HelpBox("No scenes are enabled for Web. Add your scenes in File > Build Profiles before building.", MessageType.Warning);
                if (GUILayout.Button("Open Build Profiles")) EditorApplication.ExecuteMenuItem("File/Build Profiles");
            }
            EditorGUILayout.LabelField("Apply verified shader edits and required Web quality settings. Review changes to appearance separately.", EditorStyles.wordWrappedMiniLabel);
            if (dirtyBuildScenes.Length > 0)
                EditorGUILayout.HelpBox("Save the changes in " + string.Join(", ", dirtyBuildScenes.Select(s => s.name)) + " before checking its materials.", MessageType.Warning);
            var style = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fontSize = 13 };
            if (GUILayout.Button(dirtyBuildScenes.Length == 0 ? "Prepare for Web" : "Save build scenes and prepare", style, GUILayout.Height(32)))
            {
                foreach (var scene in dirtyBuildScenes)
                    if (scene.isDirty && !UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene)) return;
                PrepareProject();
            }
        }

        internal void PrepareProject()
        {
            approvalPreparationId = null;
            try
            {
                if (DirtyBuildScenes().Length > 0)
                    throw new InvalidOperationException("Save the changed build scenes and prepare again.");
                string preparation = Guid.NewGuid().ToString("N");
                message = WebFixes.Apply(() => Audit.Run(Inventory.Scenes(), true, true, !Application.isBatchMode, writeReport: false), out var audit, accepted,
                    Application.isBatchMode ? null : summary => EditorUtility.DisplayDialog("Prepare for Web", summary, "Apply changes", "Cancel"), preparation);
                Run(true, audit);
                if (review != null) approvalPreparationId = preparation;
                if (review != null && review.errors.Count == 0 && pending.Count == 0) MarkPrepared();
            }
            catch (OperationCanceledException) { applied = false; message = "Preparation canceled."; }
            catch (Exception e) { applied = false; ShowError(e); }
            revertAvailable = WebFixes.CanRevert;
        }

        void RevertPreparation()
        {
            try
            {
                WebFixes.Revert();
                accepted.Clear();
                message = "Restored the previous Web settings and material plan.";
                Run(true);
            }
            catch (Exception e) { ShowError(e); }
            revertAvailable = WebFixes.CanRevert;
        }

        void CompareButton(Object asset, FallbackRule rule, string code = null)
        {
            if ((rule == null && code == null) || !GUILayout.Button("Compare in Scene view")) return;
            try { comparison.Show(asset, rule, code); }
            catch (Exception e) { ShowError(e); }
        }

        void CompareEntry(Material material, Shader target, Entry entry)
        {
            if (!entry.convert)
            {
                CompareButton(material, new FallbackRule { fallback = target, properties = entry.properties, keywords = entry.keywords,
                    standardLit = entry.standardLit, standardParticles = entry.standardParticles, legacyDiffuse = entry.legacyDiffuse });
                return;
            }
            if (!GUILayout.Button("Compare in Scene view")) return;
            try
            {
                using var compiler = new WebCompiler(entry.urp);
                string code = compiler.CandidateSource(target, out _, entry.optionalTextures, entry.webOnly);
                if (code == null) throw new InvalidOperationException("The proposed shader changed. Preview the project again.");
                comparison.Show(material, null, code);
            }
            catch (Exception e) { ShowError(e); }
        }

        void ReadPack(string json)
        {
            packRows.Clear();
            pack = RulePacks.Read(json);
            foreach (var item in pack.rules)
            {
                var rule = RulePacks.Resolve(item, BridgeSettings.instance.fallbacks, out string status);
                packRows.Add((item, rule, status));
            }
        }

        void DrawPacks()
        {
            packsOpen = EditorGUILayout.Foldout(packsOpen, "Shareable fallback rules", true);
            if (!packsOpen) return;
            try
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Browse starter rules")) ReadPack(AssetDatabase.LoadAssetAtPath<TextAsset>(RulePacks.Starter).text);
                    if (GUILayout.Button("Open pack..."))
                    {
                        string path = EditorUtility.OpenFilePanel("Open shader rule pack", "", "json");
                        if (path.Length > 0) ReadPack(File.ReadAllText(path));
                    }
                    if (GUILayout.Button("Export shared rules..."))
                    {
                        string json = RulePacks.Export(BridgeSettings.instance.fallbacks);
                        string path = EditorUtility.SaveFilePanel("Export shader rule pack", "", "web-shader-rules.json", "json");
                        if (path.Length > 0) File.WriteAllText(path, json);
                    }
                }
                if (pack == null) return;
                EditorGUILayout.LabelField(pack.name, EditorStyles.boldLabel);
                foreach (var row in packRows)
                {
                    EditorGUILayout.LabelField((string.IsNullOrEmpty(row.entry.sourceFile) ? row.entry.source : row.entry.sourceFile) + " -> " + (string.IsNullOrEmpty(row.entry.targetFile) ? row.entry.target : row.entry.targetFile), EditorStyles.wordWrappedLabel);
                    if (!string.IsNullOrEmpty(row.entry.note)) EditorGUILayout.LabelField(row.entry.note, EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.LabelField(row.status, EditorStyles.wordWrappedMiniLabel);
                    if (row.rule != null && GUILayout.Button("Add shared rule for " + row.rule.shader.name))
                    {
                        var project = BridgeSettings.instance;
                        var current = RulePacks.Resolve(row.entry, project.fallbacks, out string status);
                        if (current == null) throw new InvalidOperationException(status);
                        Undo.RecordObject(project, "Add shared Web shader rule");
                        project.fallbacks.Add(current);
                        project.SaveRules();
                        ReadPack(JsonUtility.ToJson(pack));
                        review = null;
                        assetReview = null;
                        message = "Shared rule added. Preview the project to review affected materials.";
                        break;
                    }
                }
            }
            catch (Exception e) { ShowError(e); }
        }

        internal static string ProblemReport(Audit audit, string scope, string extra = null)
        {
            var builder = new StringBuilder();
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(WebBuild).Assembly);
            builder.AppendLine("This report includes asset, scene and material names. Review it before sharing.");
            builder.AppendLine("Web Shader Bridge " + package?.version);
            builder.AppendLine("Unity " + Application.unityVersion + " | " + Application.platform + " | " + EditorUserBuildSettings.activeBuildTarget);
            var profile = BuildProfile.GetActiveBuildProfile();
            builder.AppendLine("Build profile: " + (profile ? AssetDatabase.GetAssetPath(profile) : "Platform default"));
            foreach (var pipeline in Inventory.WebPipelines())
                builder.AppendLine(pipeline ? "Web pipeline: " + AssetDatabase.GetAssetPath(pipeline) + " (" +
                    UnityEditor.PackageManager.PackageInfo.FindForAssembly(pipeline.GetType().Assembly)?.version + ")" : "Web pipeline: Built-in");
            builder.AppendLine("Scope: " + scope);
            builder.AppendLine("Web scenes: " + string.Join(", ", Inventory.Scenes()));
            if (audit != null)
            {
                builder.AppendLine(audit.Text);
                foreach (var item in audit.qualityFindings) builder.AppendLine(item.title + " - " + item.reason);
                foreach (var issue in audit.graphIssues) builder.AppendLine(issue.message);
                foreach (string item in audit.projectorSetup) builder.AppendLine(item);
            }
            else builder.AppendLine("No completed scan.");
            if (!string.IsNullOrEmpty(extra)) builder.AppendLine(extra);
            string reportText = builder.ToString();
            foreach (var root in new[] { Directory.GetCurrentDirectory(), EditorApplication.applicationContentsPath, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })
                if (!string.IsNullOrEmpty(root))
                    reportText = System.Text.RegularExpressions.Regex.Replace(reportText,
                        System.Text.RegularExpressions.Regex.Escape(root.Replace('\\', '/')).Replace("/", @"[\\/]"), "<local>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return reportText;
        }

        void ExportProblem()
        {
            if (!GUILayout.Button("Report a problem...")) return;
            string path = EditorUtility.SaveFilePanel("Save a report to attach to an issue", "", "web-shader-bridge-report.txt", "txt");
            if (path.Length == 0) return;
            try
            {
                if (errorDetails == null && !inspected && review == null && module && EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL) Run(true);
                string extra = module ? "Web Build Support installed." : "Web Build Support missing.";
                if (installNote != null) extra += "\n" + installNote;
                if (review == null && assetReview == null && report.Length > 0) extra += "\n" + report;
                if (errorDetails != null && errorDetails != report) extra += "\n" + errorDetails;
                string result = ProblemReport(inspected ? assetReview : review, inspected ? AssetDatabase.GetAssetPath(inspected) : "Project", extra);
                File.WriteAllText(path, result);
                message = "Report saved. Review the asset, scene and material names before sharing.";
            }
            catch (Exception e) { ShowError(e); }
        }
    }
}
