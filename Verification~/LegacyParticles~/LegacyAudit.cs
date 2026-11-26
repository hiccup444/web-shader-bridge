using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class LegacyAudit
    {
        public static void Check()
        {
            var scene = EditorSceneManager.OpenScene(LegacyScene.PathName);
            var probe = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<ParticleComparison>()).Single();
            var project = Audit.Run(new[] { LegacyScene.PathName }, true, false);
            var rows = new List<string> { "shader\tmaterial\tdecision\tsource_path\tdiagnostic" };
            var decisions = new Dictionary<Material, string>();
            var keep = new List<int>();
            for (int i = 0; i < probe.source.Length; i++)
            {
                var material = probe.source[i];
                if (probe.labels[i] == LegacyScene.Control)
                {
                    if (project.unresolved.Contains(material)) throw new Exception("The audit rejected the stock URP control.");
                    keep.Add(i);
                    continue;
                }
                var local = Audit.PreviewAsset(material);
                bool blocked = project.unresolved.Contains(material);
                string decision = blocked ? "blocked" : project.recipe.entries.Any(e => e.material.Load<Material>() == material) ? "copy" : "original";
                decisions[material] = decision;
                rows.Add(material.shader.name + "\t" + AssetDatabase.GetAssetPath(material) + "\t" + decision + "\t" + AssetDatabase.GetAssetPath(material.shader) + "\t" +
                    ((local.selectedResult ?? string.Join(" ", local.errors)).Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ')));
                if (!blocked) keep.Add(i);
            }
            File.WriteAllLines("legacy-audit.tsv", rows);
            File.WriteAllText("legacy-audit.txt", project.Text);
            if (keep.Count < 2) throw new Exception("Only the stock control remained after the audit.");
            probe.GetComponent<LegacyPipelineProbe>().stage = "package";
            probe.labels = keep.Select(i => probe.labels[i]).ToArray();
            probe.source = keep.Select(i => probe.source[i]).ToArray();
            probe.reference = probe.source;
            LegacyScene.Bind(probe, probe.source);
            EditorSceneManager.SaveScene(scene, LegacyScene.PathName);
            var final = Audit.Run(new[] { LegacyScene.PathName }, true, false);
            var applied = new List<string> { "shader\tdecision" };
            foreach (var material in probe.source)
            {
                if (!decisions.TryGetValue(material, out var expected)) continue;
                bool copied = final.recipe.entries.Any(e => e.material.Load<Material>() == material);
                string actual = copied ? "copy" : "original";
                if (actual != expected) throw new Exception("Decision changed for " + material.shader.name);
                applied.Add(material.shader.name + "\t" + actual);
            }
            File.WriteAllLines("legacy-applied.tsv", applied);
            WebBuild.Apply(final);
            LegacyScene.Build();
        }
    }
}
