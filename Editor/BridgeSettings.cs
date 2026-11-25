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
    public class FallbackRule
    {
        [Tooltip("A material rule takes precedence over a shader rule.")]
        public Material material;
        public Shader shader;
        public Shader fallback;
        public List<PropertyMap> properties = new List<PropertyMap>();
        public List<KeywordMap> keywords = new List<KeywordMap>();
    }

    [FilePath("ProjectSettings/WebShaderBridge.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class BridgeSettings : ScriptableSingleton<BridgeSettings>
    {
        public List<FallbackRule> fallbacks = new List<FallbackRule>();
        public List<Object> dynamicRoots = new List<Object>();
        [Tooltip("Compute assets for which the project's Web code already provides a CPU or raster path.")]
        public List<ComputeShader> guardedCompute = new List<ComputeShader>();

        public void SaveRules() => Save(true);
    }
}
