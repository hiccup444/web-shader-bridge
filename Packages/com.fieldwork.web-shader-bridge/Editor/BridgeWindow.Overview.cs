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
        List<Entry> pending = new List<Entry>();
        Material[] earlierStandard = Array.Empty<Material>();
        bool showEarlierStandard, showSafe;
        Entry[] safeEntries = Array.Empty<Entry>();
        Material choosing;
        Shader[] choices = Array.Empty<Shader>();
        bool isPreview, applied, advanced, details, showMappings;
        int destination, page, section;
        const int PageSize = 10;

        void DrawWorkspace()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            using (new EditorGUILayout.VerticalScope(new GUIStyle { padding = new RectOffset(12, 12, 10, 12) }, GUILayout.Width(Mathf.Max(250, position.width - 16))))
            {
                GUILayout.Label(inspected ? inspected.name : "Prepare your Web build", new GUIStyle(EditorStyles.boldLabel) { fontSize = 18, wordWrap = true });
                if (!inspected) EditorGUILayout.LabelField("Check project materials and fix the ones that need a Web version.", EditorStyles.wordWrappedLabel);
                EditorGUILayout.Space();
                DrawSetup();
                if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL && module)
                {
                    if (!inspected)
                    {
                        DrawFixes();
                        if (GUILayout.Button("Preview project")) Run(true);
                        if (review != null)
                        {
                            var copies = review.recipe.entries.Count;
                            int ready = Mathf.Max(0, review.buildMaterials.Count - review.unresolved.Count - copies);
                            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                            {
                                Count("Ready", ready);
                                Count("Web copies", copies);
                                Count("Need a fix", review.unresolved.Count);
                            }
                            if (review.errors.Count == 0 && applied)
                            {
                                EditorGUILayout.HelpBox("Ready to build. Your Web material plan is up to date.", MessageType.Info);
                                if (GUILayout.Button("Open Build Profiles")) EditorApplication.ExecuteMenuItem("File/Build Profiles");
                            }
                            int risks = review.qualityFindings.Count(f => f.issues.Length != 0 || f.webIncompatible) + review.lighting.Count + review.graphIssues.Count(i => i.blocking);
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
                if (!string.IsNullOrEmpty(report) && review == null && assetReview == null)
                    EditorGUILayout.HelpBox(report.Split('\n')[0], MessageType.Info);
                if (assetReview != null)
                {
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
                DrawPacks();
                ExportProblem();
                if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
                advanced = EditorGUILayout.Foldout(advanced, "Advanced options", true);
                if (advanced)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Scan")) Run(false);
                        if (GUILayout.Button("Preview")) Run(true);
                        using (new EditorGUI.DisabledScope(!isPreview || review == null || review.errors.Count != 0))
                            if (GUILayout.Button("Apply")) Save();
                    }
                    DrawAdvanced();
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
            using (new EditorGUILayout.VerticalScope())
            {
                GUILayout.Label(count.ToString(), new GUIStyle(EditorStyles.boldLabel) { fontSize = 17 }, GUILayout.MinWidth(0));
                GUILayout.Label(label, EditorStyles.miniLabel, GUILayout.MinWidth(0));
            }
        }

        static string ShortReason(string issue)
        {
            var lines = issue.Split('\n').Where(s => s.Trim().Length != 0 && !s.StartsWith("Used by ", StringComparison.Ordinal)).ToArray();
            return lines.Length > 1 && (lines[0].Contains("Assets/") || lines[0].Contains("Packages/")) ? lines[1] : lines.FirstOrDefault() ?? issue;
        }

        void Prepare(Material approvedMaterial = null, Shader approvedTarget = null)
        {
            Run(true);
            if (approvedMaterial && approvedTarget && review != null && !review.unresolved.Contains(approvedMaterial))
            {
                var entry = review.recipe.entries.SingleOrDefault(e => !e.convert && e.material.Key == AssetKey.Of(approvedMaterial).Key &&
                    e.shader.Load<Shader>() == approvedTarget);
                if (entry != null) accepted[approvedMaterial] = JsonUtility.ToJson(entry);
                pending = WebPreparation.NeedsReview(review, accepted);
            }
            if (review != null && review.errors.Count == 0 && pending.Count == 0) Save();
        }

        void Save()
        {
            try
            {
                WebBuild.Apply(review);
                applied = true;
                pending.Clear();
            }
            catch (Exception ex) { review = null; applied = false; report = ex.Message; }
        }

        void DrawIssues()
        {
            var materials = unresolved.SelectMany(g => g).Where(m => m).ToArray();
            var materialMessages = new HashSet<string>(review.problems.Values);
            foreach (string issue in review.errors.Where(e => !materialMessages.Contains(e)))
            {
                EditorGUILayout.HelpBox(ShortReason(issue), MessageType.Error);
                if (issue.Contains("HDRenderPipeline") && GUILayout.Button("Open the HDRP to URP migration guide"))
                    Application.OpenURL(UrpSettings.MigrationGuide);
            }
            foreach (string note in review.effectNotes) EditorGUILayout.HelpBox(note, MessageType.Info);
            if (materials.Length == 0) return;
            EditorGUILayout.LabelField("Materials that need attention", EditorStyles.boldLabel);
            page = Mathf.Clamp(page, 0, (materials.Length - 1) / PageSize);
            foreach (var material in materials.Skip(page * PageSize).Take(PageSize))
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
                    if (graphImport && GUILayout.Button("Open Shader Graph")) AssetDatabase.OpenAsset(material.shader);
                    if (review.graphIssues.Any(i => i.blocking && i.material == material))
                    {
                        if (GUILayout.Button("Review the missing camera texture")) section = 1;
                    }
                    else if (review.IsUrp && material.shader && !review.ProjectorDraw(material)) DrawSuggestion(material);
                    if (GUILayout.Button("Edit fallback rule", EditorStyles.linkLabel)) { advanced = true; OpenRule(null, material); }
                    if (material.shader && materials.Count(m => m.shader == material.shader) > 1 && GUILayout.Button("Edit shared shader rule", EditorStyles.linkLabel))
                        OpenRule(material.shader, null);
                }
            }
            if (materials.Length <= PageSize) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(page == 0)) if (GUILayout.Button("Previous")) page--;
                EditorGUILayout.LabelField((page + 1) + " / " + ((materials.Length + PageSize - 1) / PageSize), GUILayout.Width(55));
                using (new EditorGUI.DisabledScope((page + 1) * PageSize >= materials.Length)) if (GUILayout.Button("Next")) page++;
            }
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

        void DrawChanges()
        {
            EditorGUILayout.LabelField("Review changes to appearance", EditorStyles.boldLabel);
            foreach (var entry in pending.Take(PageSize))
            {
                var material = entry.material.Load<Material>();
                var shader = entry.shader.Load<Shader>();
                if (!material || !shader) continue;
                EditorGUILayout.LabelField(material.name, (entry.convert ? "Use an edited Web copy of " : "Replace with ") + shader.name, EditorStyles.wordWrappedLabel);
                CompareEntry(material, shader, entry);
            }
            if (pending.Count > PageSize) EditorGUILayout.LabelField("See Compiler details for all " + pending.Count + " changes.", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUI.DisabledScope(review.errors.Count != 0))
                if (GUILayout.Button("Apply reviewed changes")) Save();
        }
    }
}
