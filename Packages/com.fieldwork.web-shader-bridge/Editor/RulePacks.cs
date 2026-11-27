using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    [Serializable]
    internal sealed class RulePack
    {
        public int version;
        public string name;
        public PackRule[] rules;
    }

    [Serializable]
    internal sealed class PackRule
    {
        public string source, target, sourceFile, targetFile, sourceGuid, targetGuid, note;
        public bool alwaysUseOnWeb, standardLit, standardParticles, legacyDiffuse;
        public List<PropertyMap> properties = new List<PropertyMap>();
        public List<KeywordMap> keywords = new List<KeywordMap>();
    }

    internal static class RulePacks
    {
        internal const string Starter = "Packages/com.fieldwork.web-shader-bridge/Editor/StarterRules.json";

        internal static RulePack Read(string json)
        {
            RulePack pack;
            try { pack = JsonUtility.FromJson<RulePack>(json); }
            catch (ArgumentException e) { throw new InvalidDataException("This file contains invalid JSON. Choose a Web Shader Bridge rule pack.", e); }
            if (pack == null || pack.version != 1 || pack.rules == null || pack.rules.Length == 0 ||
                pack.rules.Any(r => r == null || string.IsNullOrWhiteSpace(r.source) || string.IsNullOrWhiteSpace(r.target)))
                throw new InvalidDataException("Choose a version 1 Web Shader Bridge rule pack with named source and target shaders.");
            return pack;
        }

        static Shader Find(string name, string file, string guid)
        {
            if (!string.IsNullOrEmpty(guid))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var shader = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (shader && shader.name == name) return shader;
            }
            if (string.IsNullOrEmpty(file)) return Shader.Find(name);
            // TCP2 uses a custom importer and can install more than one copy.
            var matches = AssetDatabase.FindAssets("t:Shader " + file).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => string.Equals(Path.GetFileNameWithoutExtension(p), file, StringComparison.OrdinalIgnoreCase))
                .Select(p => AssetDatabase.LoadAssetAtPath<Shader>(p)).Where(s => s && (s.name == name || name.EndsWith("/", StringComparison.Ordinal) && s.name.StartsWith(name, StringComparison.Ordinal))).Take(2).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        internal static FallbackRule Resolve(PackRule item, IEnumerable<FallbackRule> existing, out string status)
        {
            var source = Find(item.source, item.sourceFile, item.sourceGuid);
            var target = Find(item.target, item.targetFile, item.targetGuid);
            if (!source) { status = "Install the source shader " + (string.IsNullOrEmpty(item.sourceFile) ? item.source : item.sourceFile) + "."; return null; }
            if (!target) { status = "Install the replacement shader " + (string.IsNullOrEmpty(item.targetFile) ? item.target : item.targetFile) + "."; return null; }
            if (source == target) { status = "Choose two different shaders."; return null; }
            if (existing.Any(r => r != null && !r.material && r.shader == source)) { status = "A shared rule already exists."; return null; }
            var rule = new FallbackRule { shader = source, fallback = target, alwaysUseOnWeb = item.alwaysUseOnWeb,
                properties = item.properties ?? new List<PropertyMap>(), keywords = item.keywords ?? new List<KeywordMap>(),
                legacyDiffuse = item.legacyDiffuse, standardLit = item.standardLit, standardParticles = item.standardParticles };
            var sample = new Material(source);
            try
            {
                var result = MaterialBuilder.Create(sample, target, rule.properties, rule.keywords, false, rule.standardLit, rule.standardParticles, rule.legacyDiffuse);
                UnityEngine.Object.DestroyImmediate(result);
            }
            catch (Exception e) { status = e.Message; return null; }
            finally { UnityEngine.Object.DestroyImmediate(sample); }
            status = rule.alwaysUseOnWeb ? "Replaces the original on Web, even when it compiles." : "Available when the original fails the Web check.";
            return rule;
        }

        internal static string Export(IEnumerable<FallbackRule> rules)
        {
            string ProjectPath(Shader shader)
            {
                string path = AssetDatabase.GetAssetPath(shader);
                return path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal) ? path : "";
            }
            var items = rules.Where(r => r != null && !r.material && r.shader && r.fallback).Select(r => new PackRule {
                source = r.shader.name, target = r.fallback.name,
                sourceGuid = AssetDatabase.AssetPathToGUID(ProjectPath(r.shader)), targetGuid = AssetDatabase.AssetPathToGUID(ProjectPath(r.fallback)),
                sourceFile = Path.GetFileNameWithoutExtension(ProjectPath(r.shader)), targetFile = Path.GetFileNameWithoutExtension(ProjectPath(r.fallback)),
                properties = r.properties, keywords = r.keywords,
                alwaysUseOnWeb = r.alwaysUseOnWeb, standardLit = r.standardLit, standardParticles = r.standardParticles,
                legacyDiffuse = r.legacyDiffuse }).ToArray();
            if (items.Length == 0) throw new InvalidOperationException("Add a shared shader rule before exporting a pack.");
            return JsonUtility.ToJson(new RulePack { version = 1, name = "Shared Web shader rules", rules = items }, true);
        }
    }
}
