using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Rendering;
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
        const string ProgramBody = @"\b(?:CG|HLSL)(?:PROGRAM|INCLUDE)\b[ \t]*\r?$[\s\S]*?^[ \t]*(?:ENDCG|ENDHLSL)\b";
        static readonly Regex PassDeclaration = new Regex(@"""(?:\\.|[^""\\])*""|" + ProgramBody +
            @"|\b(?<linked>UsePass)\s*""(?<path>[^""]+)""|\b(?<kind>GrabPass|Pass)\s*\{", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        static readonly Regex Require = new Regex(@"(?m)^[ \t]*#[ \t]*pragma[ \t]+require[ \t]+([\w \t]+)(?:[ \t]*:[ \t]*([\w \t]+))?");
        static readonly HashSet<string> WebFeatures = new HashSet<string> {
            "derivatives","interpolators10","interpolators15","samplelod","fragcoord","mrt4","integers","2darray","instancing"
        };
        static readonly Regex Boundaries = new Regex(@"""(?:\\.|[^""\\])*""|" + ProgramBody + @"|\bSubShader\s*\{|[{}]",
            RegexOptions.IgnoreCase | RegexOptions.Multiline);
        static readonly Regex TagsAndBraces = new Regex(@"""(?:\\.|[^""\\])*""|" + ProgramBody + @"|\bTags\s*\{|[{}]",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);
        static readonly Regex FallbackName = new Regex(@"""(?:\\.|[^""\\])*""|" + ProgramBody +
            @"|[{}]|\bFallback\s*""(?<name>[^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        static readonly Regex HeaderDirective = new Regex(@"(?m)^[ \t]*#[ \t]*(if|ifdef|ifndef|elif|else|endif|define|undef|include|include_with_pragmas|pragma)\b[^\r\n]*");
        static readonly Regex Conditional = new Regex(@"(?m)^[ \t]*#[ \t]*if(?:n?def)?\b");
        static readonly Regex Comments = new Regex(@"""(?:\\.|[^""\\])*""|//[^\r\n]*|/\*[\s\S]*?\*/");
        static readonly Regex Program = new Regex(@"(?m)\b(?:CGPROGRAM|HLSLPROGRAM)\b[ \t]*\r?$[\s\S]*?^[ \t]*(?:ENDCG|ENDHLSL)\b");
        static readonly Regex SharedProgram = new Regex(@"(?m)\b(?:CGINCLUDE|HLSLINCLUDE)\b[ \t]*\r?$[\s\S]*?^[ \t]*(?:ENDCG|ENDHLSL)\b");
        static readonly Regex Surface = new Regex(@"(?m)^[ \t]*#[ \t]*pragma[ \t]+surface\b");
        static readonly Regex LegacyPipeline = new Regex(@"(?i)(\bTags\s*\{[^{}]*?""RenderPipeline""\s*=\s*"")(UniversalRenderPipeline)("")");
        static readonly Regex PipelineValue = new Regex(@"(?i)\bTags\s*\{[^{}]*?""RenderPipeline""\s*=\s*""([^""]+)""");
        static readonly Regex KeywordSet = new Regex(@"(?m)^[ \t]*#[ \t]*pragma[ \t]+(multi_compile|shader_feature)(?:_local)?(?:_(?:vertex|fragment))?[ \t]+([A-Za-z0-9_ \t]+)");
        const string UrpLibrary = "Packages/com.unity.render-pipelines.universal/ShaderLibrary/";
        const string LodHeader = UrpLibrary + "LODCrossFade.hlsl";

        internal static string WithoutComments(string text)
        {
            char[] masked = null;
            foreach (Match match in Comments.Matches(text))
            {
                if (text[match.Index] == '"') continue;
                if (masked == null) masked = text.ToCharArray();
                for (int i = match.Index; i < match.Index + match.Length; i++)
                    if (masked[i] != '\r' && masked[i] != '\n') masked[i] = ' ';
            }
            return masked == null ? text : new string(masked);
        }

        internal static string[][] RequiredKeywordSets(string masked, ISet<string> declared = null, ISet<string> enabled = null, ISet<string> platform = null)
        {
            var groups = new List<string[]>();
            foreach (Match m in WebPragmas.Directives(KeywordSet, masked, false, declared, enabled, platform))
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
            include = include.Replace('\\', '/');
            string path = include.StartsWith("Assets/") || include.StartsWith("Packages/") ? include :
                owner.Substring(0, owner.LastIndexOf('/') + 1) + include;
            // System.IO resolves Packages into Library/PackageCache. Shader includes need the virtual asset path.
            var parts = new List<string>();
            foreach (var part in path.Split('/'))
            {
                if (part.Length == 0 || part == ".") continue;
                if (part == "..")
                {
                    if (parts.Count == 0) return null;
                    parts.RemoveAt(parts.Count - 1);
                }
                else parts.Add(part);
            }
            path = string.Join("/", parts);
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

        internal static string WithPragmaIncludes(string owner, string source, Dictionary<string, string> cache = null)
        {
            var first = Include.Match(source);
            if (!first.Success) return source;
            int last = source.LastIndexOf("include_with_pragmas", StringComparison.Ordinal);
            if (Conditional.IsMatch(source, first.Index + first.Length))
            {
                foreach (Match rule in Directive.Matches(source)) last = Math.Max(last, rule.Index);
                foreach (Match rule in Require.Matches(source)) last = Math.Max(last, rule.Index);
            }
            if (last < first.Index) return source;
            cache ??= new Dictionary<string, string>(StringComparer.Ordinal);
            var chain = new HashSet<string>(StringComparer.Ordinal);
            int budget = 1024 * 1024;
            string Header(string parent, Match include, bool inheritedPragmas)
            {
                string path = ResolveInclude(parent, include.Groups[2].Value);
                if (path == null) return include.Value;
                if (chain.Count >= 24 || !chain.Add(path)) return "";
                try
                {
                    if (!cache.TryGetValue(path, out string text))
                    {
                        string file = Physical(path);
                        if (new FileInfo(file).Length > budget) return "";
                        text = WebPragmas.JoinContinuations(WithoutComments(File.ReadAllText(file)));
                        cache.Add(path, text);
                    }
                    if ((budget -= text.Length) < 0) return "";
                    bool pragmas = inheritedPragmas && include.Groups[1].Value.Contains("include_with_pragmas");
                    var lines = new StringBuilder();
                    foreach (Match line in HeaderDirective.Matches(text))
                    {
                        string op = line.Groups[1].Value;
                        if (op == "include" || op == "include_with_pragmas")
                        {
                            var child = Include.Match(line.Value);
                            if (child.Success) lines.AppendLine(Header(path, child, pragmas));
                        }
                        else if (op != "pragma" || pragmas) lines.AppendLine(line.Value);
                    }
                    return lines.ToString();
                }
                finally { chain.Remove(path); }
            }
            return Include.Replace(source, m => m.Index <= last ? Header(owner, m, true) : m.Value);
        }

        internal static IEnumerable<(string feature, string[] keywords)> UnsupportedRequirements(string source,
            ISet<string> declared = null, ISet<string> enabled = null, ISet<string> platform = null)
        {
            foreach (var match in WebPragmas.Directives(Require, source, false, declared, enabled, platform))
            {
                var keys = match.Groups[2].Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                foreach (var feature in match.Groups[1].Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
                    if (!WebFeatures.Contains(feature)) yield return (feature, keys);
            }
        }

        public static bool NeedsCustom(string source, bool includeUnknown = true) => WebPragmas.Directives(Complex, source, includeUnknown).Any() ||
            UnsupportedRequirements(source).Any(rule => rule.keywords.Length == 0);

        internal static List<(int start, string text)> Subshaders(string source)
        {
            var result = new List<(int, string)>();
            int start = -1, depth = 0;
            foreach (Match token in Boundaries.Matches(source))
            {
                char c = source[token.Index];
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
        internal static bool SingleSurface(string source) => Surface.Matches(source).Count == 1 &&
            !Passes(source).Any(IsPass) &&
            Regex.Matches(source, @"\bSubShader\s*\{", RegexOptions.IgnoreCase).Count == 1;

        static Match[] Passes(string body) => PassDeclaration.Matches(body).Cast<Match>()
            .Where(m => m.Groups["kind"].Success || m.Groups["linked"].Success).ToArray();

        static bool IsPass(Match m) => string.Equals(m.Groups["kind"].Value, "Pass", StringComparison.OrdinalIgnoreCase);

        internal static string Shared(string body) => string.Join("\n", SharedProgram.Matches(body).Cast<Match>().Select(m => m.Value));

        internal static string[] AuthoredPrograms(string body, string shared, int count, out (string path, int ordinal)[] linked,
            Func<int, string> importedName, Func<string, int> donorCount)
        {
            linked = new (string, int)[count];
            var prelude = shared + "\n" + Shared(body) + "\n";
            var blocks = Program.Matches(body);
            if (blocks.Count == 1 && SingleSurface(body))
                return Enumerable.Repeat(prelude + blocks[0].Value, count).ToArray();
            var passes = Passes(body);
            var programs = Enumerable.Repeat("", count).ToArray();
            if (passes.Count(IsPass) != blocks.Count || passes.Length > count) return programs;
            int index = 0, slot = 0, extra = count - passes.Length;
            if (extra != 0 && !passes.Any(m => m.Groups["linked"].Success)) return programs;
            for (int p = 0; p < passes.Length; p++, slot++)
            {
                if (IsPass(passes[p])) programs[slot] = prelude + blocks[index++].Value;
                else if (passes[p].Groups["linked"].Success)
                {
                    string path = passes[p].Groups["path"].Value;
                    linked[slot] = (path, -1);
                    if (extra == 0) continue;
                    string name = path.Substring(path.LastIndexOf('/') + 1);
                    int copies = Math.Min(extra + 1, donorCount(path));
                    // With expanded slots, an explicit pass index addresses that particular donor pass.
                    if (copies > 1 && Enumerable.Range(slot, copies).All(i => string.Equals(importedName(i), name, StringComparison.OrdinalIgnoreCase)))
                    {
                        for (int i = 0; i < copies; i++) linked[slot + i] = (path, i);
                        slot += copies - 1;
                        extra -= copies - 1;
                    }
                }
            }
            if (extra != 0)
            {
                Array.Clear(linked, 0, count);
                return Enumerable.Repeat("", count).ToArray();
            }
            return programs;
        }

        internal static bool ExcludesWebRenderer(string text, ISet<string> platform = null) => WebPragmas.Directives(Directive, text, false, platformDefines: platform)
            .Any(m => m.Groups[2].Value != "target" && Change(m) != m.Value);

        internal static bool? NativeRendererMask(string text, string owner, BuiltinShaderDefine[] defines)
        {
            if (text.IndexOf("_renderers", StringComparison.Ordinal) < 0 || !Conditional.IsMatch(text)) return null;
            text = WebPragmas.JoinContinuations(text);
            int first = Conditional.Match(text).Index;
            var masks = Directive.Matches(text).Cast<Match>().Where(m => m.Groups[2].Value != "target" && Change(m) != m.Value).ToArray();
            if (!masks.Any(m => m.Index > first)) return null;

            // A local keyword records whether Unity imported a pragma, even with a graphics-free Editor.
            string id = "FIELDWORK_MASK_" + Guid.NewGuid().ToString("N");
            var body = new StringBuilder();
            var web = new HashSet<string>(defines.Select(d => d.ToString()), StringComparer.Ordinal) { "SHADER_API_GLES3", "SHADER_API_GLES30" };
            var apis = new[] { "SHADER_API_D3D11", "SHADER_API_D3D12", "SHADER_API_VULKAN", "SHADER_API_METAL", "SHADER_API_GLCORE",
                "SHADER_API_GLES", "SHADER_API_GLES3", "SHADER_API_GLES30", "SHADER_API_GLES31", "SHADER_API_GLES32" };
            foreach (string name in apis.Concat(Enum.GetNames(typeof(BuiltinShaderDefine))).Distinct())
            {
                if (text.IndexOf(name, StringComparison.Ordinal) < 0) continue;
                body.Append("#undef ").AppendLine(name);
                if (web.Contains(name)) body.Append("#define ").Append(name).AppendLine(" 1");
            }
            foreach (Match line in HeaderDirective.Matches(text))
            {
                string op = line.Groups[1].Value;
                if (op != "pragma")
                {
                    if (!op.StartsWith("include", StringComparison.Ordinal) || line.Index < masks[masks.Length - 1].Index) body.AppendLine(line.Value);
                    continue;
                }
                var rule = Directive.Match(line.Value);
                if (rule.Success && rule.Groups[2].Value != "target" && Change(rule) != rule.Value)
                    body.Append("#pragma shader_feature_local _ ").AppendLine(id);
                else if (KeywordSet.IsMatch(line.Value)) body.AppendLine(line.Value);
            }
            string source = "Shader \"Hidden/Fieldwork/" + id + "\" { SubShader { Pass {\nCGPROGRAM\n" +
                "#pragma shader_feature_local _ " + id + "_CONTROL\n" + RelocateIncludes(body.ToString(), owner) +
                "\n#pragma vertex FieldworkVertex\n#pragma fragment FieldworkFragment\n" +
                "float4 FieldworkVertex(float4 v : POSITION) : SV_POSITION { return v; }\n" +
                "float4 FieldworkFragment() : SV_Target { return 1; }\nENDCG\n} } Fallback Off }";
            var probe = ShaderUtil.CreateShaderAsset(source, false);
            if (!probe) return null;
            try
            {
                var space = probe.keywordSpace;
                return space.FindKeyword(id + "_CONTROL").isValid ? space.FindKeyword(id).isValid : (bool?)null;
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }
        }

        internal static IEnumerable<string[]> Restrictions(string text, ISet<string> declared = null, ISet<string> enabled = null,
            ISet<string> platform = null, bool includeRenderers = true)
        {
            foreach (var match in WebPragmas.Directives(Directive, text, false, declared, enabled, platform))
            {
                if (Change(match) == match.Value || !includeRenderers && match.Groups[2].Value != "target") continue;
                // A 4.0 raster pass can still emit ES 3.00 when it has no geometry stage.
                if (match.Groups[2].Value == "target" && Regex.IsMatch(match.Groups[4].Value, @"^4\.0(?:\s|$)")) continue;
                yield return match.Groups[2].Value == "target" ?
                    match.Groups[4].Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray() :
                    Array.Empty<string>();
            }
        }

        public static bool Restricted(string text) => Restrictions(text).Any(keys => keys.Length == 0);

        static bool MissingLodHeader(string path, string source, Dictionary<string, string> includes)
        {
            bool callsHelper = false;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var lod = new HashSet<string>(StringComparer.Ordinal) { "LOD_FADE_CROSSFADE" };
            var files = new Stack<(string path, string text)>();
            files.Push((path, source));
            while (files.Count > 0)
            {
                var file = files.Pop();
                if (!visited.Add(file.path)) continue;
                if (Regex.IsMatch(file.text, @"\bvoid\s+LODFadeCrossFade\s*\(")) return false;
                callsHelper |= Regex.IsMatch(file.text, @"\bLODFadeCrossFade\s*\(");
                foreach (Match include in WebPragmas.Directives(Include, file.text, true, lod, lod))
                {
                    if (include.Groups[2].Value == LodHeader) return false;
                    string dep = ResolveInclude(file.path, include.Groups[2].Value);
                    if (dep != null && !dep.StartsWith("Packages/com.unity.", StringComparison.Ordinal) && !visited.Contains(dep))
                    {
                        if (!includes.TryGetValue(dep, out var contents)) includes[dep] = contents = WithoutComments(File.ReadAllText(Physical(dep)));
                        files.Push((dep, contents));
                    }
                }
            }
            return callsHelper;
        }

        static string Change(Match m)
        {
            string op = m.Groups[2].Value;
            var args = m.Groups[4].Value.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries).ToList();
            string prefix = m.Groups[1].Value + op + m.Groups[3].Value;
            if (op == "only_renderers" && !args.Contains("gles3")) return prefix + string.Join(" ", args) + " gles3";
            if (op == "exclude_renderers" && args.Remove("gles3")) return args.Count == 0 ? "" : prefix + string.Join(" ", args);
            if (op == "target" && args.Count > 0 && new[] { "4.0", "gl4.1", "4.5", "4.6", "5.0", "5.1", "6.0" }.Contains(args[0]) &&
                args.Skip(1).All(k => Regex.IsMatch(k, @"^[A-Za-z_]\w*$")))
            {
                args[0] = "3.5";
                return prefix + string.Join(" ", args);
            }
            return m.Value;
        }

        public static string Candidate(Shader sourceShader, out string edits, bool urp = false, string[] optionalTextures = null,
            Shader layout = null, string layoutTag = null, Action rendererOnly = null)
        {
            string source = Read(sourceShader);
            edits = "";
            string masked = WithoutComments(source);
            if (!ShaderName.IsMatch(masked)) return null;
            var regions = Subshaders(masked);
            var data = ShaderUtil.GetShaderData(layout ? layout : sourceShader);
            if (regions.Count == 0 || layoutTag == null && regions.Count > data.SerializedSubshaderCount ||
                NeedsCustom(masked.Substring(0, regions[0].start), false)) return null;
            var changes = new List<string>();
            int rendererEdits = 0;
            var replacements = new List<(int offset, int length, string value)>();
            string assetPath = AssetDatabase.GetAssetPath(sourceShader);
            bool checkLod = urp && sourceShader.keywordSpace.FindKeyword("LOD_FADE_CROSSFADE").isValid && File.Exists(Physical(LodHeader));
            var includes = new Dictionary<string, string>(StringComparer.Ordinal);
            void AddLodHeader(int start, Match block, string label)
            {
                var marker = Regex.Match(block.Value, @"^[ \t]*(HLSLPROGRAM|HLSLINCLUDE)\b");
                if (!marker.Success) return;
                string newline = source.Contains("\r\n") ? "\r\n" : "\n";
                string guard = string.Join(newline, "", "#if defined(LOD_FADE_CROSSFADE)", "#include \"" + UrpLibrary + "Core.hlsl\"",
                    "#include \"" + LodHeader + "\"", "#endif");
                replacements.Add((start + block.Index + marker.Length, 0, guard));
                changes.Add(label + "\n+ Include URP's LODCrossFade.hlsl for LOD_FADE_CROSSFADE.");
            }
            void EditBlock(int start, Match block, string label)
            {
                foreach (Match match in WebPragmas.Directives(Directive, block.Value, true))
                {
                    string after = Change(match);
                    if (after == match.Value) continue;
                    if (match.Groups[2].Value == "only_renderers" || match.Groups[2].Value == "exclude_renderers") rendererEdits++;
                    int offset = start + block.Index + match.Index;
                    // A trailing comment is outside the rewritten directive.
                    int length = match.Value.TrimEnd(' ', '\t').Length;
                    replacements.Add((offset, length, after.TrimEnd(' ', '\t')));
                    changes.Add(label + "\n- " + match.Value.Trim() + "\n+ " + after.Trim());
                }
            }
            var available = new List<(int source, int native, bool web)>();
            string outerShared = Shared(masked.Substring(0, regions[0].start));
            for (int i = 0; i < regions.Count; i++)
            {
                string body = regions[i].text;
                int index = i;
                if (layoutTag != null)
                {
                    index = -1;
                    for (int s = 0; s < data.SerializedSubshaderCount; s++)
                        if (data.GetSerializedSubshader(s).FindTagValue(new ShaderTagId(layoutTag)).name == i.ToString()) { index = s; break; }
                    if (index < 0) continue;
                }
                var sub = data.GetSerializedSubshader(index);
                string pipeline = sub.FindTagValue(new ShaderTagId("RenderPipeline")).name;
                if (!string.IsNullOrEmpty(pipeline) && (!urp || !string.Equals(pipeline, "UniversalPipeline", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(pipeline, "UniversalRenderPipeline", StringComparison.OrdinalIgnoreCase))) continue;
                var sharedSource = outerShared + "\n" + Shared(body);
                bool web = body.IndexOf("_renderers", StringComparison.Ordinal) < 0 && outerShared.IndexOf("_renderers", StringComparison.Ordinal) < 0 ||
                    Program.Matches(body).Cast<Match>().All(b => !ExcludesWebRenderer(WithPragmaIncludes(assetPath, sharedSource + "\n" + b.Value, includes)));
                available.Add((i, index, web));
            }
            bool hasWeb = available.Any(entry => entry.web);
            foreach (var entry in available)
            {
                if (hasWeb && !entry.web) continue;
                int i = entry.source;
                var (start, body) = regions[i];
                var sub = data.GetSerializedSubshader(entry.native);
                string pipeline = sub.FindTagValue(new ShaderTagId("RenderPipeline")).name;
                var tag = string.Equals(pipeline, "UniversalRenderPipeline", StringComparison.OrdinalIgnoreCase) ?
                    LegacyPipeline.Match(body) : Match.Empty;
                if (!string.IsNullOrEmpty(pipeline) && (!urp ||
                    !string.Equals(pipeline, "UniversalPipeline", StringComparison.OrdinalIgnoreCase) && !tag.Success)) continue;
                var blocks = Program.Matches(body);
                bool surface = SingleSurface(body) && blocks.Count == 1;
                if (surface && urp) continue;
                var declarations = Passes(body);
                string sharedSource = outerShared + "\n" + Shared(body);
                if (NeedsCustom(sharedSource, false) || (surface && NeedsCustom(sharedSource + "\n" + blocks[0].Value, false))) continue;
                if (!surface)
                {
                    if (declarations.Length != sub.PassCount || declarations.Count(IsPass) != blocks.Count) continue;
                    bool matches = true;
                    for (int p = 0; p < declarations.Length; p++)
                    {
                        var declaration = declarations[p];
                        if (IsPass(declaration)) continue;
                        if (declaration.Groups["linked"].Success)
                        {
                            string linked = declaration.Groups["path"].Value.Split('/').Last();
                            matches &= string.Equals(linked, sub.GetPass(p).Name, StringComparison.OrdinalIgnoreCase);
                        }
                        else matches &= !urp && sub.GetPass(p).IsGrabPass;
                    }
                    if (!matches) continue;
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
                var sharedBlocks = SharedProgram.Matches(body);
                bool sharedLod = checkLod && MissingLodHeader(assetPath, sharedSource, includes);
                if (sharedLod)
                {
                    var outer = SharedProgram.Match(masked.Substring(0, regions[0].start));
                    if (outer.Success) AddLodHeader(0, outer, "Shared program");
                    else if (sharedBlocks.Count > 0) AddLodHeader(start, sharedBlocks[0], label + "shared program");
                }
                if (surface) EditBlock(start, blocks[0], label + "surface program");
                for (int p = 0; !surface && p < declarations.Length; p++)
                {
                    if (!IsPass(declarations[p])) continue;
                    var block = blocks[program++];
                    var pass = sub.GetPass(p);
                    if (WebCompiler.SkipPass(pass.FindTagValue(new ShaderTagId("LightMode")).name)) { shared = false; continue; }
                    if (NeedsCustom(sharedSource + "\n" + block.Value, false)) { shared = false; continue; }
                    if (checkLod && !sharedLod && MissingLodHeader(assetPath, sharedSource + "\n" + block.Value, includes))
                        AddLodHeader(start, block, label + "pass " + p + " " + pass.Name);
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
            foreach (string texture in optionalTextures ?? Array.Empty<string>())
            {
                if (sourceShader.FindPropertyIndex(texture) >= 0)
                    throw new InvalidOperationException(texture + " is a material property. Assign a compatible texture or map a Web fallback.");
                if (IntegerSamplers.HasUnclusteredLighting(sourceShader, texture, masked))
                {
                    foreach (Match block in Program.Matches(masked).Cast<Match>().Concat(SharedProgram.Matches(masked).Cast<Match>()))
                    {
                        int newline = block.Value.IndexOf('\n');
                        if (newline >= 0) replacements.Add((block.Index + newline + 1, 0,
                            "#ifndef VRCLV_DISABLE_CLUSTERING\n#define VRCLV_DISABLE_CLUSTERING 1\n#endif\n"));
                    }
                    changes.Add("Select the VRC Light Volumes unclustered light loop with " + IntegerSamplers.Unclustered + ".");
                    continue;
                }
                string type = IntegerSamplers.LoadType(masked, texture);
                if (type == null) throw new InvalidOperationException("Review the zero-read rule for " + texture +
                    ". The shader must declare a 2D integer texture and read it with Load in the .shader file.");
                var read = IntegerSamplers.Load(texture);
                string function = "FieldworkEmpty" + texture;
                if (masked.Contains(function)) throw new InvalidOperationException("Shader identifier already exists: " + function);
                foreach (Match block in Program.Matches(masked).Cast<Match>().Concat(SharedProgram.Matches(masked).Cast<Match>()))
                {
                    var calls = read.Matches(block.Value);
                    if (calls.Count == 0) continue;
                    var marker = Regex.Match(block.Value, @"^[ \t]*(?:CG|HLSL)(?:PROGRAM|INCLUDE)\b");
                    string newline = source.Contains("\r\n") ? "\r\n" : "\n";
                    string helper = string.Join(newline, "", "#ifndef " + function + "_DEFINED", "#define " + function + "_DEFINED",
                        type + " " + function + "(int3 position) { return (" + type + ")0; }",
                        type + " " + function + "(int3 position, int2 offset) { return (" + type + ")0; }", "#endif");
                    replacements.Add((block.Index + marker.Length, 0, helper));
                    foreach (Match call in calls) replacements.Add((block.Index + call.Index, call.Length, function));
                }
                changes.Add("Optional Web texture " + texture + ": replace " + type + " Load calls with zero.");
            }
            if (changes.Count == 0) return null;
            var name = ShaderName.Match(masked).Groups[2];
            replacements.Add((name.Index, name.Length, "Hidden/Fieldwork/Web/" + AssetDatabase.AssetPathToGUID(assetPath)));
            string code = Replace(source, replacements);
            edits = string.Join("\n", changes);
            if (rendererEdits == changes.Count && regions.Count == 1 && DeclaredFallback(masked) == null) rendererOnly?.Invoke();
            return RelocateIncludes(code, assetPath);
        }

        static string Replace(string text, List<(int offset, int length, string value)> edits)
        {
            if (edits.Count == 0) return text;
            var result = new StringBuilder(text.Length);
            int start = 0;
            foreach (var edit in edits.OrderBy(e => e.offset).ThenBy(e => e.length))
            {
                result.Append(text, start, edit.offset - start).Append(edit.value);
                start = edit.offset + edit.length;
            }
            return result.Append(text, start, text.Length - start).ToString();
        }

        internal static string RelocateIncludes(string code, string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return code;
            var edits = new List<(int, int, string)>();
            var paths = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match match in Include.Matches(WithoutComments(code)))
            {
                var value = match.Groups[2];
                if (!paths.TryGetValue(value.Value, out var path)) paths[value.Value] = path = ResolveInclude(assetPath, value.Value);
                if (path != null && path != value.Value) edits.Add((value.Index, value.Length, path));
            }
            return Replace(code, edits);
        }

        internal static string DeclaredFallback(string masked)
        {
            if (masked.IndexOf("Fallback", StringComparison.OrdinalIgnoreCase) < 0) return null;
            int depth = 0;
            foreach (Match token in FallbackName.Matches(masked))
            {
                if (token.Value == "{") depth++;
                else if (token.Value == "}") depth--;
                else if (depth == 1 && token.Groups["name"].Success) return token.Groups["name"].Value;
            }
            return null;
        }

        internal static string EditorProbe(string code, string assetPath, string editorRenderer,
            string masked, List<(int start, string text)> regions, Func<string, string> linkedLayout, out string layoutTag)
        {
            layoutTag = null;
            bool renderers = masked.IndexOf("_renderers", StringComparison.Ordinal) >= 0;
            bool links = masked.IndexOf("UsePass", StringComparison.OrdinalIgnoreCase) >= 0;
            if (editorRenderer == null || !renderers && !links) return null;
            var edits = new List<(int, int, string)>();
            if (links)
                foreach (var pass in Passes(masked))
                {
                    var path = pass.Groups["path"];
                    int split = path.Value.LastIndexOf('/');
                    if (split <= 0) continue;
                    string alias = linkedLayout(path.Value.Substring(0, split));
                    if (alias != null) edits.Add((path.Index, split, alias));
                }
            foreach (Match directive in Directive.Matches(WebPragmas.JoinContinuations(masked)))
            {
                string op = directive.Groups[2].Value;
                var group = directive.Groups[4];
                var names = group.Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (op == "only_renderers" && !names.Contains(editorRenderer))
                    edits.Add((group.Index + group.Value.TrimEnd().Length, 0, " " + editorRenderer));
                if (op == "exclude_renderers" && names.Contains(editorRenderer))
                {
                    var others = names.Where(n => n != editorRenderer).ToArray();
                    if (others.Length == 0) edits.Add((directive.Index, directive.Length, ""));
                    else edits.Add((group.Index, group.Value.TrimEnd().Length, string.Join(" ", others)));
                }
            }
            if (edits.Count == 0 && (!renderers || regions.Count < 2)) return null;
            var name = ShaderName.Match(masked).Groups[2];
            if (name.Length == 0) return null;
            layoutTag = "FieldworkPreviewSubshader";
            while (masked.IndexOf(layoutTag, StringComparison.Ordinal) >= 0) layoutTag += "_";
            for (int i = 0; i < regions.Count; i++)
            {
                var (start, body) = regions[i];
                int depth = 0;
                int at = body.IndexOf('{') + 1;
                string tag = " \"" + layoutTag + "\"=\"" + i + "\" ";
                string insertion = " Tags {" + tag + "} ";
                foreach (Match token in TagsAndBraces.Matches(body))
                {
                    char ch = body[token.Index];
                    if (ch == 'T' || ch == 't')
                    {
                        if (depth == 1) { at = token.Index + token.Length; insertion = tag; break; }
                        depth++;
                    }
                    else if (ch == '{') depth++;
                    else if (ch == '}') depth--;
                }
                edits.Add((start + at, 0, insertion));
            }
            if (regions.Count > 1 && renderers)
            {
                string shared = Shared(masked.Substring(0, regions[0].start));
                var choices = regions.Select(region =>
                {
                    var text = region.text;
                    var blocks = Program.Matches(text);
                    string common = shared + "\n" + Shared(text);
                    bool excluded = blocks.Count > 0 && !Passes(text).Any(p => p.Groups["linked"].Success) &&
                        blocks.Cast<Match>().All(p => ExcludesWebRenderer(WithPragmaIncludes(assetPath, common + "\n" + p.Value)));
                    return (region, pipeline: PipelineValue.Match(text).Groups[1].Value, excluded);
                }).ToArray();
                foreach (var choice in choices)
                {
                    if (!choice.excluded || !choices.Any(c => !c.excluded && c.pipeline == choice.pipeline)) continue;
                    var (start, text) = choice.region;
                    edits.RemoveAll(e => e.Item1 >= start && e.Item1 < start + text.Length);
                    edits.Add((start, text.Length, ""));
                }
            }
            edits.Add((name.Index, name.Length, "Hidden/Fieldwork/Probe/" + Guid.NewGuid().ToString("N")));
            return RelocateIncludes(Replace(code, edits), assetPath);
        }

        internal static string ForWebRenderer(string code)
        {
            if (code == null) return null;
            string masked = WithoutComments(code);
            var edits = new List<(int, int, string)>();
            foreach (var directive in WebPragmas.Directives(Directive, masked, true))
            {
                if (directive.Groups[2].Value != "only_renderers") continue;
                var list = directive.Groups[4];
                if (!list.Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Contains("gles3")) return null;
                edits.Add((list.Index, list.Value.TrimEnd().Length, "gles3"));
            }
            foreach (Match block in Program.Matches(masked))
            {
                int marker = block.Value.IndexOf('\n');
                if (marker < 0) return null;
                edits.Add((block.Index + marker + 1, 0, "#pragma only_renderers gles3\n"));
            }
            return edits.Count == 0 ? null : Replace(code, edits);
        }

        internal static Shader SaveWebCopy(UnityEngine.Object asset, int? pass, Audit reviewed, string path)
        {
            var current = Audit.PreviewAsset(asset, pass, projector: reviewed.selectedProjector);
            if (string.IsNullOrEmpty(reviewed?.selectedCode) || current.selectedCode != reviewed.selectedCode ||
                current.selectedFingerprint != reviewed.selectedFingerprint)
                throw new InvalidOperationException("The preview changed. Preview the asset again before saving.");
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) || !path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase) ||
                path.Split('/').Any(p => p == "." || p == ".." || p.Any(char.IsControl) || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || p.Contains("\\") || p.Contains("\"")) ||
                !AssetDatabase.IsValidFolder(Path.GetDirectoryName(path).Replace('\\', '/')))
                throw new ArgumentException("Choose a new .shader file in an Assets folder.");
            if (File.Exists(path + ".meta")) throw new IOException("Choose a new shader filename: " + path);
            var name = ShaderName.Match(WithoutComments(reviewed.selectedCode)).Groups[2];
            string shaderName = "Web/" + Path.ChangeExtension(path.Substring("Assets/".Length), null).Replace('\\', '/');
            string code = reviewed.selectedCode.Remove(name.Index, name.Length).Insert(name.Index, shaderName);
            var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            try
            {
                using (file)
                using (var writer = new StreamWriter(file)) writer.Write(code);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                var environment = Inventory.Environment(out var pipelines);
                var keys = asset is Material material ? Audit.DeclaredKeywords(material) : Array.Empty<string>();
                using var compiler = new WebCompiler(environment.urp, pipelines);
                void Verify(WebCompiler scoped, string[] variant)
                {
                    var selected = new HashSet<string>();
                    string issue = scoped.Check(shader, variant, pass, selectedFallbacks: selected, projector: reviewed.selectedProjector);
                    if (issue != null) throw new InvalidOperationException(issue);
                    if (selected.Count != 0) throw new InvalidOperationException("The saved copy still selects " + string.Join(", ", selected) + ".");
                }
                var variants = Audit.MaterialVariants(shader, keys, asset is Material m && m.enableInstancing);
                if (reviewed.selectedProjector)
                {
                    foreach (var blend in UrpSettings.ProjectorBlends(pipelines, new[] { GraphCamera.Default }, true))
                    {
                        using var scoped = new WebCompiler(true, new[] { blend.pipeline });
                        foreach (var variant in variants) Verify(scoped, variant.Append(blend.keyword).Distinct().ToArray());
                    }
                }
                else foreach (var variant in variants) Verify(compiler, variant);
                return shader;
            }
            catch
            {
                if (!AssetDatabase.DeleteAsset(path) && File.Exists(path)) File.Delete(path);
                throw;
            }
        }
    }
}
