using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class StockSurfaceAudit
    {
        public static void Compare()
        {
            string path = "Assets/StockSurfaces.unity";
            var scene = EditorSceneManager.OpenScene(path);
            var probe = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<StockSurfaceView>()).Single();
            var bindings = new Dictionary<Material, GameObject>();
            foreach (var material in probe.materials)
            {
                var obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                obj.name = "Binding " + material.name;
                var renderer = obj.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.enabled = false;
                bindings.Add(material, obj);
            }
            EditorSceneManager.SaveScene(scene, path);
            var audit = Audit.Run(new[] { path }, true, false);
            var rows = new List<string> { "shader\tdecision\tsuggested_shader\tsource_queue\tsuggested_queue\tdiagnostic" };
            var keep = new List<Material>();
            foreach (var m in probe.materials)
            {
                bool blocked = audit.unresolved.Contains(m);
                string action = blocked ? "blocked" : audit.recipe.entries.Any(e => e.material.Load<Material>() == m) ? "copy" : "original";
                var local = Audit.PreviewAsset(m);
                var targets = FallbackSuggestions.Targets(m);
                string suggested = "", queue = "";
                if (blocked && targets.Length > 0)
                {
                    var rule = FallbackSuggestions.Suggest(m, targets[0]);
                    var proposed = MaterialBuilder.Create(m, rule.fallback, rule.properties, rule.keywords, false, rule.standardLit, rule.standardParticles, rule.legacyDiffuse);
                    suggested = proposed.shader.name;
                    queue = proposed.renderQueue.ToString();
                    UnityEngine.Object.DestroyImmediate(proposed);
                }
                rows.Add(m.shader.name + "\t" + action + "\t" + suggested + "\t" + m.renderQueue + "\t" + queue + "\t" +
                    (local.selectedResult ?? string.Join(" ", local.errors)).Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' '));
                if (blocked) UnityEngine.Object.DestroyImmediate(bindings[m]);
                else keep.Add(m);
            }
            File.WriteAllLines("stock-audit.tsv", rows);
            probe.stage = "package";
            probe.materials = keep.ToArray();
            probe.mesh.sharedMaterial = keep[0];
            EditorSceneManager.SaveScene(scene, path);
            var final = Audit.Run(new[] { path }, true, false);
            WebBuild.Apply(final);
            StockSurfaceBuild.Build();
        }
    }
}
