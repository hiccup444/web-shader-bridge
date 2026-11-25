using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static partial class ComplexFixture
    {
        public static void Corpus()
        {
            ConfigurePipeline();
            using var compiler = new WebCompiler(Urp, Array.Empty<UnityEngine.Rendering.RenderPipelineAsset>());
            var lines = new List<string> { "shader\tvariant\tdecision\texpected\tdetail" };
            var failures = new List<string>();
            void Probe(string name, string expected, params string[] variants)
            {
                var shader = name.StartsWith("Assets/") || name.StartsWith("Packages/") ? AssetDatabase.LoadAssetAtPath<Shader>(name) : Shader.Find(name);
                if (!shader)
                {
                    lines.Add(name + "\t\tmissing\t" + expected + "\tShader not imported");
                    failures.Add(name + ": required shader missing.");
                    return;
                }
                var declared = new HashSet<string>(shader.keywordSpace.keywords.Select(k => k.name));
                foreach (string request in variants.Prepend(""))
                {
                    var keys = request.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (keys.Any(k => !declared.Contains(k)))
                    {
                        lines.Add(name + "\t" + request + "\tmissing\t" + expected + "\tKeyword not declared");
                        failures.Add(name + " [" + request + "]: required keyword missing.");
                        continue;
                    }
                    var selected = new HashSet<string>();
                    string issue = compiler.Check(shader, keys, selectedFallbacks: selected);
                    string detail = selected.Count == 0 ? "" : "ShaderLab Fallback: " + string.Join(", ", selected);
                    string decision = selected.Count == 0 ? "keep" : "declared-fallback";
                    if (issue != null)
                    {
                        decision = "fallback";
                        detail = issue;
                        string code = compiler.CandidateSource(shader, out string diff);
                        if (code != null)
                        {
                            var candidate = compiler.CreateCandidate(code);
                            try
                            {
                                var next = compiler.Check(candidate, keys);
                                if (next == null) { decision = "convert"; detail = diff; }
                                else detail = issue + " Candidate: " + next;
                            }
                            finally { UnityEngine.Object.DestroyImmediate(candidate); }
                        }
                    }
                    string wanted = request == "SOFTMASKABLE" &&
                        UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.coffee.softmask-for-ugui/package.json") == null ?
                        "fallback" : expected;
                    if (decision != wanted) failures.Add(shader.name + " [" + request + "]: expected " + wanted + ", got " + decision);
                    lines.Add(shader.name + "\t" + (keys.Length == 0 ? "<default>" : request) + "\t" + decision + "\t" + wanted + "\t" +
                        detail.Replace("\r", "").Replace("\n", " | ").Replace("\t", " "));
                }
            }

            string builtin = Urp ? "fallback" : "keep";
            Probe(Uts + "Toon_DoubleShadeWithFeather.shader", builtin, "_EMISSIVE_SIMPLE _OUTLINE_NML", "_EMISSIVE_ANIMATION _OUTLINE_POS");
            Probe(Uts + "Toon_DoubleShadeWithFeather_Clipping.shader", builtin, "_EMISSIVE_SIMPLE _OUTLINE_NML");
            Probe(Uts + "Tess/Toon_DoubleShadeWithFeather_Tess.shader", Urp ? "fallback" : "declared-fallback", "_EMISSIVE_SIMPLE _OUTLINE_NML");
            Probe("Assets/Upstream/Triplanar/StandardTriplanar.shader", builtin, "_NORMALMAP", "_OCCLUSIONMAP", "_NORMALMAP _OCCLUSIONMAP");
            Probe("Assets/Upstream/WaterBuiltIn/Stylized Water.shader", builtin, "SHADOWS");
            Probe("Assets/Upstream/Grass/Grass.shader", "fallback");
            Probe("Packages/com.coffee.ui-effect/Shaders/UIEffect.shader", "keep", "UNITY_UI_ALPHACLIP", "TONE_SEPIA", "SAMPLING_BLUR_FAST", "SOFTMASKABLE");
            Probe("Assets/Upstream/Kino/AnalogGlitch.shader", "keep");
            Probe("Assets/Upstream/Kino/DigitalGlitch.shader", "keep");
            Probe("Assets/Upstream/Roystan/Toon.shader", builtin, "SHADOWS_SCREEN");
            Probe("Sprites/Default", "keep", "ETC1_EXTERNAL_ALPHA");
            Probe("UI/Default", "keep", "UNITY_UI_ALPHACLIP", "UNITY_UI_CLIP_RECT");
            Probe("Skybox/Procedural", "keep", "_SUNDISK_HIGH_QUALITY");
            string[] lit = { "_NORMALMAP", "_ALPHATEST_ON", "_NORMALMAP _ALPHATEST_ON" };
            if (Urp)
            {
                Probe("Assets/Upstream/WaterURP/Water.shadergraph", "keep");
                foreach (var file in new[] { "ToonShader", "Fur/ToonShaderFur" })
                    Probe(Delt + file + ".shader", "convert", "_NORMALMAP", "_FRESNEL _SPECULAR", "_ALPHATEST_ON", "_NORMALMAP _FRESNEL _SPECULAR");
                Probe(Delt + "ToonShaderLite.shader", "convert");
                foreach (var file in new[] { "ShadowReceiver", "Toon" }) Probe(Cyan + file + ".shadergraph", "keep");
                foreach (var file in new[] { "Lit", "SimpleLit", "ComplexLit" })
                    Probe(Stock + file + ".shader", "keep", lit.Append("_EMISSION").ToArray());
                foreach (var file in new[] { "BakedLit", "Terrain/TerrainLit" }) Probe(Stock + file + ".shader", "keep", lit);
                Probe(Stock + "Unlit.shader", "keep", "_ALPHATEST_ON");
                foreach (var file in new[] { "Terrain/WavingGrass", "Nature/SpeedTree7", "Nature/SpeedTree8", "2D/Sprite-Lit-Default", "2D/Sprite-Unlit-Default" })
                    Probe(Stock + file + ".shader", "keep");
                foreach (var file in new[] { "ParticlesLit", "ParticlesSimpleLit", "ParticlesUnlit" })
                    Probe(Stock + "Particles/" + file + ".shader", "keep", lit.Concat(new[] { "_EMISSION", "_SOFTPARTICLES_ON", "_FLIPBOOKBLENDING_ON" }).ToArray());
            }
            else
            {
                foreach (var name in new[] { "Standard", "Standard (Specular setup)", "Particles/Standard Surface", "Particles/Standard Unlit" })
                    Probe(name, "keep", lit.Append("_EMISSION").ToArray());
                Probe("Nature/Terrain/Standard", "keep", lit);
                foreach (var name in new[] { "Nature/SpeedTree", "Nature/SpeedTree8", "Legacy Shaders/Diffuse", "Unlit/Transparent Cutout" })
                    Probe(name, "keep");
            }
            File.WriteAllLines("shader-corpus.tsv", lines);
            if (failures.Count != 0) throw new InvalidOperationException("See shader-corpus.tsv\n" + string.Join("\n", failures));
            Debug.Log("CORPUS " + (lines.Count - 1) + " cases passed");
        }
    }
}
