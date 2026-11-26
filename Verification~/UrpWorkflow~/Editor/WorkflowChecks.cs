using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class WorkflowChecks
    {
        public static void GraphSamples()
        {
            const string folder = "Assets/Samples/Shader Graph/17.0.4";
            var paths = Directory.GetFiles(folder, "*.shadergraph", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray();
            if (paths.Length != 58) throw new Exception("Import Feature Examples and Production Ready Shaders from Shader Graph 17.0.4.");
            using var file = File.CreateText("graph-samples.tsv");
            file.WriteLine("graph\tmesh\tindexed_pass_0\tgraph_inputs\tdiagnostic");
            int missing = 0, ready = 0;
            foreach (string path in paths)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (!shader) throw new Exception("Could not import " + path);
                var mesh = Audit.PreviewAsset(shader);
                var indexed = mesh.errors.Count == 0 ? null : Audit.PreviewAsset(shader, 0);
                string errors = string.Join(" / ", mesh.errors).Replace("\r", "").Replace("\n", " ").Replace("\t", " ");
                var both = mesh.graphIssues.Concat(indexed?.graphIssues ?? new List<GraphIssue>()).Select(g => g.texture).Distinct().ToArray();
                if (both.Length != 0) missing++;
                if (mesh.errors.Count == 0) ready++;
                file.WriteLine(path.Substring(folder.Length + 1) + "\t" + (mesh.errors.Count == 0 ? "ready" : "review") + "\t" +
                    (indexed == null ? "unneeded" : indexed.errors.Count == 0 ? "ready" : "review") + "\t" + string.Join(",", both) + "\t" + errors);
                file.Flush();
            }
            if (ready == 0 || missing == 0) throw new Exception("Expected both ready materials and compiled camera texture dependencies. Ready=" + ready + " missing=" + missing);
            Debug.Log("GRAPH_SAMPLES PASS " + paths.Length + " mesh-ready=" + ready + " with-camera-inputs=" + missing);
        }

        public static void GraphRepairs()
        {
            const string root = "Assets/Samples/Shader Graph/17.0.4";
            string Find(string name) => Directory.GetFiles(root, name, SearchOption.AllDirectories).Single().Replace('\\', '/');
            var graph = AssetDatabase.LoadAssetAtPath<Shader>(Find("PostProcessEdgeDetection.shadergraph"));
            var pipelines = Inventory.WebPipelines();
            var original = pipelines.Select(p => new SerializedObject(p).FindProperty("m_RequireDepthTexture").boolValue).ToArray();
            void SetDepth(int index, bool value)
            {
                using var data = new SerializedObject(pipelines[index]);
                data.FindProperty("m_RequireDepthTexture").boolValue = value;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            try
            {
                for (int i = 0; i < pipelines.Length; i++) SetDepth(i, false);
                var before = Audit.PreviewAsset(graph, 0);
                if (!before.graphIssues.Any(i => i.blocking && i.texture == GraphResources.Depth)) throw new Exception("Missing depth was accepted.");
                for (int i = 0; i < pipelines.Length; i++) SetDepth(i, true);
                var after = Audit.PreviewAsset(graph, 0);
                if (after.errors.Count != 0) throw new Exception(after.Text);
            }
            finally { for (int i = 0; i < pipelines.Length; i++) SetDepth(i, original[i]); }

            string function = Directory.GetFiles("Assets", "PseudoSubsurface.hlsl", SearchOption.AllDirectories).Single().Replace('\\', '/');
            string fern = Find("Fern.shadergraph");
            var contents = File.ReadAllBytes(function);
            try
            {
                File.WriteAllText(function, "#if defined(SHADER_API_GLES3)\n#error GRAPH_FUNCTION_CHECK\n#endif\n" + File.ReadAllText(function));
                AssetDatabase.ImportAsset(function, ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.ImportAsset(fern, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var broken = Audit.PreviewAsset(AssetDatabase.LoadAssetAtPath<Shader>(fern));
                if (!broken.Text.Contains("GRAPH_FUNCTION_CHECK") || !broken.Text.Contains("Custom Function PseudoSubsurface"))
                    throw new Exception("Expected the compiler error and its Custom Function node.\n" + broken.Text);
                File.WriteAllText("custom-function.txt", broken.Text);
            }
            finally
            {
                File.WriteAllBytes(function, contents);
                AssetDatabase.ImportAsset(function, ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.ImportAsset(fern, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }
            Debug.Log("GRAPH_REPAIRS PASS depth texture and Custom Function");
        }

        public static void QualityFix()
        {
            var source = GraphicsSettings.defaultRenderPipeline;
            int[] desktop = QualitySettings.GetActiveQualityLevelsForPlatform("Standalone");
            var desktopAssets = desktop.Select(i => QualitySettings.GetRenderPipelineAssetAt(i)).ToArray();
            var names = QualitySettings.names;
            int level = UrpSettings.Levels(source).First();
            var finding = new UrpFinding { pipeline = source, asset = source, field = "m_RequireOpaqueTexture", title = "Opaque Texture", value = 1 };
            using var before = new SerializedObject(source);
            if (before.FindProperty(finding.field).boolValue) throw new Exception("Expected a fresh pipeline with Opaque Texture off.");
            UrpSettings.Apply(finding, level);
            var web = Inventory.WebLevels();
            int clone = web.Single(i => i >= names.Length);
            if (web.Contains(level) || !desktop.SequenceEqual(QualitySettings.GetActiveQualityLevelsForPlatform("Standalone")) ||
                !desktopAssets.SequenceEqual(desktop.Select(i => QualitySettings.GetRenderPipelineAssetAt(i))) ||
                !names.SequenceEqual(QualitySettings.names.Take(names.Length))) throw new Exception("Quality assignments changed outside the selected Web level.");
            var copy = QualitySettings.GetRenderPipelineAssetAt(clone);
            using var after = new SerializedObject(copy);
            before.Update();
            if (copy == source || !after.FindProperty(finding.field).boolValue || before.FindProperty(finding.field).boolValue)
                throw new Exception("Expected Opaque Texture only on the new Web copy.");
            UnityEngine.Object Renderer(RenderPipelineAsset asset)
            {
                using var data = new SerializedObject(asset);
                return data.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue;
            }
            var sourceRenderer = Renderer(copy);
            string path = AssetDatabase.GetAssetPath(sourceRenderer);
            byte[] originalRenderer = File.ReadAllBytes(path);
            var prepass = new UrpFinding { pipeline = copy, asset = sourceRenderer, renderer = 0, field = "m_CopyDepthMode", value = 2 };
            UrpSettings.Apply(prepass, clone);
            var final = QualitySettings.GetRenderPipelineAssetAt(clone);
            var changed = Renderer(final);
            using var rendererData = new SerializedObject(changed);
            if (changed == sourceRenderer || rendererData.FindProperty("m_CopyDepthMode").intValue != 2 ||
                !originalRenderer.SequenceEqual(File.ReadAllBytes(path)) || !desktop.SequenceEqual(QualitySettings.GetActiveQualityLevelsForPlatform("Standalone")))
                throw new Exception("The renderer repair was not isolated to the Web quality.");
            Debug.Log("WEB_QUALITY PASS " + names[level] + " -> " + QualitySettings.names[clone] + "; desktop assignments and source preserved");
        }
    }
}
