using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed class WebCompiler
    {
        readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        readonly Dictionary<(Shader, int, int), PassInput> passInputs = new Dictionary<(Shader, int, int), PassInput>();
        readonly Dictionary<Shader, List<(int start, string text)>> subSources = new Dictionary<Shader, List<(int, string)>>();
        sealed class PassInput
        {
            internal HashSet<string> declared;
            internal string[][] required;
            internal string[][] restrictions;
            internal (string feature, string[] keywords)[] requirements;
        }
        readonly bool urp;
        readonly BuiltinShaderDefine[] defines;
        public WebCompiler(bool urp)
        {
            this.urp = urp;
            defines = ShaderUtil.GetShaderPlatformKeywordsForBuildTarget(ShaderCompilerPlatform.GLES3x, BuildTarget.WebGL)
                .Where(k => k != BuiltinShaderDefine.SHADER_API_GLES31 && k != BuiltinShaderDefine.SHADER_API_GLES32)
                .Append(BuiltinShaderDefine.SHADER_API_GLES30).Distinct().ToArray();
        }

        public string Check(Shader shader, string[] keywords)
        {
            if (!shader || shader.name == "Hidden/InternalErrorShader") return "Missing shader reference.";
            string key = shader.GetInstanceID() + ":" + string.Join(" ", keywords.OrderBy(k => k));
            if (!cache.TryGetValue(key, out var result))
            {
                result = Compile(shader, keywords);
                cache.Add(key, result);
            }
            return result;
        }

        static readonly HashSet<string> Skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Meta", "SceneSelectionPass", "Picking", "UniversalGBuffer", "Deferred", "PrePassBase", "PrePassFinal", "MotionVectors", "XRMotionVectors"
        };
        internal static bool SkipPass(string mode) => Skipped.Contains(mode ?? "");

        static bool LegacyColor(string mode) => string.Equals(mode, "ForwardBase", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(mode, "ForwardAdd", StringComparison.OrdinalIgnoreCase);

        string Compile(Shader shader, string[] keywords)
        {
            if (!subSources.TryGetValue(shader, out var regions))
                subSources.Add(shader, regions = ShaderSource.Subshaders(ShaderSource.WithoutComments(ShaderSource.Read(shader))));
            var data = ShaderUtil.GetShaderData(shader);
            var errors = new List<string>();
            string variant = keywords.Length == 0 ? "<default>" : string.Join(" ", keywords);
            for (int s = 0; s < data.SerializedSubshaderCount; s++)
            {
                var sub = data.GetSerializedSubshader(s);
                string pipeline = sub.FindTagValue(new ShaderTagId("RenderPipeline")).name;
                if (!string.IsNullOrEmpty(pipeline) && (!urp || !string.Equals(pipeline, "UniversalPipeline", StringComparison.OrdinalIgnoreCase)))
                {
                    errors.Add(shader.name + " / subshader " + s + " [" + variant + "]: RenderPipeline tag " + pipeline + " does not match the Web pipeline.");
                    continue;
                }
                var modes = Enumerable.Range(0, sub.PassCount)
                    .Select(p => sub.GetPass(p).FindTagValue(new ShaderTagId("LightMode")).name).ToArray();
                if (urp && modes.Any(LegacyColor) && !modes.Any(m => string.IsNullOrEmpty(m) ||
                    new[] { "UniversalForward", "UniversalForwardOnly", "SRPDefaultUnlit" }.Contains(m, StringComparer.OrdinalIgnoreCase)))
                {
                    errors.Add(shader.name + " / subshader " + s + " [" + variant + "]: Built-in forward lighting passes require a URP fallback.");
                    continue;
                }
                var failures = new List<string>();
                int compiled = 0;
                bool compilerError = false;
                for (int p = 0; p < sub.PassCount; p++)
                {
                    var pass = sub.GetPass(p);
                    if (SkipPass(modes[p]) || (urp && LegacyColor(modes[p]))) continue;
                    if (pass.IsGrabPass)
                    {
                        if (urp) failures.Add(shader.name + " / subshader " + s + " / pass " + p + " [" + variant +
                            "]: URP needs a scene-color or renderer-feature fallback for GrabPass.");
                        continue;
                    }
                    if (!passInputs.TryGetValue((shader, s, p), out var input))
                    {
                        string program = ShaderSource.WithoutComments(pass.SourceCode ?? "");
                        string body = s < regions.Count ? regions[s].text : "";
                        string authored = ShaderSource.SinglePass(body) || ShaderSource.SingleSurface(body) ? body : "";
                        var id = new PassIdentifier((uint)s, (uint)p);
                        input = new PassInput
                        {
                            declared = new HashSet<string>(ShaderUtil.GetPassKeywords(shader, id).Select(k => k.name), StringComparer.Ordinal),
                            required = ShaderSource.RequiredKeywordSets(program),
                            restrictions = ShaderSource.Restrictions(program).Concat(ShaderSource.Restrictions(authored)).ToArray(),
                            requirements = ShaderSource.UnsupportedRequirements(program).Concat(ShaderSource.UnsupportedRequirements(authored)).ToArray()
                        };
                        passInputs.Add((shader, s, p), input);
                    }
                    string[] passKeys = ShaderSource.PassKeywords(input.required, keywords.Where(input.declared.Contains));
                    string label = shader.name + " / subshader " + s + " / pass " + p + " " + pass.Name + " [" +
                        (passKeys.Length == 0 ? "<default>" : string.Join(" ", passKeys)) + "]";
                    var missing = input.requirements.Where(r => r.keywords.Length == 0 || r.keywords.Any(passKeys.Contains))
                        .Select(r => r.feature).Distinct().ToArray();
                    if (missing.Length > 0)
                    {
                        failures.Add(label + ": the shader requires " + string.Join(", ", missing) +
                            ". Disable the dependent feature or map this material to a WebGL 2 raster fallback.");
                        continue;
                    }
                    if (pass.HasShaderStage(ShaderType.Hull) || pass.HasShaderStage(ShaderType.Domain) || pass.HasShaderStage(ShaderType.Geometry))
                    {
                        failures.Add(label + ": WebGL 2 needs a raster fallback for geometry or tessellation stages.");
                        continue;
                    }
                    bool restricted = input.restrictions.Any(keys => keys.Length == 0 || keys.Any(passKeys.Contains));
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
                    else compiled++;
                }
                if (compiled > 0 && failures.Count == 0) return null;
                errors.AddRange(failures);
                if (compilerError) break;
            }
            foreach (var message in ShaderUtil.GetShaderMessages(shader))
                if (message.severity == ShaderCompilerMessageSeverity.Error &&
                    (message.platform == ShaderCompilerPlatform.None || message.platform == ShaderCompilerPlatform.GLES3x))
                    errors.Add(shader.name + " [" + variant + "] " + message.file + "(" + message.line + "): " + message.message);
            return errors.Count > 0 ? string.Join("\n", errors.Distinct()) :
                shader.name + " [" + variant + "]: no compatible raster subshader for this pipeline.";
        }
    }
}
