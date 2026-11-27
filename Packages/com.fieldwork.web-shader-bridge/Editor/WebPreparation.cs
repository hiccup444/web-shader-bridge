using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal static class WebPreparation
    {
        internal static (int original, int copies, int review) Counts(Audit audit, List<Entry> pending)
        {
            var blocked = new HashSet<string>(audit.unresolved.Where(m => m).Select(m => AssetKey.Of(m).Key));
            var review = new HashSet<string>(blocked);
            review.UnionWith(pending.Select(entry => entry.material.Key));
            var copies = audit.recipe.entries.Count(entry => !review.Contains(entry.material.Key));
            return (Math.Max(0, audit.buildMaterials.Count - copies - review.Count), copies, review.Count);
        }

        internal static List<Entry> NeedsReview(Audit audit, IReadOnlyDictionary<Material, string> accepted)
        {
            var previous = new Dictionary<string, string>(StringComparer.Ordinal);
            if (File.Exists(Recipe.PathName))
            {
                var plan = JsonUtility.FromJson<Recipe>(File.ReadAllText(Recipe.PathName));
                if (plan?.owner != Recipe.Owner || plan.entries == null || plan.entries.Any(e => e?.material == null || e.shader == null))
                    throw new InvalidDataException("The saved Web plan is invalid. Restore it from version control before preparing this build.");
                foreach (var entry in plan.entries) previous.Add(entry.material.Key, JsonUtility.ToJson(entry));
            }
            return audit.recipe.entries.Where(entry =>
            {
                if (previous.TryGetValue(entry.material.Key, out var saved) && saved == JsonUtility.ToJson(entry)) return false;
                if (entry.convert && audit.rendererOnly.Contains(entry.shader.Load<Shader>())) return false;
                var material = entry.material.Load<Material>();
                return !material || !accepted.TryGetValue(material, out var approval) || JsonUtility.ToJson(entry) != approval;
            }).ToList();
        }
    }
}
