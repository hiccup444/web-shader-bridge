using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using DrawKey = System.ValueTuple<UnityEngine.Shader, int?, int, bool, bool, string, UnityEngine.Rendering.PassType?>;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed class WebCompiler : IDisposable
    {
        readonly Dictionary<Shader, string> graphImports = new Dictionary<Shader, string>();
        readonly Dictionary<DrawKey, (string error, int queue, string[][] variants)> cache = new();
        readonly Dictionary<DrawKey, HashSet<(string name, string kind)>> samplers = new();
        readonly Dictionary<(Shader, int, int), PassInput> passInputs = new Dictionary<(Shader, int, int), PassInput>();
        readonly Dictionary<Shader, List<(int start, string text)>> subSources = new Dictionary<Shader, List<(int, string)>>();
        readonly Dictionary<Shader, string> sharedSources = new Dictionary<Shader, string>();
        readonly HashSet<Shader> generated = new HashSet<Shader>();
        readonly Dictionary<Shader, Shader> layouts = new Dictionary<Shader, Shader>();
        readonly Dictionary<Shader, string> layoutTags = new Dictionary<Shader, string>();
        readonly Dictionary<Shader, string> fallbacks = new Dictionary<Shader, string>();
        readonly Dictionary<string, string> includeSources = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Dictionary<string, (string text, string[] keywords)[]> linkedSources = new Dictionary<string, (string, string[])[]>(StringComparer.Ordinal);
        readonly HashSet<DrawKey> checkingFallbacks = new();
        readonly Dictionary<DrawKey, string[]> usedFallbacks = new();
        internal readonly HashSet<Shader> vertexLimit = new HashSet<Shader>();
        internal readonly Dictionary<Shader, HashSet<string>> textureLimits = new Dictionary<Shader, HashSet<string>>();
        readonly Dictionary<(Shader, int), (string[] text, (string path, int ordinal)[] linked)> authoredPrograms =
            new Dictionary<(Shader, int), (string[], (string, int)[])>();
        sealed class PassInput
        {
            internal HashSet<string> declared;
            internal string program;
            internal string authored;
            internal bool backend;
            internal bool nativeMask;
            internal bool raster;
            internal PassType? collectionType;
        }
        readonly bool urp;
        readonly Action<string, float> progress;
        [Flags]
        enum Renderer { Forward = 1, TwoD = 2 }
        readonly Dictionary<int, Renderer[]> rendererChoices = new Dictionary<int, Renderer[]>();
        readonly RenderPipelineAsset[] pipelines;
        readonly BuiltinShaderDefine[] defines;
        readonly HashSet<string> platform;
        readonly bool lodCrossFade;
        public WebCompiler(bool urp, RenderPipelineAsset[] pipelines = null, Action<string, float> progress = null)
        {
            this.urp = urp;
            this.progress = progress;
            this.pipelines = urp ? (pipelines ?? Inventory.WebPipelines()).Where(p => p).ToArray() : Array.Empty<RenderPipelineAsset>();
            lodCrossFade = urp && (this.pipelines.Length == 0 || this.pipelines.Any(p =>
            {
                using var data = new SerializedObject(p);
                return data.FindProperty("m_EnableLODCrossFade")?.boolValue != false;
            }));
            defines = ShaderUtil.GetShaderPlatformKeywordsForBuildTarget(ShaderCompilerPlatform.GLES3x, BuildTarget.WebGL)
                .Where(k => k != BuiltinShaderDefine.SHADER_API_GLES31 && k != BuiltinShaderDefine.SHADER_API_GLES32)
                .Append(BuiltinShaderDefine.SHADER_API_GLES30).Distinct().ToArray();
            platform = new HashSet<string>(defines.Select(d => d.ToString()), StringComparer.Ordinal);
        }

        public string Check(Shader shader, string[] keywords, int? passIndex = null, int cameraRenderer = -1,
            HashSet<(string name, string kind)> observed = null, HashSet<string> selectedFallbacks = null, bool featureDraw = false,
            bool projector = false, PassType? collectionPass = null)
            => CheckQueue(shader, keywords, out _, passIndex, cameraRenderer, observed, selectedFallbacks, featureDraw, projector, collectionPass);

        internal string CheckQueue(Shader shader, string[] keywords, out int queue, int? passIndex = null, int cameraRenderer = -1,
            HashSet<(string name, string kind)> observed = null, HashSet<string> selectedFallbacks = null, bool featureDraw = false,
            bool projector = false, PassType? collectionPass = null, HashSet<string> materialKeys = null, List<string[]> projected = null)
        {
            queue = -1;
            if (!shader || shader.name == "Hidden/InternalErrorShader") return "Missing shader reference.";
            if (string.IsNullOrEmpty(shader.name)) return "Unity could not import the shader. Check its ShaderLab syntax and importer messages.";
            if (!graphImports.TryGetValue(shader, out var importError))
                graphImports[shader] = importError = GraphResources.ImportError(shader);
            if (importError != null) return importError;
            string state = string.Join(" ", keywords.OrderBy(k => k, StringComparer.Ordinal));
            if (materialKeys != null) state += " | " + string.Join(" ", materialKeys.OrderBy(k => k, StringComparer.Ordinal));
            var key = (shader, passIndex, cameraRenderer, featureDraw, projector, state, collectionPass);
            if (!cache.TryGetValue(key, out var saved))
            {
                var resources = new HashSet<(string, string)>();
                var selected = new HashSet<string>();
                string result = null;
                bool hardwareUnavailable = false;
                var variants = materialKeys == null ? null : new List<string[]>();
                if (collectionPass.HasValue && materialKeys == null)
                {
                    try { _ = new ShaderVariantCollection.ShaderVariant(Layout(shader), collectionPass.Value, keywords); }
                    catch (ArgumentException ex) { result = ex.Message; }
                }
                result ??= Compile(shader, keywords, passIndex, cameraRenderer, featureDraw, projector, collectionPass, resources, out hardwareUnavailable, out queue, materialKeys, variants);
                if (result != null && hardwareUnavailable && !generated.Contains(shader) && !string.IsNullOrEmpty(fallbacks[shader]) && checkingFallbacks.Add(key))
                {
                    try
                    {
                        string name = fallbacks[shader];
                        var fallback = Shader.Find(name);
                        var chain = new HashSet<string>();
                        if (fallback && fallback != shader && !name.EndsWith("/FallbackError", StringComparison.Ordinal) &&
                            CheckQueue(fallback, keywords, out int fallbackQueue, passIndex, cameraRenderer, resources, chain, featureDraw, projector, collectionPass, materialKeys, variants) == null)
                        {
                            result = null;
                            queue = fallbackQueue;
                            selected.Add(name);
                            selected.UnionWith(chain);
                            if (textureLimits.TryGetValue(fallback, out var limits))
                            {
                                if (!textureLimits.TryGetValue(shader, out var notes)) textureLimits.Add(shader, notes = new HashSet<string>());
                                notes.UnionWith(limits);
                            }
                        }
                    }
                    finally { checkingFallbacks.Remove(key); }
                }
                const string lod = "LOD_FADE_CROSSFADE";
                if (result == null && !collectionPass.HasValue && lodCrossFade && !keywords.Contains(lod))
                {
                    var keyword = Layout(shader).keywordSpace.FindKeyword(lod);
                    if (keyword.isValid && keyword.isOverridable)
                    {
                        result = CheckQueue(shader, keywords.Append(lod).ToArray(), out int lodQueue, passIndex, cameraRenderer, resources, selected, featureDraw, projector);
                        if (queue != lodQueue) queue = -1;
                    }
                }
                samplers[key] = resources;
                usedFallbacks[key] = selected.Count == 0 ? Array.Empty<string>() : selected.ToArray();
                cache[key] = saved = (result, queue, variants?.ToArray());
            }
            queue = saved.queue;
            if (saved.error == null && projected != null) projected.AddRange(saved.variants);
            if (saved.error == null && observed != null) observed.UnionWith(samplers[key]);
            if (saved.error == null && selectedFallbacks != null) selectedFallbacks.UnionWith(usedFallbacks[key]);
            return saved.error;
        }

        internal Shader CreateCandidate(string code)
        {
            var shader = ShaderUtil.CreateShaderAsset(code, false);
            if (shader)
            {
                generated.Add(shader);
                ReadPrograms(shader, code);
            }
            return shader;
        }

        void ReadPrograms(Shader shader, string code)
        {
            layouts.Add(shader, null);
            string masked = ShaderSource.WithoutComments(code);
            var regions = ShaderSource.Subshaders(masked);
            subSources.Add(shader, regions);
            sharedSources.Add(shader, regions.Count == 0 ? "" : ShaderSource.Shared(masked.Substring(0, regions[0].start)));
            fallbacks.Add(shader, ShaderSource.DeclaredFallback(masked));
            string backend = null;
            switch (SystemInfo.graphicsDeviceType)
            {
                case GraphicsDeviceType.Direct3D11: case GraphicsDeviceType.Direct3D12: backend = "d3d11"; break;
                case GraphicsDeviceType.Metal: backend = "metal"; break;
                case GraphicsDeviceType.Vulkan: backend = "vulkan"; break;
                case GraphicsDeviceType.OpenGLCore: backend = "glcore"; break;
                case GraphicsDeviceType.OpenGLES3: backend = "gles3"; break;
            }
            string LinkedLayout(string name)
            {
                var donor = Shader.Find(name);
                if (!donor || donor == shader) return null;
                var proxy = Layout(donor);
                if (proxy == donor) return null;
                ShaderUtil.RegisterShader(proxy);
                return proxy.name;
            }
            string probe = ShaderSource.EditorProbe(code, AssetDatabase.GetAssetPath(shader), backend, masked, regions, LinkedLayout, out var tag);
            layoutTags.Add(shader, tag);
            if (probe != null) layouts[shader] = ShaderUtil.CreateShaderAsset(probe, false);
        }

        internal Shader Layout(Shader shader)
        {
            if (!layouts.TryGetValue(shader, out var probe))
            {
                ReadPrograms(shader, ShaderSource.Read(shader));
                probe = layouts[shader];
            }
            return probe ? probe : shader;
        }

        static bool RasterPass(ShaderData.Pass pass) => !pass.HasShaderStage(ShaderType.Geometry) &&
            !pass.HasShaderStage(ShaderType.Hull) && !pass.HasShaderStage(ShaderType.Domain);

        bool MatchesPipeline(ShaderData.Subshader sub)
        {
            string tag = sub.FindTagValue(new ShaderTagId("RenderPipeline")).name;
            return string.IsNullOrEmpty(tag) || urp && string.Equals(tag, "UniversalPipeline", StringComparison.OrdinalIgnoreCase);
        }

        (string text, string[] keywords) LinkedSource((string path, int ordinal) link)
        {
            var matches = LinkedPasses(link.path);
            if (matches.Length == 0) return ("", Array.Empty<string>());
            return matches[link.ordinal < 0 ? matches.Length - 1 : link.ordinal];
        }

        (string text, string[] keywords)[] LinkedPasses(string path)
        {
            if (linkedSources.TryGetValue(path, out var saved)) return saved;
            linkedSources[path] = Array.Empty<(string, string[])>();
            int split = path.LastIndexOf('/');
            if (split <= 0) return linkedSources[path];
            var donor = Shader.Find(path.Substring(0, split));
            if (!donor) return linkedSources[path];
            var layout = Layout(donor);
            var data = ShaderUtil.GetShaderData(layout);
            string name = path.Substring(split + 1);
            var regions = subSources[donor];
            for (int s = 0; s < data.SerializedSubshaderCount; s++)
            {
                var sub = data.GetSerializedSubshader(s);
                if (!MatchesPipeline(sub)) continue;
                int index = s;
                if (layoutTags[donor] != null && !int.TryParse(sub.FindTagValue(new ShaderTagId(layoutTags[donor])).name, out index)) continue;
                var matches = Enumerable.Range(0, sub.PassCount).Where(p =>
                    string.Equals(sub.GetPass(p).Name, name, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (matches.Length == 0) continue;
                string owner = AssetDatabase.GetAssetPath(donor);
                string body = index >= 0 && index < regions.Count ? regions[index].text : "";
                var programs = ShaderSource.AuthoredPrograms(body, sharedSources[donor], sub.PassCount, out var linked,
                    i => sub.GetPass(i).Name, key => LinkedPasses(key).Length);
                (string text, string[] keywords) Read(int p) => linked[p].path == null
                    ? (ShaderSource.RelocateIncludes(programs[p], owner),
                        sub.GetPass(p).IsGrabPass ? Array.Empty<string>() : ShaderUtil.GetPassKeywords(layout, new PassIdentifier((uint)s, (uint)p)).Select(k => k.name).ToArray())
                    : LinkedSource(linked[p]);
                bool Supported(int p, string text)
                {
                    var pass = sub.GetPass(p);
                    if (pass.IsGrabPass || !RasterPass(pass)) return false;
                    string expanded = ShaderSource.WithPragmaIncludes("", text, includeSources);
                    return !(ShaderSource.NativeRendererMask(expanded, "", defines) ?? ShaderSource.ExcludesWebRenderer(expanded, platform));
                }
                var inputs = matches.Select(Read).ToArray();
                linkedSources[path] = inputs;
                if (matches.Where((p, i) => Supported(p, inputs[i].text)).Any() ||
                    Enumerable.Range(0, sub.PassCount).Except(matches).Any(p => !sub.GetPass(p).IsGrabPass && Supported(p, Read(p).text))) return inputs;
            }
            return linkedSources[path];
        }

        internal string CandidateSource(Shader shader, out string edits, string[] textures = null, bool webOnly = false, Action rendererOnly = null)
        {
            var code = ShaderSource.Candidate(shader, out edits, urp, textures, Layout(shader), layoutTags[shader], webOnly ? null : rendererOnly);
            if (!webOnly || code == null) return code;
            var restricted = ShaderSource.ForWebRenderer(code);
            if (restricted == null) return null;
            edits += "\nCompile the generated copy for gles3 only. Test vertex output limits on your target devices.";
            return restricted;
        }

        internal Material BuildMaterial(Material source, Shader target, List<PropertyMap> properties, List<KeywordMap> keywords, bool sameLayout, bool standardLit = false, bool standardParticles = false, bool legacyDiffuse = false)
        {
            if (sameLayout || standardLit || standardParticles || legacyDiffuse) return MaterialBuilder.Create(source, target, properties, keywords, sameLayout, standardLit, standardParticles, legacyDiffuse);
            Shader sourceLayout = source.shader ? Layout(source.shader) : null;
            Shader targetLayout = Layout(target);
            Material input = source;
            var copies = new List<Material>();
            try
            {
                if (sourceLayout && sourceLayout != source.shader)
                {
                    var chain = new Stack<Material>();
                    for (var owner = source; owner; owner = owner.parent) chain.Push(owner);
                    Material parent = null;
                    foreach (var owner in chain)
                    {
                        var copy = UnityEngine.Object.Instantiate(owner);
                        copies.Add(copy);
                        using var data = new SerializedObject(copy);
                        data.FindProperty("m_Shader").objectReferenceValue = sourceLayout;
                        data.ApplyModifiedPropertiesWithoutUndo();
                        if (parent) copy.parent = parent;
                        parent = copy;
                    }
                    input = parent;
                }
                var result = MaterialBuilder.Create(input, targetLayout, properties, keywords);
                if (targetLayout != target)
                {
                    using var data = new SerializedObject(result);
                    data.FindProperty("m_Shader").objectReferenceValue = target;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                return result;
            }
            finally
            {
                for (int i = copies.Count - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(copies[i]);
            }
        }

        public void Dispose()
        {
            foreach (var probe in layouts.Values) if (probe) UnityEngine.Object.DestroyImmediate(probe);
            layouts.Clear();
        }

        internal static bool UsesWebGlsl(byte[] program)
        {
            const string directive = "#version";
            for (int i = 0; i + directive.Length < program.Length; i++)
            {
                if (program[i] != '#') continue;
                int j = 1;
                while (j < directive.Length && program[i + j] == directive[j]) j++;
                if (j != directive.Length) continue;
                int start = i + j;
                while (start < program.Length && (program[start] == ' ' || program[start] == '\t')) start++;
                if (start + 2 >= program.Length) continue;
                int version = 0;
                for (j = start; j < start + 3 && program[j] >= '0' && program[j] <= '9'; j++)
                    version = version * 10 + program[j] - '0';
                if (j == start + 3 && version > 300) return false;
            }
            return true;
        }

        static readonly HashSet<string> Skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Meta", "SceneSelectionPass", "Picking", "UniversalGBuffer", "Deferred", "PrePassBase", "PrePassFinal", "MotionVectors", "XRMotionVectors"
        };
        internal static bool SkipPass(string mode) => Skipped.Contains(mode ?? "");

        static Renderer CameraRenderer(RenderPipelineAsset pipeline, int index)
        {
            using var asset = new SerializedObject(pipeline);
            for (var type = Inventory.RendererData(asset, index, out _)?.GetType(); type != null; type = type.BaseType)
            {
                if (type.FullName == "UnityEngine.Rendering.Universal.Renderer2DData") return Renderer.TwoD;
                if (type.FullName == "UnityEngine.Rendering.Universal.UniversalRendererData") return Renderer.Forward;
            }
            return 0;
        }

        internal static bool PrefersProjector(Shader shader)
        {
            if (!shader) return false;
            var layout = ShaderUtil.GetShaderData(shader);
            bool projector = false;
            for (int s = 0; s < layout.SerializedSubshaderCount; s++)
            {
                var sub = layout.GetSerializedSubshader(s);
                for (int i = 0; i < sub.PassCount; i++)
                {
                    var pass = sub.GetPass(i);
                    string mode = pass.FindTagValue(new ShaderTagId("LightMode")).name;
                    if (ColorRenderers(mode) != 0) return false;
                    projector |= mode == "DecalScreenSpaceProjector";
                }
            }
            return projector;
        }

        static Renderer ColorRenderers(string mode)
        {
            switch (mode?.ToUpperInvariant())
            {
                case null: case "": case "SRPDEFAULTUNLIT": return Renderer.Forward | Renderer.TwoD;
                case "UNIVERSALFORWARD": case "UNIVERSALFORWARDONLY": return Renderer.Forward;
                case "UNIVERSAL2D": return Renderer.TwoD;
                default: return 0;
            }
        }

        static readonly HashSet<string> Auxiliary = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "ShadowCaster", "DepthOnly", "DepthNormals", "DepthNormalsOnly", "NormalsRendering" };

        static PassType CollectionPassType(Shader layout, int subshader, int index, ShaderData.Pass pass, string mode)
        {
            if (pass.IsGrabPass) return PassType.GrabPass;
            if (string.IsNullOrEmpty(mode))
            {
                // An explicitly empty LightMode belongs to the SRP bucket. FindTagValue also returns empty for an omitted tag.
                using var data = new SerializedObject(layout);
                var tags = data.FindProperty($"m_ParsedForm.m_SubShaders.Array.data[{subshader}].m_Passes.Array.data[{index}].m_State.m_Tags.tags");
                if (tags != null && tags.isArray)
                    for (int i = 0; i < tags.arraySize; i++)
                        if (string.Equals(tags.GetArrayElementAtIndex(i).FindPropertyRelative("first")?.stringValue, "LightMode", StringComparison.OrdinalIgnoreCase))
                            return PassType.ScriptableRenderPipeline;
                return PassType.Normal;
            }
            switch (mode.ToUpperInvariant())
            {
                case "ALWAYS": return PassType.Normal;
                case "VERTEX": return PassType.Vertex;
                case "VERTEXLM": return PassType.VertexLM;
#pragma warning disable CS0618 // Older collections still serialize these pass types.
                case "VERTEXLMRGBM": return PassType.VertexLMRGBM;
                case "PREPASSBASE": return PassType.LightPrePassBase;
                case "PREPASSFINAL": return PassType.LightPrePassFinal;
#pragma warning restore CS0618
                case "FORWARDBASE": return PassType.ForwardBase;
                case "FORWARDADD": return PassType.ForwardAdd;
                case "SHADOWCASTER": return PassType.ShadowCaster;
                case "DEFERRED": return PassType.Deferred;
                case "META": return PassType.Meta;
                case "MOTIONVECTORS": return PassType.MotionVectors;
                case "SRPDEFAULTUNLIT": return PassType.ScriptableRenderPipelineDefaultUnlit;
                default: return PassType.ScriptableRenderPipeline;
            }
        }

        internal IEnumerable<string[]> FallbackKeywordSets(Shader shader, RuntimeVariant draw)
        {
            if (draw.materialKeys == null) return new[] { draw.keywords };
            var variants = new List<string[]>();
            var error = CheckQueue(shader, draw.keywords, out _, featureDraw: true, collectionPass: draw.pass,
                materialKeys: draw.materialKeys, projected: variants);
            if (error != null) throw new ArgumentException(error);
            return variants;
        }

        string Compile(Shader shader, string[] keywords, int? passIndex, int cameraRenderer, bool featureDraw, bool projector,
            PassType? collectionPass, HashSet<(string, string)> resources, out bool hardwareUnavailable, out int queue, HashSet<string> materialKeys, List<string[]> projected)
        {
            hardwareUnavailable = true;
            queue = -1;
            if (!rendererChoices.TryGetValue(cameraRenderer, out var renderers))
            {
                renderers = pipelines.Length == 0 ? new[] { Renderer.Forward } :
                    pipelines.Select(p => CameraRenderer(p, cameraRenderer)).Distinct().ToArray();
                rendererChoices.Add(cameraRenderer, renderers);
            }
            var layout = Layout(shader);
            var regions = subSources[shader];
            string path = AssetDatabase.GetAssetPath(shader);
            bool cameraTextures = urp && (path.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase) || StandardParticles.StockTarget(path));
            var data = ShaderUtil.GetShaderData(layout);
            var errors = new List<string>();
            string variant = keywords.Length == 0 ? "<default>" : string.Join(" ", keywords);
            for (int s = 0; s < data.SerializedSubshaderCount; s++)
            {
                resources.Clear();
                projected?.Clear();
                var sub = data.GetSerializedSubshader(s);
                string pipeline = sub.FindTagValue(new ShaderTagId("RenderPipeline")).name;
                if (!MatchesPipeline(sub))
                {
                    errors.Add(shader.name + " / subshader " + s + " [" + variant + "]: RenderPipeline tag " + pipeline + " does not match the Web pipeline.");
                    continue;
                }
                var modes = Enumerable.Range(0, sub.PassCount)
                    .Select(p => sub.GetPass(p).FindTagValue(new ShaderTagId("LightMode")).name).ToArray();
                int authoredIndex = s;
                if (layoutTags[shader] != null &&
                    !int.TryParse(sub.FindTagValue(new ShaderTagId(layoutTags[shader])).name, out authoredIndex)) continue;
                if (sub.PassCount == 0) continue;
                string body = authoredIndex >= 0 && authoredIndex < regions.Count ? regions[authoredIndex].text : "";
                PassInput Input(int p)
                {
                    if (passInputs.TryGetValue((shader, s, p), out var existing)) return existing;
                    if (!authoredPrograms.TryGetValue((shader, s), out var source))
                    {
                        var programs = ShaderSource.AuthoredPrograms(body, sharedSources[shader], sub.PassCount, out var linked,
                            i => sub.GetPass(i).Name, key => LinkedPasses(key).Length);
                        authoredPrograms.Add((shader, s), source = (programs, linked));
                    }
                    var id = new PassIdentifier((uint)s, (uint)p);
                    var pass = sub.GetPass(p);
                    string program = ShaderSource.WithoutComments(pass.SourceCode ?? "");
                    var link = source.linked[p];
                    var donor = link.path == null ? default : LinkedSource(link);
                    string owner = AssetDatabase.GetAssetPath(shader);
                    string raw = link.path == null ? source.text[p] : donor.text;
                    string authored = ShaderSource.WithPragmaIncludes(owner, raw, includeSources);
                    bool? mask = ShaderSource.NativeRendererMask(authored, owner, defines);
                    bool backend = !(mask ?? (ShaderSource.ExcludesWebRenderer(authored, platform) || ShaderSource.ExcludesWebRenderer(program, platform)));
#if UNITY_6000_3_OR_NEWER
                    // Linked passes can report false here even when the imported donor supplies valid GLES bytecode.
                    backend &= link.path != null && link.path.EndsWith("/" + pass.Name, StringComparison.OrdinalIgnoreCase) ||
                        ShaderUtil.IsGraphicsAPISupported(layout, in id, GraphicsDeviceType.OpenGLES3);
#endif
                    var input = new PassInput {
                        program = program, authored = authored, backend = backend, nativeMask = mask.HasValue, raster = RasterPass(pass),
                        declared = new HashSet<string>(link.path != null ? donor.keywords : pass.IsGrabPass ? Array.Empty<string>() :
                            ShaderUtil.GetPassKeywords(layout, id).Select(k => k.name), StringComparer.Ordinal)
                    };
                    passInputs.Add((shader, s, p), input);
                    return input;
                }
                if (sub.PassCount > 0 && !Enumerable.Range(0, sub.PassCount).Any(p => Input(p).backend))
                {
                    errors.Add(shader.name + " / subshader " + s + " [" + variant + "]: all passes exclude the WebGL 2 renderer.");
                    continue;
                }
                if (!Enumerable.Range(0, sub.PassCount).Any(p => Input(p).backend && Input(p).raster))
                {
                    for (int p = 0; p < sub.PassCount; p++)
                        if (Input(p).backend) errors.Add(shader.name + " / subshader " + s + " / pass " + p + " " +
                            sub.GetPass(p).Name + " [" + variant + "]: WebGL 2 needs a raster fallback for geometry or tessellation stages.");
                    continue;
                }
                hardwareUnavailable = false;
                if (projector)
                {
                    const string name = "DecalScreenSpaceProjector";
                    int index = -1;
                    for (int p = 0; p < sub.PassCount; p++)
                        if (string.Equals(sub.GetPass(p).Name, name, StringComparison.OrdinalIgnoreCase)) { index = p; break; }
                    if (index < 0 || !string.Equals(modes[index], name, StringComparison.Ordinal))
                        return shader.name + " needs a pass named and tagged DecalScreenSpaceProjector. Assign a URP decal material to the projector.";
                    passIndex = index;
                }
                if (passIndex.HasValue && (passIndex.Value < 0 || passIndex.Value >= sub.PassCount))
                    return shader.name + " / subshader " + s + ": renderer feature requests missing pass index " + passIndex + ".";
                var failures = new List<string>();
                int compiled = 0;
                Renderer color = 0;
                bool compilerError = false;
                for (int p = 0; p < sub.PassCount; p++)
                {
                    var pass = sub.GetPass(p);
                    if (collectionPass.HasValue)
                    {
                        var candidate = Input(p);
                        candidate.collectionType ??= CollectionPassType(layout, s, p, pass, modes[p]);
                        if (candidate.collectionType != collectionPass || !keywords.All(candidate.declared.Contains)) continue;
                        if (!candidate.backend) continue;
                    }
                    if (passIndex.HasValue ? passIndex.Value != p : !(collectionPass.HasValue && featureDraw) && SkipPass(modes[p])) continue;
                    if (pass.IsGrabPass)
                    {
                        if (urp) failures.Add(shader.name + " / subshader " + s + " / pass " + p + " [" + variant +
                            "]: URP needs a scene-color or renderer-feature fallback for GrabPass.");
                        continue;
                    }
                    Renderer drawable = ColorRenderers(modes[p]);
                    if (!passIndex.HasValue && !featureDraw && urp && !renderers.Any(r => (r & drawable) != 0) && !Auxiliary.Contains(modes[p])) continue;
                    var input = Input(p);
                    if (!input.backend)
                    {
                        failures.Add(shader.name + " / subshader " + s + " / pass " + p + " " + pass.Name + " [" + variant +
                            "]: the source pragma or imported pass excludes the WebGL 2 renderer.");
                        continue;
                    }
                    var active = new HashSet<string>(keywords.Where(input.declared.Contains), StringComparer.Ordinal);
                    if (materialKeys != null)
                    {
                        active.UnionWith(materialKeys.Where(input.declared.Contains));
                        projected.Add(active.OrderBy(k => k, StringComparer.Ordinal).ToArray());
                    }
                    var groups = ShaderSource.RequiredKeywordSets(input.program, input.declared, active, platform);
                    string[] passKeys = ShaderSource.PassKeywords(groups, active);
                    active.UnionWith(passKeys);
                    string label = shader.name + " / subshader " + s + " / pass " + p + " " + pass.Name + " [" +
                        (passKeys.Length == 0 ? "<default>" : string.Join(" ", passKeys)) + "]";
                    progress?.Invoke(label, (float)p / sub.PassCount);
                    var requirements = ShaderSource.UnsupportedRequirements(input.program, input.declared, active, platform)
                        .Concat(ShaderSource.UnsupportedRequirements(input.authored, input.declared, active, platform));
                    var missing = requirements.Where(r => r.keywords.Length == 0 || r.keywords.Any(active.Contains))
                        .Select(r => r.feature).Distinct().ToArray();
                    if (missing.Length > 0)
                    {
                        failures.Add(label + ": the shader requires " + string.Join(", ", missing) +
                            ". Disable the dependent feature or map this material to a WebGL 2 raster fallback.");
                        continue;
                    }
                    if (!input.raster)
                    {
                        failures.Add(label + ": WebGL 2 needs a raster fallback for geometry or tessellation stages.");
                        continue;
                    }
                    var restrictions = ShaderSource.Restrictions(input.program, input.declared, active, platform, !input.nativeMask)
                        .Concat(ShaderSource.Restrictions(input.authored, input.declared, active, platform, !input.nativeMask));
                    bool restricted = restrictions.Any(keys => keys.Length == 0 || keys.Any(active.Contains));
                    if (restricted)
                    {
                        failures.Add(label + ": the source pragma excludes WebGL 2 or requires a higher shader target.");
                        continue;
                    }
                    var result = pass.CompileVariant(ShaderType.Vertex, passKeys, ShaderCompilerPlatform.GLES3x, BuildTarget.WebGL, defines);
                    foreach (var msg in result.Messages ?? Array.Empty<ShaderMessage>())
                        if (msg.severity == ShaderCompilerMessageSeverity.Error)
                        {
                            failures.Add(label + ": " + msg.file + "(" + msg.line + ") " + msg.message);
                            compilerError = true;
                        }
                    if (!result.Success || result.ShaderData == null || result.ShaderData.Length == 0)
                        failures.Add(label + ": GLES3 returned no usable program.");
                    else
                    {
                        if (!UsesWebGlsl(result.ShaderData))
                        {
                            failures.Add(label + ": the compiler emitted a GLSL ES version above 3.00. Lower the target or map a WebGL 2 fallback.");
                            continue;
                        }
#if UNITY_EDITOR_WIN
                        if (generated.Contains(shader) && layout == shader && (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11 ||
                            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12))
                        {
                            // Unity can replay Editor import errors while serializing a Web-only material table.
                            var desktop = pass.CompileVariant(ShaderType.Vertex, passKeys, ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64);
                            foreach (var message in desktop.Messages ?? Array.Empty<ShaderMessage>())
                                if (message.severity == ShaderCompilerMessageSeverity.Error)
                                {
                                    if (message.message.IndexOf("X4571", StringComparison.OrdinalIgnoreCase) >= 0) vertexLimit.Add(shader);
                                    failures.Add(label + ": Unity's D3D vertex importer reported " + message.message.TrimEnd('.') +
                                        ". Review the generated copy or choose a fallback.");
                                    compilerError = true;
                                }
                        }
#endif
                        compiled++;
                        color |= drawable;
                        resources.UnionWith(IntegerSamplers.Read(result.ShaderData));
                        if (cameraTextures)
                            foreach (var binding in result.TextureBindings ?? Array.Empty<ShaderData.TextureBindingInfo>())
                                if (binding.Name == GraphResources.Color || binding.Name == GraphResources.Depth) resources.Add((binding.Name, "camera"));
                        int textures = IntegerSamplers.FragmentTextures(result.ShaderData);
                        if (textures > 16)
                        {
                            if (!textureLimits.TryGetValue(shader, out var notes)) textureLimits.Add(shader, notes = new HashSet<string>());
                            notes.Add(label + " declares " + textures + " fragment texture units. WebGL 2 guarantees 16. " +
                                "Test the material on your target GPU or map it to a lighter shader.");
                        }
                    }
                }
                if (urp && !collectionPass.HasValue && !passIndex.HasValue && !featureDraw && failures.Count == 0 && !renderers.All(r => (r & color) != 0))
                    return shader.name + " / subshader " + s + " [" + variant + "]: no color pass for the configured Web URP renderer. LightMode: " +
                        string.Join(", ", modes.Select(m => string.IsNullOrEmpty(m) ? "<untagged>" : m)) +
                        ". Use a forward or Universal2D color pass for the selected renderer, or map a raster fallback. Custom renderer features need a player test.";
                if (compiled > 0 && failures.Count == 0)
                {
                    queue = GraphResources.QueueIndex(sub.FindTagValue(new ShaderTagId("Queue")).name);
                    return null;
                }
                errors.AddRange(failures);
                if (collectionPass.HasValue && failures.Count == 0)
                    errors.Add(shader.name + " / subshader " + s + ": no Web pass for " + collectionPass.Value + " [" + variant + "].");
                if (compilerError) break;
            }
            projected?.Clear();
            foreach (var message in ShaderUtil.GetShaderMessages(shader))
                if (message.severity == ShaderCompilerMessageSeverity.Error &&
                    (message.platform == ShaderCompilerPlatform.None || message.platform == ShaderCompilerPlatform.GLES3x))
                {
                    hardwareUnavailable = false;
                    errors.Add(shader.name + " [" + variant + "] " + message.file + "(" + message.line + "): " + message.message);
                }
            return errors.Count > 0 ? string.Join("\n", errors.Distinct()) :
                shader.name + " [" + variant + "]: no compatible raster subshader for this pipeline.";
        }
    }
}
