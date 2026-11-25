using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static partial class ComplexFixture
    {
        const string Nilo = "Assets/Upstream/Nilo/SimpleURPToonLitOutlineExample.shader";
        const string Noise = "Assets/Upstream/Noise/ImageGenerator.shadergraph";
        const string Bokeh = "Assets/Upstream/Bokeh/Bokeh.shader";

        public static void PrepareCommunity()
        {
            PrepareGallery(gallery =>
            {
                if (Urp)
                {
                    var reference = Derived(Nilo, "NiloWithLodLibrary", s => Regex.Replace(s, @"(?m)^([ \t]*HLSLINCLUDE)[ \t]*\r?$",
                        "$1\n#if defined(LOD_FADE_CROSSFADE)\n#include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl\"\n" +
                        "#include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl\"\n#endif"));
                    var native = Make("Nilo reference", reference, "_UseAlphaClipping");
                    var upstream = Make("Nilo upstream", At(Nilo), "_UseAlphaClipping");
                    var desktop = Derived(Nilo, "DesktopNilo", s => Regex.Replace(s,
                        @"(?m)^([ \t]*#pragma target 2\.0)\b", "$1\n            #pragma only_renderers d3d11 metal"));
                    var converted = Make("Nilo converted", desktop, "_UseAlphaClipping");
                    foreach (var mat in new[] { native, upstream, converted }) { mat.SetFloat("_UseAlphaClipping", 1); mat.SetFloat("_Cutoff", .55f); }
                    Pair("Nilo outline and alpha clip", native, upstream, "@generated");
                    Pair("Nilo restricted forward passes", native, converted, "@generated");
                    var graph = Make("Classic 2D noise", At(Noise), "_NOISEFUNC_CLASSIC", "_COORDTYPE_TWO");
                    graph.SetFloat("_Frequency", 12); graph.SetFloat("_Octaves", 3);
                    Pair("Keijiro classic noise graph", graph, graph, graph.shader.name);
                    gallery.featureReference = graph;
                    var control = new Material(graph);
                    control.SetFloat("_Frequency", 3);
                    AssetDatabase.CreateAsset(control, Folder + "/Noise scale control.mat");
                    gallery.controls = new[] { control };
                }
                else
                {
                    foreach (string name in new[] { "LED Screen", "LED Screen (Transparent)" })
                    {
                        string path = "Assets/Upstream/Mochie/LED Shader/" + name + ".shader";
                        var reference = Derived(path, "Mochie" + name.Replace(" ", ""), s =>
                            s.Replace("#pragma target 5.0", "#pragma target 3.5"));
                        var original = Make(name + " reference", reference);
                        var actual = Make(name + " converted", At(path));
                        Pair("Mochie " + name, original, actual, "@generated");
                        if (name != "LED Screen") continue;
                        gallery.featureReference = original;
                        var control = new Material(original);
                        control.SetColor("_Color", new Color(.2f, .12f, .8f));
                        AssetDatabase.CreateAsset(control, Folder + "/Mochie color control.mat");
                        gallery.controls = new[] { control };
                    }
                    var fallback = Shader.Find("Standard");
                    var source = At("Assets/Upstream/Mochie/Standard Shader/Standard Mobile.shader");
                    var referenceMat = Make("Native Standard reference", fallback, "_NORMALMAP", "_EMISSION");
                    var mapped = Make("Standard Mobile mapped", source, "_NORMALMAP_ON", "_EMISSION_ON");
                    referenceMat.CopyMatchingPropertiesFromMaterial(mapped);
                    referenceMat.shaderKeywords = new[] { "_NORMALMAP", "_EMISSION" };
                    BridgeSettings.instance.fallbacks.Add(new FallbackRule {
                        material = mapped, fallback = fallback, alwaysUseOnWeb = true,
                        properties = new List<PropertyMap> { new PropertyMap { from = "_NormalMap", to = "_BumpMap" } },
                        keywords = new List<KeywordMap> {
                            new KeywordMap { from = "_NORMALMAP_ON", to = "_NORMALMAP" },
                            new KeywordMap { from = "_EMISSION_ON", to = "_EMISSION" }
                        }
                    });
                    Pair("Mochie Standard Mobile mapped to Standard", referenceMat, mapped, fallback.name);
                    foreach (string name in new[] { "Standard Mobile", "Standard Lite", "Standard" })
                    {
                        string path = "Assets/Upstream/Mochie/Standard Shader/" + name + ".shader";
                        var actual = Make(name + " Web only", At(path), "_NORMALMAP_ON", "_EMISSION_ON");
                        actual.SetColor("_EmissionColor", new Color(.12f, .35f, .06f));
                        var reference = Derived(path, "Native" + name.Replace(" ", ""), s => Regex.Replace(
                            Regex.Replace(s, @"(?m)^([ \t]*)#pragma target 5\.0\b", "$1#pragma target 3.5\n$1#pragma only_renderers gles3"),
                            @"(?m)^([ \t]*CG(?:PROGRAM|INCLUDE))[ \t]*\r?$", "$1\n#define VRCLV_DISABLE_CLUSTERING 1"));
                        var expected = new Material(reference);
                        expected.CopyPropertiesFromMaterial(actual);
                        expected.shaderKeywords = actual.shaderKeywords;
                        AssetDatabase.CreateAsset(expected, Folder + "/" + name + " baseline.mat");
                        Pair("Mochie " + name + " Web only", expected, actual, "@generated");
                    }
                }
                var blit = gallery.gameObject.AddComponent<CommunityBlits>();
                blit.image = albedo;
                blit.reference = Make("Kino Bokeh reference", At(Bokeh));
                var restricted = Derived(Bokeh, "DesktopBokeh", s => s.Replace("#pragma target 3.0", "#pragma target 4.5\n            #pragma only_renderers d3d11"));
                blit.converted = Make("Kino Bokeh converted", restricted);
            });
        }

        public static void VerifyCommunity()
        {
            var audit = Audit.Run(new[] { Scene }, true, false);
            if (!Urp && audit.webRendererOptions.Count > 0)
            {
                BridgeSettings.instance.webOnlyShaders.AddRange(audit.webRendererOptions);
                BridgeSettings.instance.SaveRules();
                audit = Audit.Run(new[] { Scene }, true, false);
            }
            if (!Urp && audit.unclusteredOptions.Count > 0)
            {
                foreach (var shader in audit.unclusteredOptions)
                    BridgeSettings.instance.optionalTextures.Add(new OptionalTextureRule { shader = shader, texture = IntegerSamplers.ClusterMask });
                BridgeSettings.instance.SaveRules();
                audit = Audit.Run(new[] { Scene }, true, false);
            }
            File.WriteAllText("community-audit.txt", audit.Text);
            WebBuild.Check(audit);
            if (audit.recipe.entries.Count != (Urp ? 3 : 7) || !Urp && audit.recipe.entries.Count(e => e.webOnly) != 3)
                throw new InvalidOperationException(audit.Text);
            WebBuild.Apply(audit);
            WebBuild.Verify();
        }

        public static void CommunityMatrix()
        {
            ConfigurePipeline();
            using var compiler = new WebCompiler(Urp);
            var lines = new List<string> { "shader\tkeywords\tpass\texpected\tdecision\tdetail" };
            var failures = new List<string>();
            var cases = File.ReadAllLines("community-cases.tsv").Skip(1).Select(l => l.Split('\t'))
                .Where(c => c[0] == "both" || c[0] == (Urp ? "urp" : "builtin"));
            foreach (var group in cases.GroupBy(c => c[1]))
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(group.Key);
                Shader candidate = null;
                Shader webCandidate = null;
                string code = null;
                bool generated = false;
                try
                {
                    foreach (string[] entry in group)
                    {
                        var keys = entry[2].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        int? index = string.IsNullOrEmpty(entry[3]) ? (int?)null : int.Parse(entry[3]);
                        bool missing = !shader || keys.Any(k => !shader.keywordSpace.FindKeyword(k).isValid);
                        string issue = missing ? "Required shader or keyword missing." : compiler.Check(shader, keys, index);
                        string decision = missing ? "missing" : issue == null ? "keep" : "fallback";
                        if (!missing && issue != null)
                        {
                            if (!generated)
                            {
                                code = compiler.CandidateSource(shader, out _);
                                if (code != null) candidate = compiler.CreateCandidate(code);
                                generated = true;
                            }
                            if (candidate)
                            {
                                string next = compiler.Check(candidate, keys, index);
                                if (next == null) decision = "convert";
                                else
                                {
                                    issue = next;
                                    if (compiler.vertexLimit.Contains(candidate))
                                    {
                                        var restricted = ShaderSource.ForWebRenderer(code);
                                        if (!webCandidate && restricted != null) webCandidate = compiler.CreateCandidate(restricted);
                                        if (webCandidate && compiler.Check(webCandidate, keys, index) == null) decision = "web-only";
                                    }
                                }
                            }
                        }
                        if (decision != entry[4]) failures.Add(group.Key + " " + entry[2] + ": expected " + entry[4] + ", got " + decision);
                        lines.Add(string.Join("\t", entry.Skip(1)) + "\t" + decision + "\t" + (issue ?? "").Replace("\r","").Replace("\n"," | ").Replace("\t"," "));
                    }
                }
                finally
                {
                    if (candidate) UnityEngine.Object.DestroyImmediate(candidate);
                    if (webCandidate) UnityEngine.Object.DestroyImmediate(webCandidate);
                }
            }
            File.WriteAllLines("community-results.tsv", lines);
            if (failures.Count != 0) throw new InvalidOperationException(string.Join("\n", failures));
        }
    }
}
