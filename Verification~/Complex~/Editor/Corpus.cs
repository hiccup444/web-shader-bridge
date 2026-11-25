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
            var compiler = new WebCompiler(Urp);
            var lines = new List<string> { "shader\tvariant\tdecision\tdetail" };
            void Probe(string name, params string[] variants)
            {
                var shader = name.StartsWith("Assets/") || name.StartsWith("Packages/") ? AssetDatabase.LoadAssetAtPath<Shader>(name) : Shader.Find(name);
                if (!shader) { lines.Add(name + "\t\tmissing\tShader not imported"); return; }
                var declared = new HashSet<string>(shader.keywordSpace.keywords.Select(k => k.name));
                foreach (string request in variants.Prepend(""))
                {
                    var keys = request.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (keys.Any(k => !declared.Contains(k))) continue;
                    string issue = compiler.Check(shader, keys);
                    string detail = "", decision = "keep";
                    if (issue != null)
                    {
                        decision = "fallback";
                        detail = issue;
                        string code = ShaderSource.Candidate(shader, out string diff, Urp);
                        if (code != null)
                        {
                            var candidate = ShaderUtil.CreateShaderAsset(code, false);
                            try
                            {
                                var next = compiler.Check(candidate, keys);
                                if (next == null) { decision = "convert"; detail = diff; }
                                else detail = issue + " Candidate: " + next;
                            }
                            finally { UnityEngine.Object.DestroyImmediate(candidate); }
                        }
                    }
                    lines.Add(shader.name + "\t" + (keys.Length == 0 ? "<default>" : request) + "\t" + decision + "\t" +
                        detail.Replace("\r", "").Replace("\n", " | ").Replace("\t", " "));
                }
            }

            Probe(Uts + "Toon_DoubleShadeWithFeather.shader", "_EMISSIVE_SIMPLE _OUTLINE_NML", "_EMISSIVE_ANIMATION _OUTLINE_POS");
            Probe(Uts + "Toon_DoubleShadeWithFeather_Clipping.shader", "_EMISSIVE_SIMPLE _OUTLINE_NML");
            Probe(Uts + "Tess/Toon_DoubleShadeWithFeather_Tess.shader", "_EMISSIVE_SIMPLE _OUTLINE_NML");
            Probe("Assets/Upstream/Triplanar/StandardTriplanar.shader", "_NORMALMAP", "_OCCLUSIONMAP", "_NORMALMAP _OCCLUSIONMAP");
            Probe("Assets/Upstream/WaterBuiltIn/Stylized Water.shader", "SHADOWS");
            Probe("Assets/Upstream/Grass/Grass.shader");
            Probe("Packages/com.coffee.ui-effect/Shaders/UIEffect.shader", "UNITY_UI_ALPHACLIP", "TONE_SEPIA", "SAMPLING_BLUR_FAST", "SOFTMASKABLE");
            Probe("Assets/Upstream/Kino/AnalogGlitch.shader");
            Probe("Assets/Upstream/Kino/DigitalGlitch.shader");
            Probe("Assets/Upstream/Roystan/Toon.shader","SHADOWS_SCREEN","FOG_LINEAR");
            Probe("Sprites/Default", "ETC1_EXTERNAL_ALPHA");
            Probe("UI/Default", "UNITY_UI_ALPHACLIP", "UNITY_UI_CLIP_RECT");
            Probe("Skybox/Procedural", "_SUNDISK_HIGH_QUALITY");
            if (Urp)
            {
                Probe("Assets/Upstream/WaterURP/Water.shadergraph");
                foreach (var file in new[] { "ToonShader", "ToonShaderLite", "Fur/ToonShaderFur" })
                    Probe(Delt + file + ".shader", "_NORMALMAP", "_FRESNEL _SPECULAR", "_ALPHATEST_ON", "_NORMALMAP _FRESNEL _SPECULAR");
                foreach (var file in new[] { "ShadowReceiver", "Toon" }) Probe(Cyan + file + ".shadergraph");
                foreach (var file in new[]{"Lit","SimpleLit","ComplexLit","BakedLit","Unlit","Terrain/TerrainLit","Terrain/WavingGrass",
                    "Nature/SpeedTree7","Nature/SpeedTree8","Particles/ParticlesLit","Particles/ParticlesSimpleLit","Particles/ParticlesUnlit",
                    "2D/Sprite-Lit-Default","2D/Sprite-Unlit-Default"})
                    Probe("Packages/com.unity.render-pipelines.universal/Shaders/" + file + ".shader", "_NORMALMAP", "_ALPHATEST_ON",
                        "_NORMALMAP _ALPHATEST_ON", "_EMISSION", "_SOFTPARTICLES_ON", "_FLIPBOOKBLENDING_ON", "_TERRAIN_NORMAL_MAP");
            }
            else
            {
                foreach (var name in new[]{"Standard","Standard (Specular setup)","Particles/Standard Surface","Particles/Standard Unlit",
                    "Nature/SpeedTree","Nature/SpeedTree8","Nature/Terrain/Standard","Legacy Shaders/Diffuse","Unlit/Transparent Cutout"})
                    Probe(name, "_NORMALMAP", "_ALPHATEST_ON", "_NORMALMAP _ALPHATEST_ON", "_EMISSION", "_SOFTPARTICLES_ON");
            }
            File.WriteAllLines("shader-corpus.tsv", lines);
            Debug.Log("CORPUS " + (lines.Count - 1) + " cases");
        }
    }
}
