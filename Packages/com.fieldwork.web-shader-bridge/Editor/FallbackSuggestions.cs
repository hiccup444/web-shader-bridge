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
            string[] surface = LegacyDiffuse.IsSource(material) ? new[] { "Simple Lit", "Lit", "Unlit" } : unlit ? new[] { "Unlit", "Simple Lit", "Lit" } : new[] { "Lit", "Simple Lit", "Unlit" };
            string[] particles = unlit ? new[] { "Particles/Unlit", "Particles/Simple Lit", "Particles/Lit" } :
                new[] { "Particles/Lit", "Particles/Simple Lit", "Particles/Unlit" };
            var choices = (particle ? particles.Concat(surface) : surface.Concat(particles)).Select(s => Shader.Find(Urp + s));
            if (LegacyDiffuse.IsSource(material)) choices = new[] { LegacyDiffuse.TargetShader() }.Concat(choices);
            return choices.Where(s => s && s != material.shader).Distinct().ToArray();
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
            rule.legacyDiffuse = LegacyDiffuse.Supports(material, target);
            rule.standardLit = StandardLit.Supports(material, target) && StandardLit.ValidMode(material);
            rule.standardParticles = StandardParticles.Supports(material, target) && StandardParticles.ValidMode(material);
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
            if (rule.legacyDiffuse) return rule;
            if (rule.standardLit)
            {
                rule.properties.Add(new PropertyMap { from = "_GlossyReflections", to = "_EnvironmentReflections" });
                return rule;
            }
            if (rule.standardParticles)
            {
                if (StandardParticles.IsVertexLit(material))
                {
                    rule.properties.Add(new PropertyMap { from = "_EmisColor", to = "_EmissionColor" });
                    rule.properties.Add(new PropertyMap { from = "_MainTex", to = "_EmissionMap" });
                }
                return rule;
            }
            foreach (string key in new[] { "_ALPHATEST_ON", "_NORMALMAP", "_EMISSION" })
                if (source.keywordSpace.FindKeyword(key).isValid && target.keywordSpace.FindKeyword(key).isValid)
                    rule.keywords.Add(new KeywordMap { from = key, to = key, operation = KeywordMap.Operation.Copy });
            return rule;
        }

        internal static FallbackRule EarlierMapping(Material material, List<FallbackRule> rules)
        {
            if (!material || !material.shader) return null;
            var current = rules.FirstOrDefault(r => r != null && r.material == material) ??
                rules.FirstOrDefault(r => r != null && !r.material && r.shader == material.shader);
            if (current == null || current.standardLit || current.standardParticles || current.legacyDiffuse) return null;
            if (LegacyDiffuse.CanUpgrade(material, current.fallback)) return current;
            return (StandardLit.Supports(material, current.fallback) && StandardLit.ValidMode(material)) ||
                   (StandardParticles.Supports(material, current.fallback) && StandardParticles.ValidMode(material)) ? current : null;
        }

        internal static FallbackRule UpgradeStandard(Material material, FallbackRule earlier)
        {
            bool legacy = LegacyDiffuse.CanUpgrade(material, earlier.fallback);
            var rule = Suggest(material, legacy ? LegacyDiffuse.TargetShader() : earlier.fallback);
            if (legacy && !LegacyDiffuse.CanKeepOverrides(material, earlier)) throw new ArgumentException("Review the custom properties or keywords before changing this Web replacement.");
            if (!rule.standardLit && !rule.standardParticles && !rule.legacyDiffuse) throw new ArgumentException("Choose a supported Standard material and its corresponding URP shader.");
            rule.alwaysUseOnWeb = earlier.alwaysUseOnWeb;
            foreach (var map in earlier.properties)
            {
                if (rule.legacyDiffuse && LegacyDiffuse.Owns(map.to)) continue;
                if (!rule.legacyDiffuse && map.to is ("_Surface" or "_AlphaClip" or "_Blend" or "_BlendModePreserveSpecular" or "_Smoothness")) continue;
                if ((rule.standardLit && map.to == "_WorkflowMode") || (rule.standardParticles && (map.to == "_FlipbookBlending" || map.to == "_BlendOp"))) continue;
                rule.properties.RemoveAll(m => m.to == map.to);
                rule.properties.Add(map);
            }
            foreach (var map in earlier.keywords)
            {
                if (!rule.legacyDiffuse && map.operation == KeywordMap.Operation.Copy && map.from == map.to &&
                    map.to is "_ALPHATEST_ON" or "_NORMALMAP" or "_EMISSION") continue;
                rule.keywords.Add(map);
            }
            return rule;
        }
    }

    internal static class LegacyDiffuse
    {
        const string Fade = "Legacy Shaders/Transparent/Diffuse";
        const string Cutout = "Legacy Shaders/Transparent/Cutout/Diffuse";
        const string Target = "Packages/com.unity.render-pipelines.universal/Shaders/SimpleLit.shader";

        internal static bool IsSource(Material material) => FallbackSuggestions.BuiltInMaterial(material) &&
            (material.shader.name == Fade || material.shader.name == Cutout);

        internal static bool Supports(Material material, Shader target) => IsSource(material) && target && AssetDatabase.GetAssetPath(target) == Target;

        internal static Shader TargetShader() => AssetDatabase.LoadAssetAtPath<Shader>(Target);

        internal static bool CanUpgrade(Material material, Shader previous) => IsSource(material) && previous &&
            (AssetDatabase.GetAssetPath(previous) == "Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader" || Supports(material, previous));

        internal static bool Owns(string property) => property is "_Surface" or "_Blend" or "_BlendModePreserveSpecular" or
            "_AlphaClip" or "_ZWrite" or "_SrcBlend" or "_DstBlend" or "_SrcBlendAlpha" or "_DstBlendAlpha" or "_SpecularHighlights";

        internal static bool CanKeepOverrides(Material material, FallbackRule previous)
        {
            var target = TargetShader();
            if (!target) return false;
            foreach (var map in previous.properties)
            {
                if (map == null) return false;
                if (Owns(map.to)) continue;
                int from = material.shader.FindPropertyIndex(map.from), to = target.FindPropertyIndex(map.to);
                if (from < 0 || to < 0 || !MaterialBuilder.Compatible(material.shader, from, target, to)) return false;
            }
            return previous.keywords.All(map => map != null && target.keywordSpace.FindKeyword(map.to).isValid &&
                map.to is not ("_ALPHATEST_ON" or "_SURFACE_TYPE_TRANSPARENT" or "_ALPHAPREMULTIPLY_ON" or "_ALPHAMODULATE_ON" or
                    "_SPECULAR_COLOR" or "_SPECGLOSSMAP" or "_GLOSSINESS_FROM_BASE_ALPHA"));
        }

        internal static string Description(Material material) => material.shader.name == Cutout ?
            "Keeps the texture, tint and alpha cutoff. Check the cutout edges and lighting in the Web player." :
            "Keeps the texture, tint and alpha blending. Check the transparency and lighting in the Web player.";

        internal static void SetInputs(Material source, Material target)
        {
            if (!Supports(source, target.shader)) throw new ArgumentException("Use the stock URP Simple Lit shader for a Legacy Diffuse replacement.");
            bool cutout = source.shader.name == Cutout;
            target.SetFloat("_Surface", cutout ? 0 : 1);
            target.SetFloat("_AlphaClip", cutout ? 1 : 0);
            target.SetFloat("_Blend", 0);
            target.SetFloat("_BlendModePreserveSpecular", 0);
            target.SetFloat("_SpecularHighlights", 1);
        }

        internal static void Validate(Material source, Material target)
        {
            var type = Type.GetType("UnityEditor.Rendering.Universal.ShaderGUI.SimpleLitShader, Unity.RenderPipelines.Universal.Editor");
            if (type == null) throw new InvalidOperationException("Install the URP Simple Lit material inspector to prepare this replacement.");
            ((ShaderGUI)Activator.CreateInstance(type, true)).ValidateMaterial(target);
            if (source.rawRenderQueue >= 0) target.renderQueue = source.rawRenderQueue;
        }
    }

    internal static class StandardLit
    {
        const string LitPath = "Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader";
        static readonly string[] Modes = { "Opaque", "Cutout", "Fade", "Transparent with highlights" };
        static readonly Type Inspector = Type.GetType("UnityEditor.Rendering.Universal.ShaderGUI.LitShader, Unity.RenderPipelines.Universal.Editor");

        internal static bool Supports(Material source, Shader target) =>
            FallbackSuggestions.BuiltInMaterial(source) && (source.shader.name == "Standard" || source.shader.name == "Standard (Specular setup)") &&
            AssetDatabase.GetAssetPath(target) == LitPath;

        static string SmoothnessProperty(Material source)
        {
            string map = source.shader.name == "Standard" ? "_MetallicGlossMap" : "_SpecGlossMap";
            return source.GetTexture(map) || source.GetFloat("_SmoothnessTextureChannel") == 1 ? "_GlossMapScale" : "_Glossiness";
        }

        internal static bool ValidMode(Material source)
        {
            float mode = source.GetFloat("_Mode");
            return mode >= 0 && mode <= 3 && mode == (int)mode;
        }

        internal static string Description(Material source)
        {
            string gloss = SmoothnessProperty(source);
            string text = Modes[(int)source.GetFloat("_Mode")] + ". Smoothness " + source.GetFloat(gloss).ToString("0.##") +
                " from " + gloss + ". " + (source.shader.name == "Standard" ? "Metallic" : "Specular") + " workflow.";
            if (source.GetTexture("_DetailAlbedoMap") || source.GetTexture("_DetailNormalMap"))
            {
                if (source.GetFloat("_UVSec") == 1) return text + " This detail map uses UV1. Stock URP/Lit uses UV0. Choose a custom fallback to keep UV1.";
                var scale = source.GetTextureScale("_MainTex");
                if (scale.x == 0 || scale.y == 0) return text + " A zero base texture scale also flattens detail on that axis in URP/Lit.";
            }
            return text;
        }

        internal static void SetInputs(Material source, Material result)
        {
            if (!Supports(source, result.shader)) throw new ArgumentException("The Standard surface mapping requires a Built-in Standard material and URP/Lit.");
            if (!ValidMode(source)) throw new ArgumentException("Choose a Standard rendering mode on " + source.name + ".");
            int mode = (int)source.GetFloat("_Mode");
            result.SetFloat("_Surface", mode >= 2 ? 1 : 0);
            result.SetFloat("_AlphaClip", mode == 1 ? 1 : 0);
            result.SetFloat("_Blend", 0);
            result.SetFloat("_BlendModePreserveSpecular", mode == 3 ? 1 : 0);
            result.SetFloat("_WorkflowMode", source.shader.name == "Standard" ? 1 : 0);
            result.SetFloat("_Smoothness", source.GetFloat(SmoothnessProperty(source)));
        }

        internal static void Validate(Material source, Material result)
        {
            if (Inspector == null) throw new InvalidOperationException("Install the URP Lit material inspector to prepare this replacement.");
            if (result.GetTexture("_DetailAlbedoMap") || result.GetTexture("_DetailNormalMap"))
            {
                // Lit samples detail using the already transformed base UV.
                var basis = result.GetTextureScale("_BaseMap");
                var detail = result.GetTextureScale("_DetailAlbedoMap");
                var scale = new Vector2(basis.x == 0 ? 0 : detail.x / basis.x, basis.y == 0 ? 0 : detail.y / basis.y);
                var offset = result.GetTextureOffset("_DetailAlbedoMap") - Vector2.Scale(result.GetTextureOffset("_BaseMap"), scale);
                result.SetTextureScale("_DetailAlbedoMap", scale);
                result.SetTextureOffset("_DetailAlbedoMap", offset);
            }
            ((ShaderGUI)Activator.CreateInstance(Inspector, true)).ValidateMaterial(result);
            // Standard can use albedo alpha for gloss even on a transparent surface.
            if (result.GetFloat("_Surface") == 1 && result.GetFloat("_SmoothnessTextureChannel") == 1)
                result.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            if (source.rawRenderQueue >= 0) result.renderQueue = source.rawRenderQueue;
        }
    }
}
