using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    [ScriptedImporter(6, "webshaderplan")]
    internal sealed class PlanImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            var table = ScriptableObject.CreateInstance<WebMaterialTable>();
            ctx.AddObjectToAsset("table", table);
            ctx.SetMainObject(table);
            if (ctx.selectedBuildTarget != BuildTarget.WebGL) return;
            string json = File.ReadAllText(ctx.assetPath);
            var plan = JsonUtility.FromJson<Recipe>(json);
            if (plan.owner != Recipe.Owner) throw new InvalidDataException("Unknown Web shader plan.");
            var originals = new List<Material>();
            var replacements = new List<Material>();
            var converted = new Dictionary<string, Shader>();
            var inputs = new ShaderInputs();
            var tracked = new HashSet<string>(StringComparer.Ordinal);
            using var compiler = new WebCompiler(plan.entries.Any(e => e.urp));
            foreach (var entry in plan.entries)
            {
                string key = entry.material.Key;
                var source = entry.material.Load<Material>();
                var target = entry.shader.Load<Shader>();
                if (!source || !target)
                {
                    ctx.LogImportWarning("A reviewed asset was removed: " + key + ". Preview and Apply to refresh the Web plan.");
                    return;
                }
                // A parent edit can change the replacement without changing the child artifact.
                ctx.DependsOnArtifact(AssetDatabase.GetAssetPath(source));
                for (var material = source; material; material = material.parent)
                    ctx.DependsOnSourceAsset(AssetDatabase.GetAssetPath(material));
                if (string.IsNullOrEmpty(entry.shader.builtinShader)) ctx.DependsOnArtifact(AssetDatabase.GetAssetPath(target));
                foreach (string path in inputs.Dependencies(target))
                    if (tracked.Add(path)) ctx.DependsOnSourceAsset(path);
                if (entry.convert)
                {
                    if (!converted.TryGetValue(entry.shader.Key, out var candidate))
                    {
                        string code = compiler.CandidateSource(target, out _, entry.optionalTextures, entry.webOnly);
                        if (code == null) throw new InvalidDataException("Conversion changed for " + target.name + ". Preview and Apply again.");
                        candidate = ShaderUtil.CreateShaderAsset(ctx, code, false);
                        ctx.AddObjectToAsset("shader-" + entry.shader.Key, candidate);
                        converted.Add(entry.shader.Key, candidate);
                    }
                    target = candidate;
                }
                var replacement = compiler.BuildMaterial(source, target, entry.properties, entry.keywords, entry.convert, entry.standardLit, entry.standardParticles, entry.legacyDiffuse);
                ctx.AddObjectToAsset("material-" + key, replacement);
                originals.Add(source);
                replacements.Add(replacement);
                if (entry.runtimeVariants != null && entry.runtimeVariants.Length != 0)
                {
                    if (!table.runtimeVariants)
                    {
                        table.runtimeVariants = new ShaderVariantCollection { name = "Web runtime variants" };
                        ctx.AddObjectToAsset("runtime-variants", table.runtimeVariants);
                    }
                    foreach (var variant in entry.runtimeVariants)
                        table.runtimeVariants.Add(variant.For(target));
                }
            }
            table.originals = originals.ToArray();
            table.replacements = replacements.ToArray();
            table.fingerprint = Recipe.Hash(json);
        }
    }
}
