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

    internal readonly struct GraphDraw
    {
        // URP render events are serialized integers, including in projects without a URP assembly reference.
        internal const int BeforePrepass = 150, AfterPrepass = 200, AfterOpaques = 300, BeforeSkybox = 350, AfterSkybox = 400,
            BeforeTransparents = 450, AfterTransparents = 500, BeforePost = 550;
        internal readonly int queue, renderEvent;
        internal readonly bool projector;
        internal GraphDraw(int queue, int renderEvent = -1, bool projector = false)
        {
            this.queue = queue;
            this.renderEvent = renderEvent;
            this.projector = projector;
        }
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

        readonly Dictionary<Type, (bool? compatibility, bool ssao, bool noise)> globalSettings =
            new Dictionary<Type, (bool?, bool, bool)>();

        (bool? compatibility, bool ssao, bool noise) GlobalSettings(RenderPipelineAsset pipeline)
        {
            var type = pipeline.pipelineType;
            if (type == null) return default;
            if (globalSettings.TryGetValue(type, out var found)) return found;
            var global = GraphicsSettings.GetSettingsForRenderPipeline(type);
            if (!global) return default;
            using var data = new SerializedObject(global);
            var list = data.FindProperty("m_Settings.m_SettingsList.m_List");
            for (int i = 0; list != null && i < list.arraySize; i++)
            {
                var entry = list.GetArrayElementAtIndex(i);
                switch (entry.managedReferenceValue?.GetType().FullName)
                {
                    case "UnityEngine.Rendering.Universal.RenderGraphSettings":
                        found.compatibility = entry.FindPropertyRelative("m_EnableRenderCompatibilityMode")?.boolValue;
                        break;
                    case "UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusionPersistentResources":
                        found.ssao = entry.FindPropertyRelative("m_Shader")?.objectReferenceValue is Shader;
                        break;
                    case "UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusionDynamicResources":
                        var textures = entry.FindPropertyRelative("m_BlueNoise256Textures");
                        found.noise = textures != null && textures.arraySize > 0 && Enumerable.Range(0, textures.arraySize)
                            .All(n => textures.GetArrayElementAtIndex(n).objectReferenceValue is Texture2D);
                        break;
                }
            }
            return globalSettings[type] = found;
        }

        bool RequestsTexture(RenderPipelineAsset pipeline, UnityEngine.Object renderer, string texture, out int firstDepth)
        {
            firstDepth = int.MaxValue;
            bool requested = false;
            using var settings = new SerializedObject(renderer);
            var features = settings.FindProperty("m_RendererFeatures");
            for (int i = 0; features != null && i < features.arraySize; i++)
            {
                var feature = features.GetArrayElementAtIndex(i).objectReferenceValue;
                if (!feature) continue;
                using var data = new SerializedObject(feature);
                if (data.FindProperty("m_Active")?.boolValue != true) continue;
                switch (feature.GetType().FullName)
                {
                    case "UnityEngine.Rendering.Universal.DecalRendererFeature":
                        if (texture == Depth && UrpSettings.DecalBlend(data) != null) firstDepth = Math.Min(firstDepth, GraphDraw.AfterSkybox);
                        break;
                    case "UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion":
                        if (texture != Depth || !(data.FindProperty("m_Settings.Intensity")?.floatValue > 0) ||
                            !(data.FindProperty("m_Settings.Radius")?.floatValue > 0) || !(data.FindProperty("m_Settings.Falloff")?.floatValue > 0)) break;
                        var global = GlobalSettings(pipeline);
                        if (global.ssao && (global.noise || data.FindProperty("m_Settings.AOMethod")?.intValue == 1))
                            firstDepth = Math.Min(firstDepth, data.FindProperty("m_Settings.AfterOpaque")?.boolValue == true ? GraphDraw.BeforeTransparents : GraphDraw.AfterPrepass + 1);
                        break;
                    case "UnityEngine.Rendering.Universal.FullScreenPassRendererFeature":
                        if (!(data.FindProperty("passMaterial")?.objectReferenceValue is Material material)) break;
                        int index = data.FindProperty("passIndex")?.intValue ?? -1;
                        if (index < 0 || index >= material.passCount || ((data.FindProperty("requirements")?.intValue ?? 0) & (texture == Color ? 4 : 1)) == 0) break;
                        requested = true;
                        if (texture == Depth) firstDepth = Math.Min(firstDepth, data.FindProperty("injectionPoint")?.intValue ?? int.MaxValue);
                        break;
                }
            }
            return requested || firstDepth != int.MaxValue;
        }

        static int LastDrawBeforeDepth(int mode, int firstRequest, bool cameraRequestsDepth, bool compatibility)
        {
            if (firstRequest < GraphDraw.AfterOpaques || mode == 2 && cameraRequestsDepth) return GraphDraw.BeforePrepass;
            if (compatibility)
            {
                if (firstRequest != int.MaxValue) return Math.Min(GraphDraw.AfterTransparents, firstRequest - 1);
                return mode == 0 ? GraphDraw.AfterOpaques : GraphDraw.AfterTransparents;
            }
            if (mode == 0 || firstRequest < GraphDraw.AfterTransparents)
                return firstRequest < GraphDraw.AfterSkybox ? Math.Min(firstRequest - 1, GraphDraw.BeforeSkybox - 1) : GraphDraw.AfterSkybox - 1;
            return Math.Min(firstRequest - 1, GraphDraw.BeforePost - 1);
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

        internal IEnumerable<GraphIssue> Check(Shader graph, IEnumerable<string> textures, IEnumerable<GraphCamera> cameras, Material consumer = null, int meshQueue = -1, Func<RenderPipelineAsset, GraphCamera, string, IEnumerable<GraphDraw>> sampledDraws = null, Shader fallbackGraph = null)
        {
            var source = fallbackGraph ? fallbackGraph : graph;
            var nodes = Nodes(source);
            foreach (string texture in textures.Distinct())
            {
                string nodeName = texture == Color ? "Scene Color" : "Scene Depth";
                var node = nodes.FirstOrDefault(n => texture == Color ? n.m_Type == Prefix + "SceneColorNode" : n.m_Type.StartsWith(Prefix + "SceneDepth", StringComparison.Ordinal));
                string location = node == null ? source.name + " reads " + texture : node.path + " uses " + nodeName;
                if (fallbackGraph) location = graph.name + " uses fallback " + fallbackGraph.name + ". " + location;
                foreach (var pipeline in pipelines.Where(p => p))
                {
                    using var data = new SerializedObject(pipeline);
                    bool enabled = data.FindProperty(Field(texture))?.boolValue == true;
                    foreach (var cam in (cameras ?? Enumerable.Empty<GraphCamera>()).DefaultIfEmpty(GraphCamera.Default))
                    {
                        var draws = sampledDraws == null ? new[] { new GraphDraw(meshQueue) } : sampledDraws(pipeline, cam, texture).ToArray();
                        if (draws.Length == 0) continue;
                        if (BridgeSettings.instance.graphTextureProviders.Any(p => p != null && p.graph == graph && p.texture == texture &&
                            p.pipeline == pipeline && p.material == consumer && p.camera == cam.id && p.renderer == cam.renderer)) continue;
                        int option = texture == Color ? cam.color : cam.depth;
                        var rendererData = Inventory.RendererData(data, cam.renderer, out int index);
                        bool unusual = cam.overlay || !rendererData || rendererData.GetType().Name != "UniversalRendererData";
                        bool projectorColor = texture == Color && draws.Any(d => d.projector);
                        var compatibility = GlobalSettings(pipeline).compatibility;
                        bool earlyFeature = texture == Color && draws.Any(d => d.renderEvent >= 0 && (d.renderEvent <= GraphDraw.AfterSkybox ||
                            compatibility == false && d.renderEvent < GraphDraw.BeforeTransparents));
                        bool tooEarly = texture == Color && (earlyFeature || draws.Any(d => d.queue >= 0 && d.queue <= (int)RenderQueue.GeometryLast));
                        bool betweenEvents = !compatibility.HasValue && texture == Color && draws.Any(d => d.renderEvent > GraphDraw.AfterSkybox && d.renderEvent < GraphDraw.BeforeTransparents);
                        int firstDepth = int.MaxValue;
                        bool requested = !unusual && RequestsTexture(pipeline, rendererData, texture, out firstDepth);
                        bool supplied = option == 1 || option == 2 && enabled || requested;
                        bool lateDepth = false, canPrepass = false;
                        if (!unusual && texture == Depth && supplied)
                        {
                            using var renderer = new SerializedObject(rendererData);
                            int mode = renderer.FindProperty("m_CopyDepthMode")?.intValue ?? -1;
                            int last = LastDrawBeforeDepth(mode, firstDepth, option == 1 || option == 2 && enabled, compatibility == true);
                            canPrepass = mode != 2;
                            lateDepth = draws.Any(d => d.renderEvent >= 0 && d.renderEvent <= last ||
                                d.queue >= 0 && (d.queue <= (int)RenderQueue.GeometryLast ? last >= GraphDraw.AfterOpaques : last >= GraphDraw.AfterTransparents));
                        }
                        if (!unusual && !tooEarly && !lateDepth && !betweenEvents && supplied) continue;
                        bool overrideOff = option == 0;
                        string cause = cam.overlay ? cam.name + " is an overlay. Check when its base camera supplies the texture" :
                            unusual ? cam.name + " uses a renderer with a separate texture path. Check its copy pass" :
                            lateDepth ? (canPrepass ? "The depth copy can run after this material. Verify that an earlier pass supplies depth or choose a depth prepass" :
                                "This draw can run before current-frame depth is available. Request depth on the camera or move the feature later") :
                            projectorColor ? "Screen Space decals draw before URP copies scene color. Use a decal that does not sample Scene Color or supply an earlier copy" :
                            earlyFeature ? "The renderer feature draws before URP copies scene color. Move it to Before Rendering Transparents or later" :
                            betweenEvents && supplied ? "This custom render event falls between skybox and transparent draws. Check the color copy in the active render path" :
                            tooEarly ? "This opaque draw runs before the standard scene color copy. Render it after opaques" :
                            overrideOff ? cam.name + " disables " + Label(texture) : pipeline.name + " leaves " + Label(texture) + " off for " + cam.name;
                        yield return new GraphIssue
                        {
                            graph = graph, material = consumer, pipeline = pipeline, camera = cam.id, renderer = cam.renderer, texture = texture,
                            blocking = !unusual && !lateDepth && (tooEarly || !betweenEvents || !supplied),
                            message = location + ". " + cause + ". " + (unusual || tooEarly || lateDepth || betweenEvents && supplied ? "" : overrideOff ? "Set the camera override to On or Use Pipeline Settings." :
                                "Enable the texture for Web.") +
                                " If a renderer feature or script supplies it before the draw, confirm that provider.",
                            setting = lateDepth && canPrepass ? new UrpFinding { pipeline = pipeline, asset = rendererData, renderer = index, field = "m_CopyDepthMode", value = 2,
                                title = "Scene Depth needs an earlier depth texture", action = "Use a depth prepass", reason = location + "." } :
                                overrideOff || unusual || tooEarly || lateDepth || betweenEvents && supplied ? null : new UrpFinding { pipeline = pipeline, asset = pipeline, field = Field(texture), title = nodeName + " needs " + Label(texture),
                                reason = location + ".", action = "Enable " + Label(texture), value = 1 }
                        };
                    }
                }
            }
        }
    }
}
