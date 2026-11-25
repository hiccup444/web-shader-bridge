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
            using var compiler = new WebCompiler(Urp, Array.Empty<UnityEngine.Rendering.RenderPipelineAsset>());
            var rows = new List<string> { "shader\tkeywords\tdecision\texpected\tissue" };
            var failures = new List<string>();
            void Visit(Shader shader, string expected, params string[] dimensions)
            {
                if (!shader) throw new Exception("Missing matrix shader.");
                var declared = new HashSet<string>(shader.keywordSpace.keywords.Select(k => k.name));
                var variants = new List<string[]> { Array.Empty<string>() };
                foreach (string dimension in dimensions)
                {
                    var values = dimension.Split('|');

                    variants = variants.SelectMany(keys => values.Select(value => value.Length == 0 ? keys : keys.Append(value).ToArray())).ToList();
                }
                Shader candidate = null;
                bool attempted = false;
                try
                {
                    foreach (var keys in variants)
                    {
                        if (keys.Any(k => !declared.Contains(k)))
                        {
                            string missing = shader.name + " [" + string.Join(" ", keys) + "]: required keyword missing.";
                            failures.Add(missing);
                            rows.Add(shader.name + "\t" + string.Join(" ", keys) + "\tmissing\t" + expected + "\t" + missing);
                            continue;
                        }
                        string detail = compiler.Check(shader, keys), result = "keep";
                        if (detail != null)
                        {
                            if (!attempted)
                            {
                                var code = compiler.CandidateSource(shader, out _);
                                if (code != null) candidate = compiler.CreateCandidate(code);
                                attempted = true;
                            }
                            if (candidate) detail = compiler.Check(candidate, keys);
                            result = detail == null ? "convert" : "unresolved";
                        }
                        if (result != expected)
                            failures.Add(shader.name + " [" + string.Join(" ", keys) + "]: expected " + expected + ", got " + result);
                        rows.Add(shader.name + "\t" + (keys.Length == 0 ? "<default>" : string.Join(" ", keys)) + "\t" + result + "\t" + expected + "\t" +
                            (detail ?? "").Replace("\r", "").Replace("\n", " | ").Replace("\t", " "));
                    }
                }
                finally { if (candidate) UnityEngine.Object.DestroyImmediate(candidate); }
                File.WriteAllLines("variant-matrix.tsv", rows);
            }

            if (Urp)
            {
                Visit(At(Stock + "Lit.shader"), "keep", "|_NORMALMAP", "|_ALPHATEST_ON", "|_EMISSION", "|_MAIN_LIGHT_SHADOWS|_MAIN_LIGHT_SHADOWS_CASCADE",
                    "|_ADDITIONAL_LIGHTS_VERTEX|_ADDITIONAL_LIGHTS", "|FOG_LINEAR");
                Visit(At(Stock + "Terrain/TerrainLit.shader"), "keep", "|_NORMALMAP", "|_TERRAIN_BLEND_HEIGHT", "|_TERRAIN_INSTANCED_PERPIXEL_NORMAL",
                    "|_MAIN_LIGHT_SHADOWS", "|_ADDITIONAL_LIGHTS", "|INSTANCING_ON");
                Visit(At(Stock + "Particles/ParticlesLit.shader"), "keep", "|_NORMALMAP", "|_SOFTPARTICLES_ON", "|_FLIPBOOKBLENDING_ON", "|_ALPHATEST_ON", "|_EMISSION");
                Visit(At(Stock + "Nature/SpeedTree8.shader"), "keep", "_WINDQUALITY_NONE|_WINDQUALITY_FAST|_WINDQUALITY_BEST", "|EFFECT_BUMP", "|EFFECT_BILLBOARD", "|_MAIN_LIGHT_SHADOWS", "|FOG_LINEAR");
                foreach (string path in new[] { "ToonShader", "Fur/ToonShaderFur" })
                    Visit(At(Delt + path + ".shader"), "convert", "|_NORMALMAP", "|_FRESNEL", "|_SPECULAR", "|_ALPHATEST_ON", "|_EMISSION", "|_RAMP_TRIPLE");
                Visit(At(Cyan + "Toon.shadergraph"), "keep", "|_SPECULAR_ON", "|_ADDITIONAL_LIGHTS", "|_MAIN_LIGHT_SHADOWS", "|FOG_LINEAR");
            }
            else
            {
                Visit(Shader.Find("Standard"), "keep", "|_NORMALMAP", "|_ALPHATEST_ON|_ALPHABLEND_ON", "|_EMISSION", "|_METALLICGLOSSMAP", "|_DETAIL_MULX2",
                    "|SHADOWS_SCREEN", "|FOG_LINEAR");
                Visit(Shader.Find("Particles/Standard Surface"), "keep", "|_NORMALMAP", "|_EMISSION", "|_ALPHATEST_ON", "|FOG_LINEAR");
                Visit(Shader.Find("Nature/SpeedTree"), "keep", "GEOM_TYPE_BRANCH|GEOM_TYPE_FROND|GEOM_TYPE_LEAF", "|EFFECT_BUMP", "|EFFECT_HUE_VARIATION",
                    "|LOD_FADE_CROSSFADE", "|FOG_LINEAR");
                Visit(Shader.Find("Nature/SpeedTree8"), "keep", "_WINDQUALITY_NONE|_WINDQUALITY_FAST|_WINDQUALITY_BEST", "|EFFECT_BUMP", "|EFFECT_BILLBOARD", "|FOG_LINEAR");
                Visit(At("Assets/Upstream/Triplanar/StandardTriplanar.shader"), "keep", "|_NORMALMAP", "|_OCCLUSIONMAP", "|SHADOWS_SCREEN", "|FOG_LINEAR");
                foreach (string suffix in new[] { "", "_Clipping" })
                    Visit(At(Uts + "Toon_DoubleShadeWithFeather" + suffix + ".shader"), "keep", "_EMISSIVE_SIMPLE|_EMISSIVE_ANIMATION", "_OUTLINE_NML|_OUTLINE_POS",
                        "|SHADOWS_SCREEN", "|FOG_LINEAR|FOG_EXP2");
            }
            if (failures.Count != 0) throw new InvalidOperationException("See variant-matrix.tsv\n" + string.Join("\n", failures));
            UnityEngine.Debug.Log("VARIANT MATRIX " + (rows.Count - 1) + " in " + watch.Elapsed.TotalSeconds.ToString("F1") + " s");
        }
    }
}
