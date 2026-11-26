using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Editor
{
    [Serializable]
    public class PropertyMap
    {
        public string from;
        public string to;
    }

    [Serializable]
    public class KeywordMap
    {
        public enum Operation { Copy, Enable, Disable }
        public Operation operation;
        [Tooltip("Source material keyword for Copy.")]
        public string from;
        public string to;
    }

    [Serializable]
    public class OptionalTextureRule
    {
        public Shader shader;
        public string texture;
    }

    [Serializable]
    public class FallbackRule
    {
        [Tooltip("A material rule takes precedence over a shader rule.")]
        public Material material;
        public Shader shader;
        public Shader fallback;
        [Tooltip("Use this fallback even when the original compiles, for example after a visual test in a browser.")]
        public bool alwaysUseOnWeb;
        [Tooltip("Keep the Legacy Diffuse fade or alpha cutoff on the Web copy.")]
        public bool legacyDiffuse;
        [Tooltip("Translate Standard rendering mode, smoothness and workflow for URP/Lit.")]
        public bool standardLit;
        public bool standardParticles;
        public List<PropertyMap> properties = new List<PropertyMap>();
        public List<KeywordMap> keywords = new List<KeywordMap>();
    }

    [Serializable]
    public class GraphTextureProvider
    {
        public Shader graph;
        public Material material;
        public UnityEngine.Rendering.RenderPipelineAsset pipeline;
        public string camera;
        public int renderer;
        public string texture;
    }

    [FilePath("ProjectSettings/WebShaderBridge.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class BridgeSettings : ScriptableSingleton<BridgeSettings>
    {
        public List<FallbackRule> fallbacks = new List<FallbackRule>();
        public List<GraphTextureProvider> graphTextureProviders = new List<GraphTextureProvider>();
        public List<Object> dynamicRoots = new List<Object>();
        [Tooltip("Use the unclustered light loop when available, or zero optional integer texture loads in this shader's Web copy.")]
        public List<OptionalTextureRule> optionalTextures = new List<OptionalTextureRule>();
        [Tooltip("Generate GLES3-only shader copies for these materials when the Windows vertex importer exceeds its output limit.")]
        public List<Shader> webOnlyShaders = new List<Shader>();
        [Tooltip("Try the authored passes when Unity would select the shader's Fallback on Web.")]
        public List<Shader> primaryShaders = new List<Shader>();
        [Tooltip("Compute assets for which the project's Web code already provides a CPU or raster path.")]
        public List<ComputeShader> guardedCompute = new List<ComputeShader>();

        public void SaveRules() => Save(true);
    }
}
