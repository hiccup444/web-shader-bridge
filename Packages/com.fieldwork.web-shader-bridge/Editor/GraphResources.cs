using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed class GraphResources
    {
        readonly HashSet<Shader> checkedShaders = new HashSet<Shader>();
        readonly string opaque, depth;
        public GraphResources(RenderPipelineAsset[] pipelines)
        {
            string Disabled(string field) => string.Join(", ", pipelines.Where(p => p).Where(p =>
            {
                var property = new SerializedObject(p).FindProperty(field);
                return property != null && !property.boolValue;
            }).Select(p => p.name).Distinct().OrderBy(n => n, StringComparer.Ordinal));
            opaque = Disabled("m_RequireOpaqueTexture");
            depth = Disabled("m_RequireDepthTexture");
        }

        internal void Inspect(Shader shader, List<string> notes)
        {
            if (!shader || (opaque.Length == 0 && depth.Length == 0) || !checkedShaders.Add(shader)) return;
            string path = AssetDatabase.GetAssetPath(shader);
            if (!path.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase)) return;
            bool colorNode = false, depthNode = false;
            foreach (string graph in AssetDatabase.GetDependencies(path, true).Append(path).Distinct().Where(p =>
                p.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".shadersubgraph", StringComparison.OrdinalIgnoreCase)))
            {
                string source = File.ReadAllText(ShaderSource.Physical(graph));
                colorNode |= source.Contains("\"UnityEditor.ShaderGraph.SceneColorNode\"");
                depthNode |= source.Contains("\"UnityEditor.ShaderGraph.SceneDepthNode\"") ||
                    source.Contains("\"UnityEditor.ShaderGraph.SceneDepthDifferenceNode\"");
            }
            if (colorNode && opaque.Length != 0) notes.Add(path + " contains a Scene Color node. Opaque Texture is off by default on " +
                opaque + ". Enable it on the Web pipeline asset or supply the color texture on the camera that draws this material.");
            if (depthNode && depth.Length != 0) notes.Add(path + " contains a Scene Depth node. Depth Texture is off by default on " +
                depth + ". Enable it on the Web pipeline asset or supply the depth texture on the camera that draws this material.");
        }
    }
}
