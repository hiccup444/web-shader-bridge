using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Editor
{
    public static class WebBuild
    {
        public static void Scan() => Check(Audit.Run(Inventory.Scenes(), false, true));
        public static void Preview() => Check(Audit.Run(Inventory.Scenes(), true, true));

        // A batch build uses the plan saved in the Editor.
        public static void Verify() => Verify(Inventory.Scenes());

        internal static void Check(Audit audit)
        {
            if (audit.errors.Count > 0)
                throw new BuildFailedException(string.Join("\n\n", audit.errors) + "\nFull report: Library/WebShaderBridge/audit.txt");
            Debug.Log("Web Shader Bridge: " + audit.recipe.entries.Count + " substitutions. Report: Library/WebShaderBridge/audit.txt");
        }

        internal static void Apply(Audit reviewed)
        {
            WritePlan(ValidateReview(reviewed));
        }

        internal static Recipe ValidateReview(Audit reviewed)
        {
            Check(reviewed);
            var current = Audit.Run(Inventory.Scenes(), true, true);
            Check(current);
            string text = current.recipe.Json();
            if (text != reviewed.recipe.Json()) throw new InvalidOperationException("Inputs changed. Preview again before applying.");
            return current.recipe;
        }

        internal static void WritePlan(Recipe recipe)
        {
            string previous = File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : "";
            try { ImportPlan(recipe); }
            catch
            {
                if (previous != (File.Exists(Recipe.PathName) ? File.ReadAllText(Recipe.PathName) : ""))
                    RestorePlan(previous);
                throw;
            }
        }

        internal static void RestorePlan(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                if (File.Exists(Recipe.PathName) && !AssetDatabase.DeleteAsset(Recipe.PathName))
                    throw new IOException("Unity could not remove the generated Web plan.");
                return;
            }
            Recipe.Write(Recipe.PathName, text);
            AssetDatabase.ImportAsset(Recipe.PathName, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }

        static void ImportPlan(Recipe recipe)
        {
            string text = recipe.Json();
            if (File.Exists(Recipe.PathName))
            {
                string old = File.ReadAllText(Recipe.PathName);
                if (JsonUtility.FromJson<Recipe>(old)?.owner != Recipe.Owner)
                    throw new IOException("The plan path is occupied by another file: " + Recipe.PathName);
                if (old != text) Recipe.Write(Recipe.PathName, text);
            }
            else if (recipe.entries.Count > 0) Recipe.Write(Recipe.PathName, text);
            if (File.Exists(Recipe.PathName))
                AssetDatabase.ImportAsset(Recipe.PathName, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            ValidateTable(recipe);
        }

        internal static Audit Verify(string[] scenes)
        {
            var audit = Audit.Run(scenes, true, false);
            Check(audit);
            ValidateTable(audit.recipe);
            return audit;
        }

        static void ValidateTable(Recipe expected)
        {
            if (!File.Exists(Recipe.PathName))
            {
                if (expected.entries.Count == 0) return;
                throw new BuildFailedException("Web materials need approval. Open Tools > Web Shader Bridge, Preview and Apply.");
            }
            string saved = File.ReadAllText(Recipe.PathName);
            var plan = JsonUtility.FromJson<Recipe>(saved);
            if (plan == null || plan.owner != Recipe.Owner) throw new BuildFailedException("Invalid Web shader plan.");
            // Stale entries would pull unused materials into Resources.
            if (expected.Json() != plan.Json())
            {
                var before = plan.entries.ToDictionary(e => e.material.Key);
                var after = expected.entries.ToDictionary(e => e.material.Key);
                var changed = new List<string>();
                foreach (string key in before.Keys.Union(after.Keys).OrderBy(k => k, StringComparer.Ordinal))
                {
                    before.TryGetValue(key, out var oldEntry);
                    after.TryGetValue(key, out var newEntry);
                    if (JsonUtility.ToJson(oldEntry) == JsonUtility.ToJson(newEntry)) continue;
                    string path = AssetDatabase.GUIDToAssetPath((newEntry ?? oldEntry).material.guid);
                    changed.Add((oldEntry == null ? "Added: " : newEntry == null ? "Removed: " : "Changed: ") + path);
                }
                throw new BuildFailedException("The approved Web plan differs from this build's material set. " +
                    "Match the active profile to the build scenes or register shared dynamic roots, then Preview and Apply.\n" +
                    string.Join("\n", changed));
            }
            var table = AssetDatabase.LoadAssetAtPath<WebMaterialTable>(Recipe.PathName);
            if (!table || table.fingerprint != Recipe.Hash(saved) || table.originals.Length != plan.entries.Count ||
                table.replacements.Length != plan.entries.Count || table.originals.Any(m => !m) || table.replacements.Any(m => !m || !m.shader))
                throw new BuildFailedException("The Web material table failed to import. Check importer errors, then Preview and Apply.");
            for (int i = 0; i < plan.entries.Count; i++)
            {
                var requested = plan.entries[i].runtimeVariants;
                if (requested != null && requested.Any(v => !table.runtimeVariants || !table.runtimeVariants.Contains(v.For(table.replacements[i].shader))))
                    throw new BuildFailedException("The Web runtime variants for " + table.originals[i].name + " failed to import. Prepare for Web again.");
            }
        }
    }

    internal sealed class ProgramUses
    {
        internal bool preserveOriginals, projector;
        internal string unreadableCollection;
        internal readonly Dictionary<PassType, List<RuntimeVariant>> collection = new();
        public readonly List<string[]> kept = new List<string[]>();
        public readonly List<string[]> replaced = new List<string[]>();

        internal void Register(RuntimeVariant variant)
        {
            if (!collection.TryGetValue(variant.pass, out var rows)) collection.Add(variant.pass, rows = new List<RuntimeVariant>());
            rows.Add(variant);
        }

        public void Strip(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> variants)
        {
            if (preserveOriginals) return;
            collection.TryGetValue(snippet.passType, out var requested);
            var declared = kept.Count == 0 && (requested == null || requested.All(row => row.replacedOnWeb)) ?
                Array.Empty<LocalKeyword>() : ShaderUtil.GetPassKeywords(shader, snippet.pass);
            var protectedKeys = kept;
            if (requested != null)
            {
                var names = new HashSet<string>(declared.Select(k => k.name), StringComparer.Ordinal);
                protectedKeys = kept.Concat(requested.Where(row => !row.replacedOnWeb && row.keywords.All(names.Contains)).Select(row => row.keywords)).ToList();
            }
            var observed = new HashSet<string>(protectedKeys.Concat(replaced).SelectMany(keys => keys));
            if (requested != null) observed.UnionWith(requested.Where(row => row.replacedOnWeb).SelectMany(row => row.keywords));
            if (projector) observed.ExceptWith(new[] { "_DECAL_NORMAL_BLEND_LOW", "_DECAL_NORMAL_BLEND_MEDIUM", "_DECAL_NORMAL_BLEND_HIGH" });
            var passKeys = protectedKeys.Count == 0 ? Array.Empty<LocalKeyword>() :
                declared.Where(k => observed.Contains(k.name)).ToArray();
            string Signature(string[] keys) => string.Join(" ", passKeys.Where(k => keys.Contains(k.name)).Select(k => k.name));
            var remove = new HashSet<string>(replaced.Select(Signature));
            var keep = new HashSet<string>(protectedKeys.Select(Signature));
            remove.ExceptWith(keep);
            if (kept.Count != 0 && remove.Count == 0) return;
            for (int i = variants.Count - 1; i >= 0; i--)
            {
                var variant = variants[i];
                if (variant.shaderCompilerPlatform != ShaderCompilerPlatform.GLES3x) continue;
                var signature = string.Join(" ", passKeys.Where(k => variant.shaderKeywordSet.IsEnabled(k)).Select(k => k.name));
                if (kept.Count == 0 ? !keep.Contains(signature) : remove.Contains(signature)) variants.RemoveAt(i);
            }
        }
    }

    internal sealed class WebBuildProcessor : BuildPlayerProcessor, IPreprocessShaders, IPostprocessBuildWithReport
    {
        static Dictionary<Shader, ProgramUses> programs;
        public override int callbackOrder => 0;
        public override void PrepareForBuild(BuildPlayerContext context)
        {
            var options = context.BuildPlayerOptions;
            programs = null;
            if (options.target == BuildTarget.WebGL)
            {
                var audit = WebBuild.Verify(options.scenes ?? Inventory.Scenes());
                programs = audit.programs;
                foreach (var entry in audit.recipe.entries.Where(e => !e.convert && e.runtimeVariants != null))
                {
                    var uses = programs[entry.shader.Load<Shader>()];
                    foreach (var variant in entry.runtimeVariants)
                        uses.Register(variant);
                }
                // Unity replays probe errors while serializing even fully stripped shaders.
                foreach (var item in programs)
                    if (item.Value.replaced.Count > 0) ShaderUtil.ClearShaderMessages(item.Key);
            }
        }

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> variants)
        {
            if (!BuildPipeline.isBuildingPlayer || EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL ||
                programs == null || !programs.TryGetValue(shader, out var uses) || uses.replaced.Count == 0) return;
            uses.Strip(shader, snippet, variants);
        }

        public void OnPostprocessBuild(BuildReport report) => programs = null;
    }
}
