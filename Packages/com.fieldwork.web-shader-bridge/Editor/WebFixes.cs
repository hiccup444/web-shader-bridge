using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal static class WebFixes
    {
        const string Journal = "Library/WebShaderBridge/last-fix.json";
        const string Pending = "Library/WebShaderBridge/fix-in-progress.json";
        internal static bool CanRevert => File.Exists(Pending) || File.Exists(Journal);

        [Serializable]
        sealed class Change
        {
            public string profileId, beforeQuality, afterQuality, beforeProfile, afterProfile;
            public bool planChanged;
            public string beforePlan, afterPlan, planGuid;
            public bool approvalStage;
            public string beforeApproval, preparationId;
            public List<string> copies = new List<string>();
            public List<string> copyIds = new List<string>();
            public List<string> copyHashes = new List<string>();
        }

        static string Plan() => File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : "";
        static string State(Object obj) => obj ? EditorJsonUtility.ToJson(obj) : "";
        static string Id(Object obj) => obj ? GlobalObjectId.GetGlobalObjectIdSlow(obj).ToString() : "";
        static string PlanGuid() => File.Exists(Recipe.PathName) ? AssetDatabase.AssetPathToGUID(Recipe.PathName) : "";

        internal static (string hash, string identity) PlanIdentity()
        {
            if (!File.Exists(Recipe.PathName)) return default;
            using var sha = SHA256.Create();
            string Hash(string path) => Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path)));
            string meta = Recipe.PathName + ".meta";
            return (Hash(Recipe.PathName), PlanGuid() + ":" + (File.Exists(meta) ? Hash(meta) : ""));
        }

        static Object Profile(Change change) => !string.IsNullOrEmpty(change.profileId) && GlobalObjectId.TryParse(change.profileId, out var id)
            ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) : null;

        static Recipe ProposedPlan(Audit audit, IReadOnlyDictionary<Material, string> approvals, string before,
            out int edits, out List<Entry> pending)
        {
            pending = WebPreparation.NeedsReview(audit, approvals ?? new Dictionary<Material, string>());
            var old = string.IsNullOrEmpty(before) ? new Recipe() : JsonUtility.FromJson<Recipe>(before);
            var previous = old.entries.ToDictionary(e => e.material.Key, JsonUtility.ToJson);
            var plan = audit.recipe;
            if (audit.errors.Count != 0 || pending.Count != 0)
            {
                var kept = old.entries.Where(e => e.material.Load<Material>() && e.shader.Load<Shader>()).ToDictionary(e => e.material.Key);
                var blocked = new HashSet<string>(audit.unresolved.Where(m => m).Select(m => AssetKey.Of(m).Key));
                foreach (var entry in audit.recipe.entries.Except(pending))
                    if (!blocked.Contains(entry.material.Key)) kept[entry.material.Key] = entry;
                plan = new Recipe { entries = kept.Values.ToList() };
            }
            var next = plan.entries.ToDictionary(e => e.material.Key, JsonUtility.ToJson);
            edits = previous.Keys.Union(next.Keys).Count(k => !previous.TryGetValue(k, out var a) || !next.TryGetValue(k, out var b) || a != b);
            return plan;
        }

        internal static string Apply(Func<Audit> scan, out Audit audit, IReadOnlyDictionary<Material, string> approvals = null, Func<string, bool> confirm = null,
            string preparationId = null)
        {
            if (File.Exists(Pending)) throw new InvalidOperationException("Revert the interrupted preparation before applying new changes.");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                throw new InvalidOperationException("Switch to Web before applying fixes.");
            var profile = BuildProfile.GetActiveBuildProfile();
            var custom = Inventory.ProfileOverride("BuildProfileQualitySettings");
            var quality = QualitySettings.GetQualitySettings();
            audit = scan();
            var findings = audit.graphIssues.Where(i => i.blocking && i.setting != null)
                .Select(i => i.setting).Where(f => f.field == "m_RequireDepthTexture" || f.field == "m_RequireOpaqueTexture")
                .Where(f => !BridgeSettings.instance.graphTextureProviders.Any(p => p != null && p.pipeline == f.pipeline))
                .GroupBy(f => (f.pipeline, f.renderer, f.field)).Select(g => g.First()).GroupBy(f => f.pipeline)
                .SelectMany(g => UrpSettings.Levels(g.Key).Select(level => (level, settings: g.ToArray()))).ToArray();
            var change = new Change { profileId = Id(custom), beforePlan = Plan(), preparationId = preparationId };
            if (findings.Length > 0)
            {
                change.beforeQuality = State(quality);
                change.beforeProfile = State(custom);
            }
            void Checkpoint()
            {
                change.copyIds = change.copies.Select(p => AssetDatabase.AssetPathToGUID(p)).ToList();
                change.copyHashes = change.copies.Select(p => AssetDatabase.GetAssetDependencyHash(p).ToString()).ToList();
                if (findings.Length > 0)
                {
                    change.afterQuality = State(quality);
                    change.afterProfile = State(custom);
                }
                Recipe.Write(Pending, JsonUtility.ToJson(change));
            }
            var plan = ProposedPlan(audit, approvals, change.beforePlan, out int edits, out var pending);
            if (confirm != null && (edits > 0 || findings.Length > 0))
            {
                string summary = "Material plan changes: " + edits + ".";
                if (findings.Length > 0)
                {
                    summary += "\n\nWeb quality settings for " + (custom ? profile.name : "profiles using project settings") + ":";
                    foreach (var fix in findings)
                        summary += "\n" + QualitySettings.names[fix.level] + ": " + string.Join(", ", fix.settings.Select(f => f.action));
                    summary += "\nMaterials will be checked again after these settings change.";
                }
                if (audit.qualityFindings.Any(f => f.webIncompatible || f.issues.Length != 0))
                    summary += "\n\nReview browser risks separately in Rendering settings.";
                if (!confirm(summary + "\n\nYou can revert this preparation in the window.")) throw new OperationCanceledException();
            }
            int repairs = 0;
            try
            {
                if (findings.Length > 0) Checkpoint();
                foreach (var fix in findings)
                {
                    if (profile != BuildProfile.GetActiveBuildProfile() || custom != Inventory.ProfileOverride("BuildProfileQualitySettings"))
                        throw new InvalidOperationException("The active build profile changed. Run Fix all again.");
                    UrpSettings.ApplyGroup(fix.settings, fix.level, change.copies, Checkpoint);
                    repairs += fix.settings.Length;
                }
                if (repairs != 0) audit = scan();
                if (repairs != 0) plan = ProposedPlan(audit, approvals, change.beforePlan, out edits, out pending);
                if (edits > 0)
                {
                    change.planChanged = true;
                    change.afterPlan = plan.Json();
                    change.planGuid = File.Exists(Recipe.PathName) ? AssetDatabase.AssetPathToGUID(Recipe.PathName) : "";
                    Checkpoint();
                    WebBuild.WritePlan(plan);
                    change.afterPlan = Plan();
                    change.planGuid = AssetDatabase.AssetPathToGUID(Recipe.PathName);
                }
                else if (audit.errors.Count == 0 && pending.Count == 0)
                    WebBuild.WritePlan(plan);
                if (change.planChanged || change.copies.Count > 0)
                {
                    Checkpoint();
                    Recipe.Write(Journal, JsonUtility.ToJson(change));
                }
                if (File.Exists(Pending)) File.Delete(Pending);
                return $"Applied {edits} material plan changes and {repairs} Web quality repairs. " +
                    (audit.errors.Count == 0 && pending.Count == 0 ? "Material checks passed." : $"Remaining issues: {audit.errors.Count}. Appearance changes to review: {pending.Count}.");
            }
            catch
            {
                Restore(change, quality, custom);
                foreach (string path in change.copies) AssetDatabase.DeleteAsset(path);
                if (File.Exists(Pending)) File.Delete(Pending);
                throw;
            }
        }

        internal static void ApplyReviewed(Recipe recipe, Action writeValidatedPlan, (string hash, string identity) reviewedPlan, string preparationId)
        {
            if (File.Exists(Pending)) throw new InvalidOperationException("Revert the interrupted preparation before applying new changes.");
            RequirePlanIdentity(reviewedPlan);
            string before = Plan();
            string after = recipe.Json();
            if (before == after || before.Length == 0 && recipe.entries.Count == 0)
            {
                writeValidatedPlan();
                return;
            }

            string guid = PlanGuid();
            var last = File.Exists(Journal) ? JsonUtility.FromJson<Change>(File.ReadAllText(Journal)) : null;
            bool extend = last != null && !string.IsNullOrEmpty(preparationId) && last.preparationId == preparationId &&
                before == (last.planChanged ? last.afterPlan : last.beforePlan) &&
                (string.IsNullOrEmpty(last.planGuid) || last.planGuid == guid) &&
                (last.copies.Count == 0 || State(QualitySettings.GetQualitySettings()) == last.afterQuality && State(Profile(last)) == last.afterProfile);
            var change = extend ? last : new Change { beforePlan = before, preparationId = preparationId };
            change.approvalStage = true;
            change.beforeApproval = before;
            change.planChanged = true;
            change.afterPlan = after;
            change.planGuid = guid;
            // The staging record can restore this approval on its own until it becomes the completed journal.
            Recipe.Write(Pending, JsonUtility.ToJson(change));
            bool writing = false;
            try
            {
                RequirePlanIdentity(reviewedPlan);
                writing = true;
                writeValidatedPlan();
                if (Plan() != after) throw new InvalidOperationException("The saved Web plan differs from the approved changes. Prepare again.");
                change.planGuid = PlanGuid();
                Recipe.Write(Pending, JsonUtility.ToJson(change));
                if (File.Exists(Journal)) File.Replace(Pending, Journal, null);
                else File.Move(Pending, Journal);
            }
            catch
            {
                if (writing) RestoreApproval(change);
                File.Delete(Pending);
                throw;
            }
        }

        internal static void RequirePlanIdentity((string hash, string identity) reviewedPlan)
        {
            if (PlanIdentity() != reviewedPlan)
                throw new InvalidOperationException("The saved Web plan changed since the review. Prepare again before approving changes.");
        }

        static void RestoreApproval(Change change)
        {
            string current = Plan();
            if (current != change.beforeApproval && current != change.afterPlan ||
                !string.IsNullOrEmpty(change.planGuid) && File.Exists(Recipe.PathName) && PlanGuid() != change.planGuid)
                throw new InvalidOperationException("The saved Web plan changed after the approval. Keep later edits by restoring the plan from version control.");
            if (current != change.beforeApproval) WebBuild.RestorePlan(change.beforeApproval);
        }

        internal static void Revert()
        {
            string journal = File.Exists(Pending) ? Pending : Journal;
            var change = JsonUtility.FromJson<Change>(File.ReadAllText(journal));
            if (journal == Pending && change.approvalStage)
            {
                RestoreApproval(change);
                File.Delete(Pending);
                return;
            }
            var quality = QualitySettings.GetQualitySettings();
            var custom = Profile(change);
            bool Matches(string current, string before, string after) => current == before || current == after;
            if (change.copies.Count > 0 && (!Matches(State(quality), change.beforeQuality, change.afterQuality) ||
                !Matches(State(custom), change.beforeProfile, change.afterProfile)) ||
                change.planChanged && (!Matches(Plan(), change.beforePlan, change.afterPlan) ||
                File.Exists(Recipe.PathName) && !string.IsNullOrEmpty(change.planGuid) && AssetDatabase.AssetPathToGUID(Recipe.PathName) != change.planGuid))
                throw new InvalidOperationException("The plan or quality settings changed after Fix all. Restore the affected files from version control to keep later edits.");
            Restore(change, quality, custom);
            RemoveUnusedCopies(change);
            File.Delete(journal);
        }

        static void RemoveUnusedCopies(Change change)
        {
            if (change.copies.Count == 0) return;
            var unused = new HashSet<string>();
            for (int i = 0; i < change.copies.Count; i++)
            {
                string path = change.copies[i];
                if (AssetDatabase.AssetPathToGUID(path) == change.copyIds[i] &&
                    AssetDatabase.GetAssetDependencyHash(path).ToString() == change.copyHashes[i]) unused.Add(path);
            }
            if (unused.Count == 0) return;
            // Project settings are outside the asset dependency database.
            foreach (string file in Directory.EnumerateFiles("ProjectSettings", "*", SearchOption.AllDirectories))
            {
                string data = File.ReadAllText(file);
                for (int i = 0; i < change.copyIds.Count; i++)
                    if (data.Contains(change.copyIds[i])) unused.Remove(change.copies[i]);
            }
            var owners = AssetDatabase.GetAllAssetPaths().Where(p => (p.StartsWith("Assets/", StringComparison.Ordinal) ||
                p.StartsWith("Packages/", StringComparison.Ordinal)) && !unused.Contains(p) && !AssetDatabase.IsValidFolder(p)).ToArray();
            if (owners.Length > 0) unused.ExceptWith(AssetDatabase.GetDependencies(owners, true));
            foreach (string path in change.copies.Where(unused.Contains))
                if (!AssetDatabase.DeleteAsset(path)) throw new IOException("Could not remove " + path + ". Revert again after checking file permissions.");
        }

        static void Restore(Change change, Object quality, Object custom)
        {
            void RestoreObject(Object obj, string json)
            {
                if (!obj || string.IsNullOrEmpty(json)) return;
                if (State(obj) != json)
                {
                    EditorJsonUtility.FromJsonOverwrite(json, obj);
                    EditorUtility.SetDirty(obj);
                }
                AssetDatabase.SaveAssetIfDirty(obj);
            }
            RestoreObject(quality, change.beforeQuality);
            RestoreObject(custom, change.beforeProfile);
            if (!string.IsNullOrEmpty(change.beforeQuality) && EditorUtility.IsDirty(quality)) AssetDatabase.SaveAssets();
            if (!string.IsNullOrEmpty(change.beforeQuality) && EditorUtility.IsDirty(quality) || !string.IsNullOrEmpty(change.beforeProfile) && EditorUtility.IsDirty(custom))
                throw new IOException("Check out the quality settings and active profile before reverting.");
            if (change.planChanged && Plan() != change.beforePlan) WebBuild.RestorePlan(change.beforePlan);
        }
    }
}
