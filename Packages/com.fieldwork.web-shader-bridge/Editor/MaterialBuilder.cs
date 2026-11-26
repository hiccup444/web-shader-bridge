using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal static class MaterialBuilder
    {
        public static Material Create(Material source, Shader target, List<PropertyMap> properties, List<KeywordMap> keywords = null,
            bool sameLayout = false, bool standardLit = false, bool standardParticles = false, bool legacyDiffuse = false)
        {
            var result = new Material(target) { name = source.name + " (Web)" };
            try
            {
                // Unity can validate and dirty the input when copying material properties.
                Material root = source;
                while (root.parent) root = root.parent;
                var copy = UnityEngine.Object.Instantiate(root);
                try
                {
                    if (sameLayout) result.CopyPropertiesFromMaterial(copy);
                    else result.CopyMatchingPropertiesFromMaterial(copy);
                }
                finally { UnityEngine.Object.DestroyImmediate(copy); }
                if (source.parent) CopyVariantValues(source, root, result);
                result.enableInstancing = source.enableInstancing;
                result.doubleSidedGI = source.doubleSidedGI;
                result.globalIlluminationFlags = source.globalIlluminationFlags;
                result.renderQueue = source.rawRenderQueue;
                result.shaderKeywords = source.shaderKeywords.Where(k => target.keywordSpace.FindKeyword(k).isValid).ToArray();
                if (legacyDiffuse) LegacyDiffuse.SetInputs(source, result);
                if (standardLit) StandardLit.SetInputs(source, result);
                if (standardParticles) StandardParticles.SetInputs(source, result);
                var destinations = new HashSet<string>();
                foreach (var map in properties)
                {
                    if (map == null || string.IsNullOrEmpty(map.from) || string.IsNullOrEmpty(map.to) ||
                        !source.HasProperty(map.from) || !result.HasProperty(map.to))
                        throw new ArgumentException("Check the source and destination property names on " + source.name + ".");
                    if (!destinations.Add(map.to)) throw new ArgumentException("Duplicate destination property " + map.to);
                    int from = source.shader.FindPropertyIndex(map.from);
                    int to = target.FindPropertyIndex(map.to);
                    var kind = source.shader.GetPropertyType(from);
                    var dest = target.GetPropertyType(to);
                    if (kind != dest && !(Scalar(kind) && Scalar(dest)))
                        throw new ArgumentException("Property types differ: " + map.from + " -> " + map.to);
                    if (kind == ShaderPropertyType.Texture && source.shader.GetPropertyTextureDimension(from) != target.GetPropertyTextureDimension(to))
                        throw new ArgumentException("Texture dimensions differ: " + map.from + " -> " + map.to);
                    CopyValue(source, result, map.from, map.to, kind);
                }
                if (legacyDiffuse) LegacyDiffuse.Validate(source, result);
                if (standardLit) StandardLit.Validate(source, result);
                if (standardParticles) StandardParticles.Validate(source, result);
                CopyRenderState(source, result, standardLit || standardParticles || legacyDiffuse);
                if (keywords != null) ApplyKeywords(source, result, keywords);
                return result;
            }
            catch { UnityEngine.Object.DestroyImmediate(result); throw; }
        }

        static bool Scalar(ShaderPropertyType kind) => kind == ShaderPropertyType.Float || kind == ShaderPropertyType.Range;

        internal static bool Compatible(Shader source, int from, Shader target, int to)
        {
            var a = source.GetPropertyType(from);
            var b = target.GetPropertyType(to);
            if (a == ShaderPropertyType.Texture && b == a) return source.GetPropertyTextureDimension(from) == target.GetPropertyTextureDimension(to);
            return a == b || Scalar(a) && Scalar(b);
        }

        static void CopyVariantValues(Material source, Material root, Material result)
        {
            // A cloned variant can omit texture bindings inherited from its parent.
            var target = result.shader;
            for (int to = 0; to < target.GetPropertyCount(); to++)
            {
                string name = target.GetPropertyName(to);
                int from = source.shader.FindPropertyIndex(name);
                if (from < 0) continue;
                if (!Compatible(source.shader, from, target, to)) continue;
                var owner = PropertyOwner(source, name);
                if (owner != root) CopyValue(owner, result, name, name, source.shader.GetPropertyType(from));
            }
        }

        static Material PropertyOwner(Material source, string name)
        {
            while (source.parent && !source.IsPropertyOverriden(name)) source = source.parent;
            return source;
        }

        static void CopyValue(Material source, Material result, string from, string to, ShaderPropertyType kind)
        {
            source = PropertyOwner(source, from);
            switch (kind)
            {
                case ShaderPropertyType.Float:
                case ShaderPropertyType.Range: result.SetFloat(to, source.GetFloat(from)); break;
                case ShaderPropertyType.Int: result.SetInteger(to, source.GetInteger(from)); break;
                case ShaderPropertyType.Color: result.SetColor(to, source.GetColor(from)); break;
                case ShaderPropertyType.Vector: result.SetVector(to, source.GetVector(from)); break;
                case ShaderPropertyType.Texture:
                    result.SetTexture(to, source.GetTexture(from));
                    result.SetTextureScale(to, source.GetTextureScale(from));
                    result.SetTextureOffset(to, source.GetTextureOffset(from));
                    break;
            }
        }

        static void CopyRenderState(Material source, Material result, bool validatedSurface)
        {
            var tags = new HashSet<string>(StringComparer.Ordinal);
            var passes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (Material parent = source; parent; parent = parent.parent)
            {
                using (var state = new SerializedObject(parent))
                {
                    var tagMap = state.FindProperty("stringTagMap");
                    var disabled = state.FindProperty("disabledShaderPasses");
                    if (tagMap != null)
                        for (int i = 0; i < tagMap.arraySize; i++)
                            tags.Add(tagMap.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue);
                    if (disabled != null)
                        for (int i = 0; i < disabled.arraySize; i++) passes.Add(disabled.GetArrayElementAtIndex(i).stringValue);
                }
            }
            foreach (string tag in tags)
                if (!validatedSurface || tag != "RenderType") result.SetOverrideTag(tag, source.GetTag(tag, false, ""));
            foreach (string pass in passes)
            {
                bool enabled = source.GetShaderPassEnabled(pass);
                if (!validatedSurface || !enabled) result.SetShaderPassEnabled(pass, enabled);
            }
        }

        static void ApplyKeywords(Material source, Material result, List<KeywordMap> rules)
        {
            var destinations = new HashSet<string>();
            foreach (var rule in rules)
            {
                if (rule == null || string.IsNullOrWhiteSpace(rule.to) || !result.shader.keywordSpace.FindKeyword(rule.to).isValid)
                    throw new ArgumentException("Check the destination keyword on " + result.shader.name + ": " + rule?.to);
                if (!destinations.Add(rule.to)) throw new ArgumentException("Duplicate destination keyword " + rule.to);
                bool enabled;
                switch (rule.operation)
                {
                    case KeywordMap.Operation.Copy:
                        if (string.IsNullOrWhiteSpace(rule.from) || !source.shader.keywordSpace.FindKeyword(rule.from).isValid)
                            throw new ArgumentException("Check the source keyword on " + source.shader.name + ": " + rule.from);
                        enabled = source.IsKeywordEnabled(rule.from);
                        break;
                    case KeywordMap.Operation.Enable: enabled = true; break;
                    case KeywordMap.Operation.Disable: enabled = false; break;
                    default: throw new ArgumentException("Unknown keyword operation for " + rule.to);
                }
                result.SetKeyword(result.shader.keywordSpace.FindKeyword(rule.to), enabled);
            }
        }
    }
}
