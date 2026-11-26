using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal static class FallbackSuggestions
    {
        const string Urp = "Universal Render Pipeline/";
        internal static Shader[] Targets(Material material, bool particleDraw = false)
        {
            if (!material || !material.shader) return Array.Empty<Shader>();
            string source = material.shader.name;
            bool particle = particleDraw || source.IndexOf("particle", StringComparison.OrdinalIgnoreCase) >= 0;
            bool unlit = source.IndexOf("unlit", StringComparison.OrdinalIgnoreCase) >= 0;
            string[] surface = unlit ? new[] { "Unlit", "Simple Lit", "Lit" } : new[] { "Lit", "Simple Lit", "Unlit" };
            string[] particles = unlit ? new[] { "Particles/Unlit", "Particles/Simple Lit", "Particles/Lit" } :
                new[] { "Particles/Lit", "Particles/Simple Lit", "Particles/Unlit" };
            return (particle ? particles.Concat(surface) : surface.Concat(particles)).Select(s => Shader.Find(Urp + s))
                .Where(s => s && s != material.shader).ToArray();
        }

        internal static bool BuiltInMaterial(Material material)
        {
            if (!material || !material.shader) return false;
            string path = AssetDatabase.GetAssetPath(material.shader);
            return path == "Resources/unity_builtin_extra" || path == "Library/unity default resources";
        }

        internal static FallbackRule Suggest(Material material, Shader target)
        {
            var rule = new FallbackRule { material = material, fallback = target };
            var source = material.shader;
            void Map(ShaderPropertyFlags flag, params string[] names)
            {
                int Find(Shader shader)
                {
                    if (flag != 0)
                        for (int i = 0; i < shader.GetPropertyCount(); i++)
                            if ((shader.GetPropertyFlags(i) & flag) != 0) return i;
                    foreach (string name in names)
                    {
                        int index = shader.FindPropertyIndex(name);
                        if (index >= 0) return index;
                    }
                    return -1;
                }
                int from = Find(source), to = Find(target);
                if (from < 0 || to < 0 || !MaterialBuilder.Compatible(source, from, target, to)) return;
                rule.properties.Add(new PropertyMap { from = source.GetPropertyName(from), to = target.GetPropertyName(to) });
            }
            Map(ShaderPropertyFlags.MainTexture, "_BaseMap", "_MainTex");
            Map(ShaderPropertyFlags.MainColor, "_BaseColor", "_Color");
            Map(0, "_BumpMap", "_NormalMap");
            Map(0, "_BumpScale", "_NormalScale");
            Map(0, "_EmissionMap", "_EmissiveColorMap");
            Map(0, "_EmissionColor", "_EmissiveColor");
            Map(0, "_Cutoff", "_AlphaCutoff");
            Map(0, "_AlphaClip");
            foreach (string key in new[] { "_ALPHATEST_ON", "_NORMALMAP", "_EMISSION" })
                if (source.keywordSpace.FindKeyword(key).isValid && target.keywordSpace.FindKeyword(key).isValid)
                    rule.keywords.Add(new KeywordMap { from = key, to = key, operation = KeywordMap.Operation.Copy });
            return rule;
        }
    }
}
