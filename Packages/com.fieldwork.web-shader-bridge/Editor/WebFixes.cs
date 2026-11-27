using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            public List<string> copies = new List<string>();
            public List<string> copyIds = new List<string>();
            public List<string> copyHashes = new List<string>();
        }

        static string Plan() => File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : "";
        static string State(Object obj) => obj ? EditorJsonUtility.ToJson(obj) : "";
        static string Id(Object obj) => obj ? GlobalObjectId.GetGlobalObjectIdSlow(obj).ToString() : "";

        internal static string Apply(Func<Audit> scan, out Audit audit)
        {
            if (File.Exists(Pending)) throw new InvalidOperationException("Revert the interrupted Fix all before applying new changes.");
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
            var change = new Change { profileId = Id(custom), beforePlan = Plan() };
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
            int repairs = 0, edits = 0;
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
                var pending = WebPreparation.NeedsReview(audit, new Dictionary<Material, string>());
                var plan = string.IsNullOrEmpty(change.beforePlan) ? new Recipe() : JsonUtility.FromJson<Recipe>(change.beforePlan);
                var previous = plan.entries.ToDictionary(e => e.material.Key, e => JsonUtility.ToJson(e));
                if (audit.errors.Count == 0 && pending.Count == 0) plan = audit.recipe;
                else
                {
                    plan.entries.RemoveAll(e => !e.material.Load<Material>() || !e.shader.Load<Shader>());
                    foreach (var entry in audit.recipe.entries.Except(pending))
                    {
                        plan.entries.RemoveAll(e => e.material.Key == entry.material.Key);
                        plan.entries.Add(entry);
                    }
                }
                var next = plan.entries.ToDictionary(e => e.material.Key, e => JsonUtility.ToJson(e));
                edits = previous.Keys.Union(next.Keys).Count(k => !previous.TryGetValue(k, out var a) || !next.TryGetValue(k, out var b) || a != b);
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
                    (audit.errors.Count == 0 && pending.Count == 0 ? "Ready to build." : $"Remaining issues: {audit.errors.Count}. Appearance changes to review: {pending.Count}.");
            }
            catch
            {
                Restore(change, quality, custom);
                foreach (string path in change.copies) AssetDatabase.DeleteAsset(path);
                if (File.Exists(Pending)) File.Delete(Pending);
                throw;
            }
        }

        internal static void Revert()
        {
            string journal = File.Exists(Pending) ? Pending : Journal;
            var change = JsonUtility.FromJson<Change>(File.ReadAllText(journal));
            var quality = QualitySettings.GetQualitySettings();
            Object custom = null;
            if (!string.IsNullOrEmpty(change.profileId) && GlobalObjectId.TryParse(change.profileId, out var id))
                custom = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id);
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
