using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed partial class BridgeWindow
    {
        readonly Dictionary<(Material, bool), Shader[]> suggestions = new Dictionary<(Material, bool), Shader[]>();
        readonly Dictionary<Material, string> accepted = new Dictionary<Material, string>();
        string approvalPreparationId;
        (string hash, string identity) reviewedPlan;
        List<Entry> pending = new List<Entry>();
        Material[] earlierStandard = Array.Empty<Material>();
        bool showEarlierStandard, showSafe;
        string changeSearch = "";
        (Entry entry, Material material, Shader target)[][] pendingGroups = Array.Empty<(Entry, Material, Shader)[]>();
        Shader expandedShader;
        int changePage;
        bool showMaterialProblem;
        string expandedProjectIssue;
        Entry[] safeEntries = Array.Empty<Entry>();
        Material choosing;
        Shader[] choices = Array.Empty<Shader>();
        bool isPreview, applied, advanced, details, showMappings;
        (int original, int copies, int review) counts;
        int destination, page, approvalPage, section;
        string materialSearch = "";
        Material[] visibleMaterials = Array.Empty<Material>();
        Material[][] filteredGroups = Array.Empty<Material[]>();
        Material[] expandedGroup;
        int materialPage;
        Material expandedMaterial;
        bool showUses;
        const int PageSize = 10;

        void DrawWorkspace()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            using (new EditorGUILayout.VerticalScope(new GUIStyle { padding = new RectOffset(12, 12, 10, 12) }, GUILayout.Width(Mathf.Max(220, position.width - 32))))
            {
                EditorGUILayout.Space(2);
                GUILayout.Label(inspected ? inspected.name : "Web Shader Bridge", new GUIStyle(EditorStyles.boldLabel) { fontSize = 18, wordWrap = true });
                EditorGUILayout.LabelField("Build target", EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL ? "Web" : EditorUserBuildSettings.activeBuildTarget.ToString());
                EditorGUILayout.LabelField("Web render pipeline", pipelineLabel, EditorStyles.wordWrappedLabel);
                EditorGUILayout.Space();
                DrawSetup();
                DrawNewRule();
                if (!inspected && review == null && !string.IsNullOrEmpty(lastReview))
                    EditorGUILayout.LabelField(lastReview + ". Prepare again for current results.", EditorStyles.wordWrappedMiniLabel);
                if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL && module)
                {
                    if (!inspected)
                    {
                        DrawFixes();

                        if (review != null && !stale)
                        {
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                Count("Compatible", counts.original);
                                Count("Web copies", counts.copies);
                                Count("Need review", counts.review);
                            }
                            EditorGUILayout.Space(4);
                            int risks = review.qualityFindings.Count(f => f.issues.Length != 0 || f.webIncompatible) + review.lighting.Count + review.graphIssues.Count(i => i.blocking);
                            if (ReadyToBuild)
                            {
                                EditorGUILayout.HelpBox(risks == 0 ? "Material checks passed. Build and run to check rendering in your browser." :
                                    "Material checks passed. Review the Web rendering settings before testing in your browser.", risks == 0 ? MessageType.Info : MessageType.Warning);
                                if (risks > 0 && section != 1 && GUILayout.Button("Review rendering settings")) section = 1;
                            }
                            section = GUILayout.Toolbar(section, new[] { "Materials", risks == 0 ? "Rendering settings" : "Rendering settings (" + risks + " to review)" });
                            EditorGUILayout.Space();
                            if (section == 0)
                            {
                                DrawIssues();
                                if (isPreview)
                                {
                                    if (safeEntries.Length > 0) showSafe = EditorGUILayout.Foldout(showSafe, "Verified renderer fixes (" + safeEntries.Length + ")", true);
                                    if (showSafe)
                                        foreach (var item in safeEntries)
                                        {
                                            var material = item.material.Load<Material>();
                                            if (!material) continue;
                                            EditorGUILayout.LabelField(material.name);
                                            CompareEntry(material, item.shader.Load<Shader>(), item);
                                        }
                                    DrawStandardUpgrades();
                                }
                                if (isPreview && pending.Count != 0) DrawChanges();
                                if (review.errors.Count == 0 && pending.Count == 0 && !applied)
                                    EditorGUILayout.LabelField("No material decisions are pending.", EditorStyles.wordWrappedLabel);
                            }
                            else DrawProjectFindings(review);
                        }
                    }
                    DrawAsset();
                }
                if (!string.IsNullOrEmpty(report) && review == null && assetReview == null && errorDetails == null)
                    EditorGUILayout.HelpBox(report.Split('\n')[0], MessageType.Info);
                if (assetReview != null)
                {
                    if (assetReview.particlePreview != null) EditorGUILayout.HelpBox(assetReview.particlePreview, MessageType.Info);
                    if (assetReview.errors.Count == 0 && assetReview.selectedResult != null)
                        EditorGUILayout.HelpBox(assetReview.selectedResult, MessageType.Info);
                    foreach (string setup in assetReview.projectorSetup.OrderBy(s => s)) EditorGUILayout.HelpBox(setup, MessageType.Info);
                    if (assetReview.errors.Count != 0)
                    {
                        string issue = assetReview.errors[0];
                        string explanation = assetReview.graphIssues.Any() ? assetReview.graphIssues.First().message :
                            issue.Contains("could not generate its shader") ? "Unity could not import this Shader Graph. Open it to repair the failing node or missing dependency." :
                            EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL ? MaterialReason(issue) : ShortReason(issue);
                        EditorGUILayout.HelpBox(explanation, MessageType.Warning);
                    }
                    if (assetReview.graphIssues.Count != 0) EditorGUILayout.LabelField("This asset preview uses the default Web camera. Prepare the project to check its scene cameras.", EditorStyles.wordWrappedMiniLabel);
                    DrawProjectFindings(assetReview);
                }
                EditorGUILayout.Space();
                if (!inspected && module && EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL)
                {
                    bool ready = ReadyToBuild;
                    if (!ready && !stale && review != null && (review.errors.Count > 0 || pending.Count > 0))
                        EditorGUILayout.LabelField("Resolve the remaining findings to enable Build and Run.", EditorStyles.wordWrappedMiniLabel);
                    if (stale) EditorGUILayout.HelpBox("The project changed. Prepare again before building.", MessageType.Warning);
                    using (new EditorGUI.DisabledScope(!ready))
                        if (GUILayout.Button("Build and Run Web", GUILayout.Height(28)))
                        {
                            if (!EditorApplication.ExecuteMenuItem("File/Build And Run"))
                                EditorApplication.ExecuteMenuItem("File/Build Profiles");
                            GUIUtility.ExitGUI();
                        }
                    if (revertAvailable && GUILayout.Button("Revert last preparation", EditorStyles.linkLabel)) RevertPreparation();
                }
                if (!string.IsNullOrEmpty(message))
                {
                    EditorGUILayout.HelpBox(message, feedbackType);
                    if (errorDetails != null && GUILayout.Button("Copy error details")) EditorGUIUtility.systemCopyBuffer = errorDetails;
                }
                advanced = EditorGUILayout.Foldout(advanced, "Advanced options", true);
                if (advanced)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Scan")) Run(false);
                        if (GUILayout.Button("Preview")) Run(true);
                        using (new EditorGUI.DisabledScope(!isPreview || review == null || review.errors.Count != 0 || stale))
                            if (GUILayout.Button("Apply")) Save();
                    }
                    DrawAdvanced();
                    DrawPacks();
                    ExportProblem();
                }
                if (report.Length != 0)
                {
                    details = EditorGUILayout.Foldout(details, "Compiler details", true);
                    if (details)
                    {
                        if (GUILayout.Button("Copy report")) EditorGUIUtility.systemCopyBuffer = report;
                        EditorGUILayout.TextArea(report, EditorStyles.wordWrappedLabel);
                    }
                }
            }
            EditorGUILayout.EndScrollView();
        }

        static void Count(string label, int count)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandWidth(true)))
            {
                var number = new GUIStyle(EditorStyles.boldLabel) { fontSize = 20 };
                if (count > 0 && EditorGUIUtility.isProSkin)
                    number.normal.textColor = label == "Compatible" ? new Color(.65f, .84f, .64f) :
                        label == "Web copies" ? new Color(.64f, .8f, .96f) : new Color(1f, .81f, .51f);
                GUILayout.Label(count.ToString(), number, GUILayout.MinWidth(0), GUILayout.Height(24));
                GUILayout.Label(label, EditorStyles.miniLabel, GUILayout.MinWidth(0));
            }
        }

        internal static string ShortReason(string issue)
        {
            var lines = issue.Split('\n').Where(s => s.Trim().Length != 0 && !s.StartsWith("Used by ", StringComparison.Ordinal)).ToArray();
            if (lines.Length > 0 && lines[0].StartsWith("Variant in ", StringComparison.Ordinal)) return lines[0];
            return lines.Length > 1 && (lines[0].Contains("Assets/") || lines[0].Contains("Packages/")) ? lines[1] : lines.FirstOrDefault() ?? issue;
        }

        void Prepare(Material approvedMaterial = null, Shader approvedTarget = null)
        {
            string preparation = approvalPreparationId;
            Run(true);
            if (approvedMaterial && approvedTarget && review != null && !review.unresolved.Contains(approvedMaterial))
            {
                approvalPreparationId = preparation;
                var entry = review.recipe.entries.SingleOrDefault(e => !e.convert && e.material.Key == AssetKey.Of(approvedMaterial).Key &&
                    e.shader.Load<Shader>() == approvedTarget);
                if (entry != null) accepted[approvedMaterial] = JsonUtility.ToJson(entry);
                pending = WebPreparation.NeedsReview(review, accepted);
                GroupChanges();
                counts = WebPreparation.Counts(review, pending);
            }
            if (review != null && review.errors.Count == 0 && pending.Count == 0) Save();
        }

        void Save()
        {
            try
            {
                RequireCurrentReview();
                var validated = WebBuild.ValidateReview(review);
                WebFixes.ApplyReviewed(validated, () => WebBuild.WritePlan(validated), reviewedPlan, approvalPreparationId);
                reviewedPlan = WebFixes.PlanIdentity();
                message = null;
                MarkPrepared();
                pending.Clear();
                counts = WebPreparation.Counts(review, pending);
            }
            catch (Exception ex) { review = null; applied = false; report = ex.ToString(); ShowError(ex); }
            finally { revertAvailable = WebFixes.CanRevert; }
        }

        void DrawIssues()
        {
            var materials = visibleMaterials;
            var materialMessages = new HashSet<string>(review.problems.Values);
            foreach (string issue in review.errors.Where(e => !materialMessages.Contains(e)))
            {
                EditorGUILayout.HelpBox(ShortReason(issue), MessageType.Error);
                if (issue.Contains("\n"))
                {
                    bool open = EditorGUILayout.Foldout(expandedProjectIssue == issue, "Issue details", true);
                    if (open)
                    {
                        expandedProjectIssue = issue;
                        EditorGUILayout.LabelField(issue, EditorStyles.wordWrappedLabel);
                    }
                    else if (expandedProjectIssue == issue) expandedProjectIssue = null;
                }
                if (issue.Contains("HDRenderPipeline") && GUILayout.Button("Open the HDRP to URP migration guide"))
                    Application.OpenURL(UrpSettings.MigrationGuide);
            }
            foreach (string note in review.effectNotes) EditorGUILayout.HelpBox(note, MessageType.Info);
            if (unresolved.Length == 0) return;
            EditorGUILayout.LabelField("Materials that need attention", EditorStyles.boldLabel);
            if (unresolved.Length > 1 || unresolved[0].Length > 1 || materialSearch.Length > 0)
            {
                string search = EditorGUILayout.TextField("Find material or shader", materialSearch);
                if (search != materialSearch) { materialSearch = search; FilterMaterials(); materials = visibleMaterials; }
            }
            if (materials.Length == 0) { EditorGUILayout.LabelField("No matching materials."); return; }
            if (materials.Length > 1 && GUILayout.Button("Select matching materials in Project", EditorStyles.linkLabel))
                Selection.objects = materials;
            foreach (var group in filteredGroups.Skip(page * PageSize).Take(PageSize))
            {
                if (group.Length == 1) { DrawIssueMaterial(group[0], materials.Length == 1); continue; }
                var shader = group[0].shader;
                bool open = EditorGUILayout.Foldout(expandedGroup == group, (shader ? shader.name : "Missing shader") + " (" + group.Length + " materials)", true);
                if (!open) { if (expandedGroup == group) expandedGroup = null; continue; }
                if (expandedGroup != group) { expandedGroup = group; materialPage = 0; }
                if (shader && GUILayout.Button("Edit shared shader rule")) OpenRule(shader, null);
                foreach (var material in group.Skip(materialPage * PageSize).Take(PageSize)) DrawIssueMaterial(material, false);
                PageControls(ref materialPage, group.Length, "materials");
            }
            PageControls(ref page, filteredGroups.Length, "shaders");
        }

        static void PageControls(ref int index, int length, string label)
        {
            if (length <= PageSize) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(index == 0)) if (GUILayout.Button("Previous " + label)) index--;
                GUILayout.Label((index + 1) + " / " + ((length + PageSize - 1) / PageSize));
                using (new EditorGUI.DisabledScope((index + 1) * PageSize >= length)) if (GUILayout.Button("Next " + label)) index++;
            }
        }

        void DrawIssueMaterial(Material material, bool single)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var thumbnail = AssetPreview.GetAssetPreview(material) ?? AssetPreview.GetMiniThumbnail(material);
                    GUILayout.Label(thumbnail, GUILayout.Width(40), GUILayout.Height(40));
                    using (new EditorGUILayout.VerticalScope())
                    {
                        if (GUILayout.Button(material.name, EditorStyles.linkLabel)) EditorGUIUtility.PingObject(material);
                        EditorGUILayout.LabelField(material.shader ? material.shader.name : "Missing shader", EditorStyles.wordWrappedMiniLabel);
                    }
                }
                review.problems.TryGetValue(material, out var problem);
                bool graphImport = problem != null && (problem.Contains("could not generate its shader") || problem.Contains("magenta error shader"));
                string reason = graphImport ? "Unity could not import this Shader Graph. Open it to repair the missing input or node." :
                    review.graphIssues.Any(g => g.blocking && g.material == material) ? "This material needs a texture from the camera." :
                    !material.shader ? "Assign a shader to this material." : MaterialReason(problem);
                EditorGUILayout.LabelField(reason, EditorStyles.wordWrappedLabel);
                bool expanded = expandedMaterial == material || single;
                if (!expanded && GUILayout.Button("Review fix"))
                {
                    expandedMaterial = material;
                    choosing = null;
                    showUses = false;
                    showMaterialProblem = false;
                    expanded = true;
                }
                if (!expanded) return;
                if (!string.IsNullOrEmpty(problem))
                {
                    showMaterialProblem = EditorGUILayout.Foldout(showMaterialProblem, "Why this material needs a fix", true);
                    if (showMaterialProblem) EditorGUILayout.SelectableLabel(problem, EditorStyles.wordWrappedLabel,
                        GUILayout.Height(EditorStyles.wordWrappedLabel.CalcHeight(new GUIContent(problem), Mathf.Max(160, position.width - 72))));
                }
                showUses = EditorGUILayout.Foldout(showUses, "Where this material is used", true);
                if (showUses)
                    foreach (string use in review.SourcesFor(material))
                    {
                        var asset = AssetDatabase.LoadMainAssetAtPath(use);
                        if (asset)
                        {
                            if (GUILayout.Button(use, EditorStyles.linkLabel)) EditorGUIUtility.PingObject(asset);
                        }
                        else EditorGUILayout.LabelField(use, EditorStyles.wordWrappedMiniLabel);
                    }
                if (graphImport && GUILayout.Button("Open Shader Graph")) AssetDatabase.OpenAsset(material.shader);
                if (review.graphIssues.Any(i => i.blocking && i.material == material))
                {
                    if (GUILayout.Button("Review the missing camera texture")) section = 1;
                }
                else if (review.IsUrp && material.shader && !review.ProjectorDraw(material)) DrawSuggestion(material);
                if (GUILayout.Button("Edit fallback rule", EditorStyles.linkLabel)) { advanced = true; OpenRule(null, material); }
            }
        }

        void FilterMaterials()
        {
            string query = materialSearch.Trim();
            visibleMaterials = unresolved.SelectMany(group => group).Where(m => m && (query.Length == 0 ||
                m.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.shader && m.shader.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                AssetDatabase.GetAssetPath(m).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
            filteredGroups = visibleMaterials.GroupBy(m => m.shader).Select(g => g.ToArray()).ToArray();
            expandedGroup = null;
            page = 0;
        }

        static string MaterialReason(string problem)
        {
            if (string.IsNullOrEmpty(problem)) return "This material needs a Web replacement.";
            if (problem.Contains("DecalScreenSpaceProjector")) return "This projector needs a URP decal material with a Screen Space projector pass.";
            if (problem.Contains("GrabPass")) return "This shader reads the screen with GrabPass. URP needs a scene-color effect or a replacement.";
            if (problem.Contains("geometry or tessellation")) return "This shader creates geometry on the GPU. WebGL 2 needs a mesh or a raster replacement.";
            if (problem.IndexOf("open include", StringComparison.OrdinalIgnoreCase) >= 0) return "A shader include is missing. Restore the file or choose a Web replacement.";
            if (problem.Contains("drawable") || problem.Contains("color pass")) return "The selected Web renderer cannot draw a surface with this shader.";
            return "Unity could not verify this material for Web. Review a replacement or inspect the compiler details.";
        }

        void DrawSuggestion(Material material, bool? particleContext = null)
        {
            if (choosing != material)
            {
                bool particles = particleContext ?? (review != null && review.ParticleDraw(material));
                if (!suggestions.TryGetValue((material, particles), out var targets)) suggestions[(material, particles)] = targets = FallbackSuggestions.Targets(material, particles);
                if (targets.Length != 0 && GUILayout.Button("Review " + targets[0].name.Replace("Universal Render Pipeline/", "URP/") + " replacement..."))
                {
                    choosing = material;
                    choices = targets;
                    showMappings = false;
                    destination = 0;
                }
                return;
            }
            if (FallbackSuggestions.BuiltInMaterial(material) && !StandardParticles.IsVertexLit(material))
            {
                EditorGUILayout.LabelField("This material uses a Built-in shader. Unity's converter can upgrade the source material for every platform.", EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button("Open Unity's Render Pipeline Converter"))
                    EditorApplication.ExecuteMenuItem("Window/Rendering/Render Pipeline Converter");
            }
            if (choices.Length == 0) return;
            int previous = destination;
            destination = EditorGUILayout.Popup("Web replacement", destination, choices.Select(s => s.name.Replace("Universal Render Pipeline/", "")).ToArray());
            if (previous != destination) comparison.Dispose();
            var rule = FallbackSuggestions.Suggest(material, choices[destination]);
            if (StandardParticles.IsSource(material) && (!StandardParticles.ValidMode(material) || StandardParticles.Mode(material) == 5 && !rule.standardParticles))
            {
                string reason = StandardParticles.ValidMode(material) ? "Choose the matching URP particle shader to keep subtractive blending, or assign a custom replacement." :
                    StandardParticles.Description(material);
                EditorGUILayout.HelpBox(reason, MessageType.Warning);
                if (GUILayout.Button("Choose a custom Web replacement")) OpenRule(null, material);
                return;
            }
            if (rule.legacyDiffuse) EditorGUILayout.LabelField(LegacyDiffuse.Description(material), EditorStyles.wordWrappedLabel);
            else if (rule.standardParticles) EditorGUILayout.LabelField(StandardParticles.Description(material), EditorStyles.wordWrappedLabel);
            else if (rule.standardLit) EditorGUILayout.LabelField(StandardLit.Description(material), EditorStyles.wordWrappedLabel);
            else if (StandardLit.Supports(material, choices[destination]))
                EditorGUILayout.HelpBox("This material has a custom Standard mode. Choose a rendering mode in its Inspector to translate the surface settings.", MessageType.Warning);
            EditorGUILayout.LabelField("The replacement can change the look. Check transparency, lighting and particles in the player.", EditorStyles.wordWrappedMiniLabel);
            string maps = string.Join(", ", rule.properties.Select(p => p.from == p.to ? p.from : p.from + " to " + p.to)
                .Concat(rule.keywords.Select(k => k.to)));
            if (maps.Length != 0)
            {
                showMappings = EditorGUILayout.Foldout(showMappings, "Properties and keywords to copy", true);
                if (showMappings) EditorGUILayout.LabelField(maps, EditorStyles.wordWrappedMiniLabel);
            }
            CompareButton(material, rule);
            if (GUILayout.Button("Use " + choices[destination].name.Replace("Universal Render Pipeline/", "URP/") + " on Web"))
            {
                rule.alwaysUseOnWeb = true;
                UseReplacement(material, rule);
                GUIUtility.ExitGUI();
            }
        }

        void DrawStandardUpgrades()
        {
            if (earlierStandard.Length == 0) return;
            showEarlierStandard = EditorGUILayout.Foldout(showEarlierStandard, "Upgrade earlier material replacements (" + earlierStandard.Length + ")", true);
            if (!showEarlierStandard) return;
            foreach (var material in earlierStandard) DrawEarlierMapping(material);
        }

        void DrawEarlierMapping(Material material)
        {
            var current = FallbackSuggestions.EarlierMapping(material, BridgeSettings.instance.fallbacks);
            if (current == null) return;
            bool particle = StandardParticles.IsSource(material);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(material.name, EditorStyles.boldLabel);
                if (LegacyDiffuse.CanUpgrade(material, current.fallback))
                {
                    EditorGUILayout.LabelField(LegacyDiffuse.Description(material), EditorStyles.wordWrappedLabel);
                    if (!LegacyDiffuse.CanKeepOverrides(material, current))
                    {
                        EditorGUILayout.LabelField("An earlier mapping controls the surface keywords or uses a property that Simple Lit cannot carry over.", EditorStyles.wordWrappedLabel);
                        if (GUILayout.Button("Review custom mapping")) OpenRule(current.material ? null : current.shader, current.material ? material : null);
                        return;
                    }
                    EditorGUILayout.LabelField("Switch the Web copy to Simple Lit and recalculate opacity, depth writes and blending.", EditorStyles.wordWrappedMiniLabel);
                    CompareButton(material, FallbackSuggestions.UpgradeStandard(material, current));
                    if (!GUILayout.Button("Use Simple Lit surface settings on Web")) return;
                    UseReplacement(material, FallbackSuggestions.UpgradeStandard(material, current));
                    GUIUtility.ExitGUI();
                    return;
                }
                EditorGUILayout.LabelField("This Web replacement uses the earlier property mapping. " +
                    (particle ? StandardParticles.Description(material) : StandardLit.Description(material)), EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField(particle ? "Use the source particle settings for this Web replacement." :
                    "Use the Standard material's surface mode, workflow and smoothness in place of any earlier mappings for those settings.", EditorStyles.wordWrappedMiniLabel);
                CompareButton(material, FallbackSuggestions.UpgradeStandard(material, current));
                if (!GUILayout.Button(particle ? "Use particle settings on Web" : "Use Standard surface settings on Web")) return;
                UseReplacement(material, FallbackSuggestions.UpgradeStandard(material, current));
                GUIUtility.ExitGUI();
            }
        }

        void UseReplacement(Material material, FallbackRule rule)
        {
            var project = BridgeSettings.instance;
            var existing = project.fallbacks.Where(r => r != null && r.material == material).ToArray();
            if (existing.Length > 1)
            {
                OpenRule(null, material);
                return;
            }
            Undo.RecordObject(project, "Choose Web material replacement");
            if (existing.Length == 1) project.fallbacks[project.fallbacks.IndexOf(existing[0])] = rule;
            else project.fallbacks.Add(rule);
            project.SaveRules();
            choosing = null;
            if (inspected) PreviewAsset();
            else Prepare(material, rule.fallback);
        }

        void GroupChanges()
        {
            string query = changeSearch.Trim();
            pendingGroups = pending.Select(e => (entry: e, material: e.material.Load<Material>(), target: e.shader.Load<Shader>()))
                .Where(r => r.material && r.target && (query.Length == 0 ||
                    r.material.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    r.target.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    r.material.shader && r.material.shader.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    AssetDatabase.GetAssetPath(r.material).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
                .GroupBy(r => r.material.shader).OrderBy(g => g.Key ? g.Key.name : "", StringComparer.Ordinal)
                .Select(g => g.OrderBy(r => r.material.name, StringComparer.Ordinal).ToArray()).ToArray();
            approvalPage = changePage = 0;
        }

        void DrawChanges()
        {
            EditorGUILayout.LabelField("Review changes to appearance (" + pending.Count + ")", EditorStyles.boldLabel);
            if (pending.Count > 1 || changeSearch.Length != 0)
            {
                string search = EditorGUILayout.TextField("Find proposed changes", changeSearch);
                if (search != changeSearch) { changeSearch = search; GroupChanges(); }
            }
            if (pendingGroups.Length == 0) EditorGUILayout.LabelField("No matching changes.");
            foreach (var group in pendingGroups.Skip(approvalPage * PageSize).Take(PageSize))
            {
                var shader = group[0].material.shader;
                if (group.Length > 1)
                {
                    string label = (shader ? shader.name : "Missing shader") + " (" + group.Length + " materials)";
                    bool open = EditorGUILayout.Foldout(expandedShader == shader, label, true);
                    if (!open) { if (expandedShader == shader) expandedShader = null; continue; }
                    if (expandedShader != shader) { expandedShader = shader; changePage = 0; }
                    if (GUILayout.Button("Select these materials in Project", EditorStyles.linkLabel))
                        Selection.objects = group.Select(r => r.material).ToArray();
                }
                var displayed = group.Skip(group.Length > 1 ? changePage * PageSize : 0).Take(PageSize).ToArray();
                foreach (var row in displayed)
                {
                    EditorGUILayout.LabelField(row.material.name, (row.entry.convert ? "Use an edited Web copy of " : "Replace with ") + row.target.name, EditorStyles.wordWrappedLabel);
                    CompareEntry(row.material, row.target, row.entry);
                    if (GUILayout.Button("Approve for " + row.material.name)) ApproveChanges(new[] {row.entry});
                }
                if (displayed.Length > 1 && GUILayout.Button("Approve these " + displayed.Length + " material changes"))
                    ApproveChanges(displayed.Select(r => r.entry));
                if (group.Length > 1) PageControls(ref changePage, group.Length, "materials");
            }
            PageControls(ref approvalPage, pendingGroups.Length, "shaders");
        }

        void ApproveChanges(IEnumerable<Entry> entries)
        {
            try
            {
                RequireCurrentReview();
                message = null;
                foreach (var entry in entries) accepted[entry.material.Load<Material>()] = JsonUtility.ToJson(entry);
                pending = WebPreparation.NeedsReview(review, accepted);
                counts = WebPreparation.Counts(review, pending);
                GroupChanges();
                if (pending.Count == 0 && review.errors.Count == 0) Save();
            }
            catch (Exception ex) { InvalidatePreparation(); ShowError(ex); }
            GUIUtility.ExitGUI();
        }

        void RequireCurrentReview()
        {
            if (review == null || stale) throw new InvalidOperationException("The project changed since the review. Prepare again before approving changes.");
            WebFixes.RequirePlanIdentity(reviewedPlan);
        }
    }
}
