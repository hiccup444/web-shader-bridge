using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static partial class ComplexFixture
    {
        public static void Stress()
        {
            ConfigurePipeline();
            var watch = Stopwatch.StartNew();
            var compiler = new WebCompiler(Urp);
            var rows = new List<string> { "shader\tkeywords\tdecision\tissue" };
            void Visit(Shader shader, params string[] dimensions)
            {
                if (!shader) throw new Exception("Missing matrix shader.");
                var declared = new HashSet<string>(shader.keywordSpace.keywords.Select(k => k.name));
                var variants = new List<string[]> { Array.Empty<string>() };
                foreach (string dimension in dimensions)
                {
                    var values = dimension.Split('|').Where(s => s.Length == 0 || declared.Contains(s)).Distinct().ToArray();
                    if (values.Length == 0) continue;
                    variants = variants.SelectMany(keys => values.Select(value => value.Length == 0 ? keys : keys.Append(value).ToArray())).ToList();
                }
                Shader candidate = null;
                bool attempted = false;
                try
                {
                    foreach (var keys in variants)
                    {
                        string detail = compiler.Check(shader, keys), result = "keep";
                        if (detail != null)
                        {
                            if (!attempted)
                            {
                                var code = ShaderSource.Candidate(shader, out _, Urp);
                                if (code != null) candidate = ShaderUtil.CreateShaderAsset(code, false);
                                attempted = true;
                            }
                            if (candidate) detail = compiler.Check(candidate, keys);
                            result = detail == null ? "convert" : "unresolved";
                        }
                        rows.Add(shader.name + "\t" + (keys.Length == 0 ? "<default>" : string.Join(" ", keys)) + "\t" + result + "\t" +
                            (detail ?? "").Replace("\r", "").Replace("\n", " | ").Replace("\t", " "));
                    }
                }
                finally { if (candidate) UnityEngine.Object.DestroyImmediate(candidate); }
                File.WriteAllLines("variant-matrix.tsv", rows);
            }

            if (Urp)
            {
                Visit(At(Stock + "Lit.shader"), "|_NORMALMAP", "|_ALPHATEST_ON", "|_EMISSION", "|_MAIN_LIGHT_SHADOWS|_MAIN_LIGHT_SHADOWS_CASCADE",
                    "|_ADDITIONAL_LIGHTS_VERTEX|_ADDITIONAL_LIGHTS", "|FOG_LINEAR");
                Visit(At(Stock + "Terrain/TerrainLit.shader"), "|_NORMALMAP", "|_TERRAIN_BLEND_HEIGHT", "|_TERRAIN_INSTANCED_PERPIXEL_NORMAL",
                    "|_MAIN_LIGHT_SHADOWS", "|_ADDITIONAL_LIGHTS", "|INSTANCING_ON");
                Visit(At(Stock + "Particles/ParticlesLit.shader"), "|_NORMALMAP", "|_SOFTPARTICLES_ON", "|_FLIPBOOKBLENDING_ON", "|_ALPHATEST_ON", "|_EMISSION");
                Visit(At(Stock + "Nature/SpeedTree8.shader"), "_WINDQUALITY_NONE|_WINDQUALITY_FAST|_WINDQUALITY_BEST", "|EFFECT_BUMP", "|EFFECT_BILLBOARD", "|_MAIN_LIGHT_SHADOWS", "|FOG_LINEAR");
                foreach (string path in new[] { "ToonShader", "Fur/ToonShaderFur" })
                    Visit(At(Delt + path + ".shader"), "|_NORMALMAP", "|_FRESNEL", "|_SPECULAR", "|_ALPHATEST_ON", "|_EMISSION", "|_RAMP_TRIPLE");
                Visit(At(Cyan + "Toon.shadergraph"), "|_SPECULAR_ON", "|_ADDITIONAL_LIGHTS", "|_MAIN_LIGHT_SHADOWS", "|FOG_LINEAR");
            }
            else
            {
                Visit(Shader.Find("Standard"), "|_NORMALMAP", "|_ALPHATEST_ON|_ALPHABLEND_ON", "|_EMISSION", "|_METALLICGLOSSMAP", "|_DETAIL_MULX2",
                    "|SHADOWS_SCREEN", "|FOG_LINEAR");
                Visit(Shader.Find("Particles/Standard Surface"), "|_NORMALMAP", "|_EMISSION", "|_SOFTPARTICLES_ON", "|_ALPHATEST_ON", "|FOG_LINEAR");
                Visit(Shader.Find("Nature/SpeedTree"), "GEOM_TYPE_BRANCH|GEOM_TYPE_FROND|GEOM_TYPE_LEAF", "|EFFECT_BUMP", "|EFFECT_HUE_VARIATION",
                    "|LOD_FADE_CROSSFADE", "|FOG_LINEAR");
                Visit(Shader.Find("Nature/SpeedTree8"), "_WINDQUALITY_NONE|_WINDQUALITY_FAST|_WINDQUALITY_BEST", "|EFFECT_BUMP", "|EFFECT_BILLBOARD", "|FOG_LINEAR");
                Visit(At("Assets/Upstream/Triplanar/StandardTriplanar.shader"), "|_NORMALMAP", "|_OCCLUSIONMAP", "|SHADOWS_SCREEN", "|FOG_LINEAR");
                foreach (string suffix in new[] { "", "_Clipping" })
                    Visit(At(Uts + "Toon_DoubleShadeWithFeather" + suffix + ".shader"), "_EMISSIVE_SIMPLE|_EMISSIVE_ANIMATION", "_OUTLINE_NML|_OUTLINE_POS",
                        "|SHADOWS_SCREEN", "|FOG_LINEAR|FOG_EXP2");
            }
            UnityEngine.Debug.Log("VARIANT MATRIX " + (rows.Count - 1) + " in " + watch.Elapsed.TotalSeconds.ToString("F1") + " s");
        }
    }
}
