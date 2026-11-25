using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed class Audit
    {
        public readonly Recipe recipe = new Recipe();
        public readonly List<string> errors = new List<string>();
        public readonly List<string> notes = new List<string>();
        public readonly List<string> rows = new List<string>();
        internal readonly HashSet<Material> unresolved = new HashSet<Material>();
        internal readonly Dictionary<Shader, ProgramUses> programs = new Dictionary<Shader, ProgramUses>();
        readonly Dictionary<Shader, Shader> candidates = new Dictionary<Shader, Shader>();
        readonly Dictionary<Shader, string> changes = new Dictionary<Shader, string>();
        readonly ShaderInputs inputs = new ShaderInputs();
        WebCompiler compiler;
        bool urp;
        GraphResources graphResources;

        public string Text => string.Join("\n\n", errors.Select(x => "ERROR  " + x)
            .Concat(notes.Select(x => "NOTE  " + x)).Concat(rows));

        public static Audit Run(string[] scenes, bool preview, bool loose, bool interactive = false)
        {
            var audit = new Audit();
            try
            {
                var inventory = Inventory.Collect(scenes, loose, interactive);
                audit.errors.AddRange(inventory.errors);
                audit.notes.AddRange(inventory.warnings);
                audit.notes.Add("Runtime shader names and script-created keyword combinations need a player test. Register serialized material or prefab assets under Dynamic Roots.");
                if (audit.errors.Count == 0) audit.Inspect(inventory, preview, interactive);
                Directory.CreateDirectory("Library/WebShaderBridge");
                Recipe.Write("Library/WebShaderBridge/audit.txt", audit.Text);
                return audit;
            }
            finally
            {
                foreach (var shader in audit.candidates.Values) if (shader) Object.DestroyImmediate(shader);
                if (interactive) EditorUtility.ClearProgressBar();
            }
        }

        void Inspect(Inventory inventory, bool preview, bool interactive)
        {
            compiler = new WebCompiler(inventory.urp);
            urp = inventory.urp;
            if (urp) graphResources = new GraphResources(Inventory.WebPipelines());
            var covered = new HashSet<Shader>();
            var shaders = new List<Shader>();
            int index = 0;
            foreach (var item in inventory.paths.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                string path = item.Key;
                if (interactive && EditorUtility.DisplayCancelableProgressBar("Web Shader Bridge", path,
                    (float)index / inventory.paths.Count)) throw new OperationCanceledException();
                index++;
                bool used = inventory.used.Contains(path);
                var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                if (type == typeof(ShaderVariantCollection))
                    notes.Add(path + ": Unity exposes the collection count but no public variant enumerator. Exercise its global and runtime keywords in your Web player.");
                if (path.EndsWith(".vfx", StringComparison.OrdinalIgnoreCase))
                    Problem(used, path + ": supply a Web raster or particle alternative and remove this visual effect from the Web build roots.");
                if (type == typeof(Shader)) { shaders.Add(AssetDatabase.LoadAssetAtPath<Shader>(path)); continue; }
                if (type == typeof(ComputeShader))
                {
                    var compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(path);
                    string use = path + "\nUsed by " + string.Join(", ", item.Value);
                    if (BridgeSettings.instance.guardedCompute.Contains(compute)) notes.Add("Project supplies a Web compute alternative: " + use);
                    else Problem(used, use + "\nImplement a CPU or raster alternative, guard the dispatch, then register it under Guarded Compute.");
                }
                if (type != typeof(Material) && type != typeof(GameObject) && !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var material in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>())
                {
                    if (used) covered.Add(material.shader);
                    string label = (used ? "" : "Prefab only: ") + path + " (" + material.name + ")\nUsed by " + string.Join(", ", item.Value);
                    try { InspectMaterial(material, label, used, preview); }
                    catch (Exception ex) { Problem(used, label + "\n" + ex.Message, material); }
                }
            }
            foreach (var shader in shaders.Where(s => s))
            {
                string path = AssetDatabase.GetAssetPath(shader);
                graphResources?.Inspect(shader, notes);
                bool direct = inventory.paths[path].Contains(path);
                if (covered.Contains(shader) && !direct) continue;
                if (inventory.used.Contains(path)) Uses(shader).kept.Add(Array.Empty<string>());
                string issue = compiler.Check(shader, Array.Empty<string>());
                if (issue != null) Problem(inventory.used.Contains(path), path + "\n" + issue +
                    "\nUse a Web-compatible shader for direct shader loads, or register a material and load that material.");
                else rows.Add("Original shader: " + path + " [default]");
            }
        }

        void Problem(bool used, string message, Material material = null)
        {
            if (used)
            {
                errors.Add(message);
                if (material) unresolved.Add(material);
            }
            else notes.Add(message);
        }

        void InspectMaterial(Material material, string label, bool used, bool preview)
        {
            Shader source = material.shader;
            graphResources?.Inspect(source, notes);
            var keys = source ? DeclaredKeywords(material) : Array.Empty<string>();
            string issue = compiler.Check(source, keys);
            if (issue == null)
            {
                if (used) Uses(source).kept.Add(keys);
                rows.Add("Original: " + label + "\n" + source.name + " [" + string.Join(" ", keys) + "]");
                return;
            }
            if (!preview) { Problem(used, label + "\n" + issue + "\nPreview a candidate or configure a fallback.", material); return; }

            var settings = BridgeSettings.instance;
            var rules = settings.fallbacks.Where(r => r != null && r.material == material).ToList();
            if (rules.Count == 0) rules = settings.fallbacks.Where(r => r != null && !r.material && r.shader && r.shader == source).ToList();
            if (rules.Count > 1) { Problem(used, label + "\nRemove duplicate rules for this material or shader.", material); return; }
            var rule = rules.SingleOrDefault();
            Shader target = rule?.fallback;
            bool convert = rule == null;
            string diff = "";
            if (convert && source)
            {
                if (!candidates.TryGetValue(source, out target))
                {
                    string code = ShaderSource.Candidate(source, out diff, urp);
                    target = code == null ? null : ShaderUtil.CreateShaderAsset(code, false);
                    candidates.Add(source, target);
                    changes.Add(source, diff);
                }
                diff = changes[source];
            }
            if (!target)
            {
                string include = issue != null && issue.IndexOf("open include", StringComparison.OrdinalIgnoreCase) >= 0 ?
                    "\nRestore the named include, install its package, or disable the material feature that uses it." : "";
                Problem(used, label + "\n" + issue + include + "\nAssign a Web raster fallback in the shader or material rule." +
                    (source && ShaderSource.NeedsCustom(ShaderSource.WithoutComments(ShaderSource.Read(source))) ? " Replace dependent GPU effects in project code." : ""), material);
                return;
            }
            var maps = rule?.properties ?? new List<PropertyMap>();
            graphResources?.Inspect(target, notes);
            var replacement = MaterialBuilder.Create(material, target, maps, rule?.keywords, convert);
            try
            {
                var targetKeys = DeclaredKeywords(replacement);
                var failure = compiler.Check(target, targetKeys);
                if (failure != null) { Problem(used, label + "\n" + issue + "\nCandidate failed: " + failure + "\nChoose another fallback.", material); return; }
                string change = convert ? diff : string.Join("\n", maps.Select(m => m.from + " -> " + m.to));
                if (rule?.keywords != null)
                    foreach (var k in rule.keywords)
                        change += "\n" + (k.operation == KeywordMap.Operation.Copy ? k.from + " -> " : k.operation + " ") +
                            k.to + " (" + (replacement.IsKeywordEnabled(k.to) ? "on" : "off") + ")";
                rows.Add((convert ? "Convert: " : "Fallback: ") + label + "\n" + issue + "\n=> " + target.name + "\n" + change);
                if (!used) return;
                if (source) Uses(source).replaced.Add(keys);
                if (!convert) Uses(target).kept.Add(targetKeys);
                var shader = convert ? source : target;
                recipe.entries.Add(new Entry
                {
                    material = AssetKey.Of(material),
                    shader = AssetKey.Of(shader),
                    convert = convert,
                    urp = convert && urp,
                    properties = maps,
                    keywords = rule?.keywords,
                    inputHash = Recipe.Hash(
                        inputs.Fingerprint(source) + "|" + inputs.Fingerprint(shader) + "|" +
                        string.Join(" ", keys) + "|" + string.Join(" ", targetKeys) + "|" + change)
                });
            }
            finally { Object.DestroyImmediate(replacement); }
        }

        static string[] DeclaredKeywords(Material material) => material.shaderKeywords
            .Where(k => material.shader.keywordSpace.FindKeyword(k).isValid)
            .OrderBy(k => k, StringComparer.Ordinal).ToArray();

        ProgramUses Uses(Shader shader)
        {
            if (!programs.TryGetValue(shader, out var uses)) programs[shader] = uses = new ProgramUses();
            return uses;
        }
    }
}
