using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed partial class BridgeWindow : EditorWindow
    {
        SerializedObject settings;
        Vector2 scroll;
        Audit review;
        Audit assetReview;
        [SerializeField] UnityEngine.Object inspected;
        enum Draw { Surface, Projector, Numbered, Particles }
        [SerializeField] Draw draw;
        int? SelectedPass => draw == Draw.Numbered ? pass : (int?)null;
        [SerializeField] int pass;
        [SerializeField] string lastReview = "";
        string report = "";
        bool rules;
        bool showFallback;
        UnityEngine.Object newRuleFor;
        Shader newFallback;
        Material[][] unresolved = Array.Empty<Material[]>();
        [MenuItem("Tools/Web Shader Bridge")]
        static void Open() => GetWindow<BridgeWindow>("Web Shader Bridge");

        [MenuItem("Assets/Web Shader Bridge/Preview for WebGL 2", true)]
        static bool CanPreviewAsset() => Selection.activeObject is Shader || Selection.activeObject is Material;

        [MenuItem("Assets/Web Shader Bridge/Preview for WebGL 2", false, 2070)]
        static void OpenSelection()
        {
            var window = GetWindow<BridgeWindow>("Web Shader Bridge");
            window.inspected = Selection.activeObject;
            var shader = window.inspected is Material material ? material.shader : window.inspected as Shader;
            window.draw = WebCompiler.PrefersProjector(shader) ? Draw.Projector :
                shader && shader.name.IndexOf("particle", StringComparison.OrdinalIgnoreCase) >= 0 ? Draw.Particles : Draw.Surface;
            window.PreviewAsset();
        }

        void OnEnable()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
            PreparationAssetChanges.Changed += InvalidatePreparation;
            EditorBuildSettings.sceneListChanged += InvalidatePreparation;
            Undo.postprocessModifications += Edited;
            UnityEditor.SceneManagement.EditorSceneManager.sceneDirtied += SceneEdited;
            ReadSetup();
            minSize = new Vector2(400, 350);
            BridgeSettings.instance.hideFlags &= ~HideFlags.NotEditable;
            settings = new SerializedObject(BridgeSettings.instance);
            if (inspected && EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL) EditorApplication.delayCall += RestorePreview;
        }

        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorApplication.delayCall -= RestorePreview;
            PreparationAssetChanges.Changed -= InvalidatePreparation;
            EditorBuildSettings.sceneListChanged -= InvalidatePreparation;
            Undo.postprocessModifications -= Edited;
            UnityEditor.SceneManagement.EditorSceneManager.sceneDirtied -= SceneEdited;
            comparison.Dispose();
        }

        void OnPlayMode(PlayModeStateChange _) => comparison.Dispose();

        void RestorePreview()
        {
            if (inspected) { PreviewAsset(); Repaint(); }
        }

        void OnGUI()
        {
            DrawWorkspace();
        }

        void DrawAdvanced()
        {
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
            if (displayed != null && displayed.webRendererOptions.Count != 0)
                EditorGUILayout.LabelField("Web-only shader copies can bypass desktop import limits. Check the result on the target device.", EditorStyles.wordWrappedMiniLabel);
            if (displayed != null && displayed.integerOptions.Count != 0)
                EditorGUILayout.LabelField("These changes can change lighting or remove an effect that reads an integer texture.", EditorStyles.wordWrappedMiniLabel);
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
                EditorGUILayout.PropertyField(settings.FindProperty("graphTextureProviders"), true);
                if (settings.ApplyModifiedProperties()) { BridgeSettings.instance.SaveRules(); review = null; assetReview = null; }
            }

        }

        internal void Run(bool preview, Audit completed = null)
        {
            comparison.Dispose();
            stale = false;
            approvalPreparationId = null;
            tiers.Clear();
            suggestions.Clear();
            pending.Clear();
            review = null;
            isPreview = false;
            applied = false;
            assetReview = null;
            inspected = null;
            unresolved = Array.Empty<Material[]>();
            try
            {
                var savedPlan = WebFixes.PlanIdentity();
                var audit = completed ?? Audit.Run(Inventory.Scenes(), preview, true, true);
                unresolved = audit.unresolved.OrderBy(m => AssetDatabase.GetAssetPath(m), StringComparer.Ordinal)
                        .GroupBy(m => m.shader).OrderBy(g => g.Key ? g.Key.name : "", StringComparer.Ordinal)
                        .Select(g => g.ToArray()).ToArray();
                FilterMaterials();
                approvalPage = 0;
                report = (preview ? "Preview" : "Scan") + " - " + audit.errors.Count + " unresolved\n\n" + audit.Text;
                var choices = preview ? WebPreparation.NeedsReview(audit, accepted) : new List<Entry>();
                WebFixes.RequirePlanIdentity(savedPlan);
                reviewedPlan = savedPlan;
                pending = choices;
                GroupChanges();
                counts = WebPreparation.Counts(audit, pending);
                safeEntries = audit.recipe.entries.Where(e => e.convert && audit.rendererOnly.Contains(e.shader.Load<Shader>())).ToArray();
                earlierStandard = preview ? audit.recipe.entries.Where(e => !e.convert && !e.standardLit && !e.standardParticles && !e.legacyDiffuse)
                    .Select(e => e.material.Load<Material>())
                    .Where(m => FallbackSuggestions.EarlierMapping(m, BridgeSettings.instance.fallbacks) != null)
                    .ToArray() : Array.Empty<Material>();
                isPreview = preview;
                review = audit;
                CaptureInputs();
                lastReview = "Last check at " + DateTime.Now.ToString("g") + ": " + counts.original + " compatible, " + counts.copies + " Web copies, " + counts.review + " to review";
            }
            catch (OperationCanceledException) { report = "Scan canceled. The approved plan is still active."; }
            catch (Exception ex) { report = ex.ToString(); ShowError(ex); }
        }

        void DrawAsset()
        {
            if (!inspected)
            {
                if (CanPreviewAsset() && GUILayout.Button("Try selected shader or material")) OpenSelection();
                return;
            }
            EditorGUILayout.LabelField("Single asset preview", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField(inspected, typeof(UnityEngine.Object), false);
            EditorGUI.BeginChangeCheck();
            draw = (Draw)EditorGUILayout.Popup("Draw as", (int)draw, new[] { "Mesh or sprite", "URP decal projector", "Renderer feature pass", "Particle system" });
            if (draw == Draw.Numbered) pass = Mathf.Max(0, EditorGUILayout.IntField("Pass index", pass));
            if (EditorGUI.EndChangeCheck()) { comparison.Dispose(); assetReview = null; choosing = null; report = "Preview the selected draw."; }
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Preview asset")) PreviewAsset();
            if (assetReview?.selectedCode != null && GUILayout.Button("Save Web shader copy..."))
            {
                string path = EditorUtility.SaveFilePanelInProject("Save Web shader copy", inspected.name.Split('/').Last() + "-Web",
                    "shader", "Choose a new file for the reviewed shader.");
                if (!string.IsNullOrEmpty(path))
                    try
                    {
                        var shader = ShaderSource.SaveWebCopy(inspected, SelectedPass, assetReview, path);
                        EditorGUIUtility.PingObject(shader);
                        report = "Saved and verified " + path + "\n\n" + assetReview.Text;
                    }
                    catch (Exception ex) { report = ex.ToString(); ShowError(ex); }
            }
            if (GUILayout.Button("Preview project")) Run(true);
            EditorGUILayout.EndHorizontal();
            if (assetReview != null && inspected && EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL)
            {
                var picked = inspected as Material;
                bool surface = draw == Draw.Surface || draw == Draw.Particles;
                if (assetReview.errors.Count == 0)
                {
                    if (surface) CompareButton(inspected, assetReview.selectedRule, assetReview.selectedCode);
                    else if (assetReview.selectedCode != null || assetReview.selectedRule != null)
                        EditorGUILayout.HelpBox("Check this draw in a scene with its renderer feature or projector.", MessageType.Info);
                    if (picked && surface && assetReview.IsUrp) DrawEarlierMapping(picked);
                    showFallback = EditorGUILayout.Foldout(showFallback, "Fallback options", true);
                    if (!showFallback) return;
                }
                if (picked && surface && assetReview.IsUrp) DrawSuggestion(picked, draw == Draw.Particles);
                var shader = inspected is Material material ? material.shader : inspected as Shader;
                if (shader && GUILayout.Button("Edit shader fallback")) OpenRule(shader, null);
                if (inspected is Material selected && GUILayout.Button("Edit material fallback")) OpenRule(null, selected);
            }
        }

        void PreviewAsset()
        {
            comparison.Dispose();
            review = null;
            assetReview = null;
            unresolved = Array.Empty<Material[]>();
            try
            {
                assetReview = Audit.PreviewAsset(inspected, SelectedPass, true, draw == Draw.Projector, draw == Draw.Particles);
                report = assetReview.Text;
            }
            catch (OperationCanceledException) { report = "Shader preview canceled."; }
            catch (Exception ex) { report = ex.ToString(); ShowError(ex); }
        }

        internal void OpenRule(Shader shader, Material material)
        {
            var project = BridgeSettings.instance;
            int index = project.fallbacks.FindIndex(r => r != null && (material ? r.material == material : !r.material && r.shader == shader));
            if (index < 0)
            {
                scroll = Vector2.zero;
                newRuleFor = material ? (UnityEngine.Object)material : shader;
                newFallback = material ? SharedRule(material)?.fallback : null;
                return;
            }
            newRuleFor = null;
            rules = true;
            advanced = true;
            review = null;
            assetReview = null;
            settings.Update();
            var list = settings.FindProperty("fallbacks");
            list.isExpanded = true;
            list.GetArrayElementAtIndex(index).isExpanded = true;
            if (Event.current != null) GUIUtility.ExitGUI();
        }

        static FallbackRule SharedRule(Material material) => BridgeSettings.instance.fallbacks
            .FirstOrDefault(r => r != null && !r.material && r.shader == material.shader);

        void DrawNewRule()
        {
            if (!newRuleFor) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Web fallback for " + newRuleFor.name, EditorStyles.boldLabel);
                newFallback = (Shader)EditorGUILayout.ObjectField("Replacement shader", newFallback, typeof(Shader), false);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!newFallback))
                        if (GUILayout.Button("Create fallback rule")) CreateRule();
                    if (GUILayout.Button("Cancel")) newRuleFor = null;
                }
            }
        }

        void CreateRule()
        {
            var material = newRuleFor as Material;
            var shader = newRuleFor as Shader;
            var project = BridgeSettings.instance;
            if (!project.fallbacks.Any(r => r != null && (material ? r.material == material : !r.material && r.shader == shader)))
            {
                var shared = material ? SharedRule(material) : null;
                var rule = shared != null && shared.fallback == newFallback
                    ? JsonUtility.FromJson<FallbackRule>(JsonUtility.ToJson(shared)) : new FallbackRule();
                rule.material = material;
                rule.shader = shader;
                rule.fallback = newFallback;
                Undo.RecordObject(project, "Add Web shader rule");
                project.fallbacks.Add(rule);
                project.SaveRules();
            }
            OpenRule(shader, material);
        }
    }
}
