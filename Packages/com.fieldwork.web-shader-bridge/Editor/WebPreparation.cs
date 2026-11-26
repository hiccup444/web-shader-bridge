using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal static class WebPreparation
    {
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
                if (entry.convert) return !audit.rendererOnly.Contains(entry.shader.Load<Shader>());
                var material = entry.material.Load<Material>();
                return !material || !accepted.TryGetValue(material, out var approval) || JsonUtility.ToJson(entry) != approval;
            }).ToList();
        }
    }
}
