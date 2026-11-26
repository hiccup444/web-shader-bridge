using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal struct GraphCamera
    {
        internal string name, id;
        internal static GraphCamera Default => new GraphCamera { name = "the default Web camera", id = "default", renderer = -1, color = 2, depth = 2 };
        internal int renderer, color, depth;
        internal bool overlay;
    }

    internal sealed class GraphIssue
    {
        internal Shader graph;
        internal Material material;
        internal RenderPipelineAsset pipeline;
        internal string camera;
        internal int renderer;
        internal string texture, message;
        internal bool blocking;
        internal UrpFinding setting;
    }

    internal sealed class GraphResources
    {
        internal const string Color = "_CameraOpaqueTexture", Depth = "_CameraDepthTexture";
        readonly RenderPipelineAsset[] pipelines;
        readonly Dictionary<Shader, List<Node>> graphs = new Dictionary<Shader, List<Node>>();
        const string Prefix = "UnityEditor.ShaderGraph.";

        [Serializable]
        sealed class Node
        {
#pragma warning disable 0649
            public string m_Type, m_Name, m_FunctionName, m_FunctionSource;
#pragma warning restore 0649
            [NonSerialized] public string path;
        }

        public GraphResources(RenderPipelineAsset[] assets) { pipelines = assets; }

        List<Node> Nodes(Shader shader)
        {
            if (graphs.TryGetValue(shader, out var nodes)) return nodes;
            graphs[shader] = nodes = new List<Node>();
            string path = AssetDatabase.GetAssetPath(shader);
            if (!path.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase)) return nodes;
            foreach (string graph in AssetDatabase.GetDependencies(path, true).Append(path).Distinct().Where(p =>
                p.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".shadersubgraph", StringComparison.OrdinalIgnoreCase)))
            {
                string text = File.ReadAllText(ShaderSource.Physical(graph));
                // Shader Graph writes one JSON object per record, separated by a blank line.
                foreach (string record in Regex.Split(text, @"(?m)(?<=^\})\r?\n\s*(?=^\{)"))
                {
                    if (!record.Contains(Prefix + "SceneColorNode") && !record.Contains(Prefix + "SceneDepth") &&
                        !record.Contains(Prefix + "CustomFunctionNode")) continue;
                    var node = JsonUtility.FromJson<Node>(record);
                    if (node == null || string.IsNullOrEmpty(node.m_Type)) continue;
                    node.path = graph;
                    nodes.Add(node);
                }
            }
            return nodes;
        }

        internal static string ImportError(Shader shader)
        {
            string path = AssetDatabase.GetAssetPath(shader);
            if (!path.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase)) return null;
            var log = AssetImporter.GetImportLog(path);
            var messages = log?.logEntries?.Where(e => (e.flags & ImportLogFlags.Error) != 0 ||
                e.message.IndexOf("error(s), the first is", StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(e => e.message.Trim()).Distinct().ToArray();
            if (messages?.Length > 0) return path + " could not generate its shader. " + string.Join("\n", messages) +
                "\nOpen the graph, restore the named subgraph or Custom Function file, then save and prepare again.";
            var data = ShaderUtil.GetShaderData(shader);
            if (data.SerializedSubshaderCount != 1) return null;
            var sub = data.GetSerializedSubshader(0);
            if (sub.PassCount != 1) return null;
            string program = Regex.Replace(sub.GetPass(0).SourceCode ?? "", @"\s+", "");
            return program.Contains("UnityObjectToClipPos(v.vertex)") && program.Contains("returnfixed4(1,0,1,1);") ?
                path + " imported as Shader Graph's magenta error shader. Open the graph and fix its validation errors." : null;
        }

        internal string CompilerHint(Shader graph, string diagnostic)
        {
            var functions = Nodes(graph).Where(n => n.m_Type == Prefix + "CustomFunctionNode" && !string.IsNullOrEmpty(n.m_FunctionName)).ToList();
            var matches = functions.Where(n => {
                string path = string.IsNullOrEmpty(n.m_FunctionSource) ? "" : AssetDatabase.GUIDToAssetPath(n.m_FunctionSource);
                return diagnostic.IndexOf(n.m_FunctionName, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.Length != 0 && diagnostic.IndexOf(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase) >= 0;
            }).ToList();
            return matches.Count == 0 ? "" : "\nCheck Custom Function " + string.Join(", ", matches.Select(n => n.m_FunctionName + " in " + n.path).Distinct()) + ".";
        }

        // The standalone source report lists potential reads. Only a compiled binding can block a build.
        internal void Inspect(Shader graph, List<string> notes)
        {
            if (!graph) return;
            var nodes = Nodes(graph);
            foreach (string texture in new[] { Color, Depth })
            {
                var node = nodes.FirstOrDefault(n => texture == Color ? n.m_Type == Prefix + "SceneColorNode" : n.m_Type.StartsWith(Prefix + "SceneDepth", StringComparison.Ordinal));
                if (node == null) continue;
                foreach (var pipeline in pipelines.Where(p => p))
                {
                    using var data = new SerializedObject(pipeline);
                    if (data.FindProperty(Field(texture))?.boolValue == false)
                    {
                        string message = node.path + " contains a " + node.m_Name + " node. " + Label(texture) + " is off on " + pipeline.name + ".";
                        if (!notes.Contains(message)) notes.Add(message);
                    }
                }
            }
        }

        static bool RequestsTexture(UnityEngine.Object renderer, string texture)
        {
            using var settings = new SerializedObject(renderer);
            var features = settings.FindProperty("m_RendererFeatures");
            for (int i = 0; features != null && i < features.arraySize; i++)
            {
                var feature = features.GetArrayElementAtIndex(i).objectReferenceValue;
                if (!feature || feature.GetType().Name != "FullScreenPassRendererFeature") continue;
                using var data = new SerializedObject(feature);
                if (data.FindProperty("m_Active")?.boolValue != true || !(data.FindProperty("passMaterial")?.objectReferenceValue is Material material)) continue;
                int index = data.FindProperty("passIndex")?.intValue ?? -1;
                if (index >= 0 && index < material.passCount && ((data.FindProperty("requirements")?.intValue ?? 0) & (texture == Color ? 4 : 1)) != 0) return true;
            }
            return false;
        }

        static string Label(string texture) => texture == Color ? "Opaque Texture" : "Depth Texture";
        static string Field(string texture) => texture == Color ? "m_RequireOpaqueTexture" : "m_RequireDepthTexture";

        internal static int QueueIndex(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return (int)RenderQueue.Geometry;
            int sign = tag.IndexOfAny(new[] { '+', '-' });
            string name = sign < 0 ? tag : tag.Substring(0, sign);
            if (!Enum.TryParse(name.Trim(), true, out RenderQueue queue)) return -1;
            int offset = 0;
            if (sign >= 0 && !int.TryParse(tag.Substring(sign).Replace(" ", ""), out offset)) return -1;
            long index = (long)queue + offset;
            return index >= 0 && index <= 5000 ? (int)index : -1;
        }

        internal IEnumerable<GraphIssue> Check(Shader graph, IEnumerable<string> textures, IEnumerable<GraphCamera> cameras, Material consumer = null, int meshQueue = -1, Func<RenderPipelineAsset, GraphCamera, string, int?> sampledQueue = null)
        {
            var nodes = Nodes(graph);
            foreach (string texture in textures.Distinct())
            {
                string nodeName = texture == Color ? "Scene Color" : "Scene Depth";
                var node = nodes.FirstOrDefault(n => texture == Color ? n.m_Type == Prefix + "SceneColorNode" : n.m_Type.StartsWith(Prefix + "SceneDepth", StringComparison.Ordinal));
                string location = node == null ? graph.name + " reads " + texture : node.path + " uses " + nodeName;
                foreach (var pipeline in pipelines.Where(p => p))
                {
                    using var data = new SerializedObject(pipeline);
                    bool enabled = data.FindProperty(Field(texture))?.boolValue == true;
                    foreach (var cam in (cameras ?? Enumerable.Empty<GraphCamera>()).DefaultIfEmpty(GraphCamera.Default))
                    {
                        int? drawQueue = sampledQueue == null ? meshQueue : sampledQueue(pipeline, cam, texture);
                        if (!drawQueue.HasValue) continue;
                        if (BridgeSettings.instance.graphTextureProviders.Any(p => p != null && p.graph == graph && p.texture == texture &&
                            p.pipeline == pipeline && p.material == consumer && p.camera == cam.id && p.renderer == cam.renderer)) continue;
                        int option = texture == Color ? cam.color : cam.depth;
                        var slots = data.FindProperty("m_RendererDataList");
                        int index = cam.renderer;
                        if (slots == null || index < 0 || index >= slots.arraySize || !slots.GetArrayElementAtIndex(index).objectReferenceValue)
                            index = data.FindProperty("m_DefaultRendererIndex")?.intValue ?? 0;
                        var rendererData = slots != null && index >= 0 && index < slots.arraySize ? slots.GetArrayElementAtIndex(index).objectReferenceValue : null;
                        bool unusual = cam.overlay || !rendererData || rendererData.GetType().Name != "UniversalRendererData";
                        bool tooEarly = texture == Color && drawQueue >= 0 && drawQueue <= (int)RenderQueue.GeometryLast;
                        bool requested = !unusual && RequestsTexture(rendererData, texture);
                        bool supplied = option == 1 || option == 2 && enabled || requested;
                        bool lateDepth = false;
                        if (!unusual && texture == Depth && drawQueue >= 0 && supplied)
                        {
                            using var renderer = new SerializedObject(rendererData);
                            int mode = renderer.FindProperty("m_CopyDepthMode")?.intValue ?? -1;
                            lateDepth = mode != 2 && (drawQueue <= (int)RenderQueue.GeometryLast || mode == 1);
                        }
                        if (!unusual && !tooEarly && !lateDepth && supplied) continue;
                        bool overrideOff = option == 0;
                        string cause = cam.overlay ? cam.name + " is an overlay. Check when its base camera supplies the texture" :
                            unusual ? cam.name + " uses a renderer with a separate texture path. Check its copy pass" :
                            lateDepth ? "The depth copy can run after this material. Verify that an earlier pass supplies depth or choose a depth prepass" :
                            tooEarly ? "This opaque draw runs before the standard scene color copy. Render it after opaques" :
                            overrideOff ? cam.name + " disables " + Label(texture) : pipeline.name + " leaves " + Label(texture) + " off for " + cam.name;
                        yield return new GraphIssue
                        {
                            graph = graph, material = consumer, pipeline = pipeline, camera = cam.id, renderer = cam.renderer, texture = texture,
                            blocking = !unusual && !lateDepth,
                            message = location + ". " + cause + ". " + (unusual || tooEarly || lateDepth ? "" : overrideOff ? "Set the camera override to On or Use Pipeline Settings." :
                                "Enable the texture for Web.") +
                                " If a renderer feature or script supplies it before the draw, confirm that provider.",
                            setting = lateDepth ? new UrpFinding { pipeline = pipeline, asset = rendererData, renderer = index, field = "m_CopyDepthMode", value = 2,
                                title = "Scene Depth needs an earlier depth texture", action = "Use a depth prepass", reason = location + "." } :
                                overrideOff || unusual || tooEarly ? null : new UrpFinding { pipeline = pipeline, asset = pipeline, field = Field(texture), title = nodeName + " needs " + Label(texture),
                                reason = location + ".", action = "Enable " + Label(texture), value = 1 }
                        };
                    }
                }
            }
        }
    }
}
