using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal static class ShaderSource
    {
        static readonly Regex Directive = new Regex(@"(?m)^([ \t]*#[ \t]*pragma[ \t]+)(only_renderers|exclude_renderers|target)([ \t]+)([^/\r\n]+)");
        static readonly Regex Include = new Regex(@"(?m)^([ \t]*#[ \t]*include(?:_with_pragmas)?[ \t]*[""<])([^""<>\r\n]+)(["">])");
        static readonly Regex ShaderName = new Regex(@"(?m)^([ \t]*Shader[ \t]*"")([^""]+)("")");
        static readonly Regex Complex = new Regex(@"\b(?:StructuredBuffer|RW\w*Buffer|ByteAddressBuffer|AppendStructuredBuffer|GraphicsBuffer|RaytracingAccelerationStructure)\b|#[ \t]*pragma[ \t]+(?:geometry|hull|domain|kernel)\b|\btessellate\s*:");
        static readonly Regex PassDeclaration = new Regex(@"""(?:\\.|[^""\\])*""|\b(?<linked>UsePass)\s*""(?<path>[^""]+)""|\b(?<kind>GrabPass|Pass)\s*\{", RegexOptions.IgnoreCase);
        static readonly Regex Require = new Regex(@"(?m)^[ \t]*#[ \t]*pragma[ \t]+require[ \t]+([\w \t]+)(?:[ \t]*:[ \t]*([\w \t]+))?");
        static readonly HashSet<string> WebFeatures = new HashSet<string> {
            "derivatives","interpolators10","interpolators15","samplelod","fragcoord","mrt4","integers","2darray","instancing"
        };
        static readonly Regex Boundaries = new Regex(@"""(?:\\.|[^""\\])*""|\bSubShader\s*\{|[{}]", RegexOptions.IgnoreCase);
        static readonly Regex Comments = new Regex(@"""(?:\\.|[^""\\])*""|//[^\r\n]*|/\*[\s\S]*?\*/");
        static readonly Regex Program = new Regex(@"(?m)^[ \t]*(?:CGPROGRAM|HLSLPROGRAM)\b[\s\S]*?^[ \t]*(?:ENDCG|ENDHLSL)\b");
        static readonly Regex SharedProgram = new Regex(@"(?m)^[ \t]*(?:CGINCLUDE|HLSLINCLUDE)\b[\s\S]*?^[ \t]*(?:ENDCG|ENDHLSL)\b");
        static readonly Regex Surface = new Regex(@"(?m)^[ \t]*#[ \t]*pragma[ \t]+surface\b");
        static readonly Regex LegacyPipeline = new Regex(@"(?i)(\bTags\s*\{[^{}]*?""RenderPipeline""\s*=\s*"")(UniversalRenderPipeline)("")");
        static readonly Regex KeywordSet = new Regex(@"(?m)^[ \t]*#[ \t]*pragma[ \t]+(multi_compile|shader_feature)(?:_local)?(?:_(?:vertex|fragment))?[ \t]+([A-Za-z0-9_ \t]+)");

        internal static string WithoutComments(string text) => Comments.Replace(text, m => m.Value[0] == '"' ? m.Value :
            Regex.Replace(m.Value, @"[^\r\n]", " "));

        internal static string[][] RequiredKeywordSets(string masked)
        {
            var groups = new List<string[]>();
            foreach (Match m in WebPragmas.Directives(KeywordSet, masked, true))
            {
                var options = m.Groups[2].Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (options.Length == 1 && m.Groups[1].Value == "shader_feature") continue;
                if (options.Length > 0 && !options.Any(k => k.Trim('_').Length == 0)) groups.Add(options);
            }
            return groups.ToArray();
        }

        internal static string[] PassKeywords(string[][] groups, IEnumerable<string> material)
        {
            var keys = new HashSet<string>(material.Where(k => k.Trim('_').Length != 0), StringComparer.Ordinal);
            foreach (var group in groups)
                if (!group.Any(keys.Contains)) keys.Add(group[0]);
            return keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        }

        public static string Physical(string path)
        {
            var package = path.StartsWith("Packages/") ? PackageInfo.FindForAssetPath(path) : null;
            return package == null ? Path.GetFullPath(path) :
                Path.Combine(package.resolvedPath, path.Substring(package.assetPath.Length + 1));
        }

        public static string Read(Shader shader)
        {
            string path = AssetDatabase.GetAssetPath(shader);
            return path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase) ? File.ReadAllText(Physical(path)) : "";
        }

        static string ResolveInclude(string owner, string include)
        {
            if (Path.IsPathRooted(include) || include.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            string path = include.StartsWith("Assets/") || include.StartsWith("Packages/") ? include :
                Path.Combine(Path.GetDirectoryName(owner), include);
            string root = Path.GetFullPath(".").TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(path);
            if (!full.StartsWith(root, StringComparison.Ordinal)) return null;
            path = full.Substring(root.Length).Replace('\\', '/');
            if (!path.StartsWith("Assets/") && !path.StartsWith("Packages/")) return null;
            return File.Exists(Physical(path)) ? path : null;
        }

        internal static IEnumerable<string> Includes(string owner, string source)
        {
            foreach (Match match in Include.Matches(WithoutComments(source)))
            {
                string path = ResolveInclude(owner, match.Groups[2].Value);
                if (path != null) yield return path;
            }
        }

        internal static IEnumerable<(string feature, string[] keywords)> UnsupportedRequirements(string source)
        {
            foreach (var match in WebPragmas.Directives(Require, source, true))
            {
                var keys = match.Groups[2].Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                foreach (var feature in match.Groups[1].Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
                    if (!WebFeatures.Contains(feature)) yield return (feature, keys);
            }
        }

        public static bool NeedsCustom(string source) => WebPragmas.Directives(Complex, source, true).Any() ||
            UnsupportedRequirements(source).Any(rule => rule.keywords.Length == 0);

        internal static List<(int start, string text)> Subshaders(string source)
        {
            var result = new List<(int, string)>();
            int start = -1, depth = 0;
            foreach (Match token in Boundaries.Matches(source))
            {
                char c = token.Value[0];
                if (c == '"') continue;
                if (c == 'S' || c == 's')
                {
                    if (start >= 0) return new List<(int, string)>();
                    start = token.Index;
                    depth = 1;
                }
                else if (start >= 0 && c == '{') depth++;
                else if (start >= 0 && c == '}' && --depth == 0)
                {
                    result.Add((start, source.Substring(start, token.Index - start + 1)));
                    start = -1;
                }
            }
            if (start != -1) result.Clear();
            return result;
        }
        public static bool SinglePass(string source) =>
            Regex.Matches(source, @"\bPass\s*\{", RegexOptions.IgnoreCase).Count == 1 &&
            Regex.Matches(source, @"\bSubShader\s*\{", RegexOptions.IgnoreCase).Count == 1;

        internal static bool SingleSurface(string source) => Surface.Matches(source).Count == 1 &&
            !Regex.IsMatch(source, @"\bPass\s*\{", RegexOptions.IgnoreCase) &&
            Regex.Matches(source, @"\bSubShader\s*\{", RegexOptions.IgnoreCase).Count == 1;

        internal static IEnumerable<string[]> Restrictions(string text)
        {
            foreach (var match in WebPragmas.Directives(Directive, text, true))
            {
                if (Change(match) == match.Value) continue;
                yield return match.Groups[2].Value == "target" ?
                    match.Groups[4].Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray() :
                    Array.Empty<string>();
            }
        }

        public static bool Restricted(string text) => Restrictions(text).Any(keys => keys.Length == 0);

        static string Change(Match m)
        {
            string op = m.Groups[2].Value;
            var args = m.Groups[4].Value.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries).ToList();
            string prefix = m.Groups[1].Value + op + m.Groups[3].Value;
            if (op == "only_renderers" && !args.Contains("gles3")) return prefix + string.Join(" ", args) + " gles3";
            if (op == "exclude_renderers" && args.Remove("gles3")) return args.Count == 0 ? "" : prefix + string.Join(" ", args);
            if (op == "target" && args.Count > 0 && new[] { "4.0", "4.5", "4.6", "5.0", "5.1", "6.0" }.Contains(args[0]) &&
                args.Skip(1).All(k => Regex.IsMatch(k, @"^[A-Za-z_]\w*$")))
            {
                args[0] = "3.5";
                return prefix + string.Join(" ", args);
            }
            return m.Value;
        }

        public static string Candidate(Shader sourceShader, out string edits, bool urp = false)
        {
            string source = Read(sourceShader);
            edits = "";
            string masked = WithoutComments(source);
            if (!ShaderName.IsMatch(masked)) return null;
            var regions = Subshaders(masked);
            var data = ShaderUtil.GetShaderData(sourceShader);
            if (regions.Count == 0 || regions.Count > data.SerializedSubshaderCount ||
                NeedsCustom(masked.Substring(0, regions[0].start))) return null;
            var changes = new List<string>();
            var replacements = new List<(int offset, int length, string value)>();
            void EditBlock(int start, Match block, string label)
            {
                foreach (Match match in WebPragmas.Directives(Directive, block.Value, false))
                {
                    string after = Change(match);
                    if (after == match.Value) continue;
                    int offset = start + block.Index + match.Index;
                    // A trailing comment is outside the rewritten directive.
                    int length = match.Value.TrimEnd(' ', '\t').Length;
                    replacements.Add((offset, length, after.TrimEnd(' ', '\t')));
                    changes.Add(label + "\n- " + match.Value.Trim() + "\n+ " + after.Trim());
                }
            }
            for (int i = 0; i < regions.Count; i++)
            {
                var (start, body) = regions[i];
                var sub = data.GetSerializedSubshader(i);
                string pipeline = sub.FindTagValue(new ShaderTagId("RenderPipeline")).name;
                var tag = string.Equals(pipeline, "UniversalRenderPipeline", StringComparison.OrdinalIgnoreCase) ?
                    LegacyPipeline.Match(body) : Match.Empty;
                if (!string.IsNullOrEmpty(pipeline) && (!urp ||
                    !string.Equals(pipeline, "UniversalPipeline", StringComparison.OrdinalIgnoreCase) && !tag.Success)) continue;
                if (NeedsCustom(body)) continue;
                var blocks = Program.Matches(body);
                bool surface = SingleSurface(body) && blocks.Count == 1;
                if (surface && urp) continue;
                var declarations = PassDeclaration.Matches(body).Cast<Match>()
                    .Where(m => m.Groups["kind"].Success || m.Groups["linked"].Success).ToArray();
                bool IsPass(Match m) => string.Equals(m.Groups["kind"].Value, "Pass", StringComparison.OrdinalIgnoreCase);
                if (!surface)
                {
                    if (declarations.Length != sub.PassCount || declarations.Count(IsPass) != blocks.Count) continue;
                    bool layout = true;
                    for (int p = 0; p < declarations.Length; p++)
                    {
                        var declaration = declarations[p];
                        if (IsPass(declaration)) continue;
                        if (declaration.Groups["linked"].Success)
                        {
                            string linked = declaration.Groups["path"].Value.Split('/').Last();
                            layout &= string.Equals(linked, sub.GetPass(p).Name, StringComparison.OrdinalIgnoreCase);
                        }
                        else layout &= !urp && sub.GetPass(p).IsGrabPass;
                    }
                    if (!layout) continue;
                }
                string label = "Subshader " + i + " / ";
                if (tag.Success && urp)
                {
                    var value = tag.Groups[2];
                    replacements.Add((start + value.Index, value.Length, "UniversalPipeline"));
                    changes.Add(label + "RenderPipeline: " + value.Value + " -> UniversalPipeline");
                }
                bool shared = true;
                int program = 0;
                if (surface) EditBlock(start, blocks[0], label + "surface program");
                for (int p = 0; !surface && p < declarations.Length; p++)
                {
                    if (!IsPass(declarations[p])) continue;
                    var block = blocks[program++];
                    var pass = sub.GetPass(p);
                    if (WebCompiler.SkipPass(pass.FindTagValue(new ShaderTagId("LightMode")).name)) { shared = false; continue; }
                    EditBlock(start, block, label + "pass " + p + " " + pass.Name);
                }
                if (shared)
                {
                    foreach (Match block in SharedProgram.Matches(body)) EditBlock(start, block, label + "shared program");
                    if (regions.Count == 1)
                        foreach (Match block in SharedProgram.Matches(masked.Substring(0, start))) EditBlock(0, block, "Shared program");
                }
                if (changes.Count > 0) break;
            }
            if (changes.Count == 0) return null;
            string assetPath = AssetDatabase.GetAssetPath(sourceShader);
            var name = ShaderName.Match(masked).Groups[2];
            replacements.Add((name.Index, name.Length, "Hidden/Fieldwork/Web/" + AssetDatabase.AssetPathToGUID(assetPath)));
            string code = source;
            foreach (var edit in replacements.OrderByDescending(e => e.offset))
                code = code.Remove(edit.offset, edit.length).Insert(edit.offset, edit.value);
            foreach (Match match in Include.Matches(WithoutComments(code)).Cast<Match>().Reverse())
            {
                var value = match.Groups[2];
                string path = ResolveInclude(assetPath, value.Value);
                if (path != null && path != value.Value)
                    code = code.Remove(value.Index, value.Length).Insert(value.Index, path);
            }
            edits = string.Join("\n", changes);
            return code;
        }
    }
}
