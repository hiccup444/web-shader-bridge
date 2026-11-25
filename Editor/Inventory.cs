using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed class Inventory
    {
        internal readonly Dictionary<string, List<string>> paths = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        internal readonly List<string> warnings = new List<string>();
        internal readonly List<string> errors = new List<string>();
        internal readonly HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
        internal bool urp;

        internal static string[] Scenes()
        {
            var profile = BuildProfile.GetActiveBuildProfile();
            var scenes = profile ? profile.GetScenesForBuild() : EditorBuildSettings.scenes;
            return scenes.Where(x => x.enabled).Select(x => x.path).ToArray();
        }

        internal static RenderPipelineAsset[] WebPipelines()
        {
            var pipelines = QualitySettings.GetActiveQualityLevelsForPlatform("WebGL")
                .Select(q => QualitySettings.GetRenderPipelineAssetAt(q) ?? GraphicsSettings.defaultRenderPipeline)
                .Distinct().ToArray();
            return pipelines.Length > 0 ? pipelines : new[] {GraphicsSettings.defaultRenderPipeline};
        }

        internal static Inventory Collect(string[] scenes, bool includeLoosePrefabs, bool interactive = false)
        {
            var result = new Inventory();
            var pipelines = WebPipelines().Select(p => p ? p.GetType().FullName : "Built-in").Distinct().ToArray();
            if (pipelines.Length != 1 || (pipelines[0] != "Built-in" &&
                pipelines[0] != "UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset"))
                result.errors.Add("Web quality levels use " + string.Join(", ", pipelines) +
                    ". Select Built-in or URP in Graphics and every enabled Web quality level, then migrate affected materials.");
            result.urp = pipelines[0].EndsWith(".UniversalRenderPipelineAsset");
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                result.errors.Add("Install Web Build Support for this editor in Unity Hub.");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                result.errors.Add("Switch the active build profile to Web before scanning.");
            if (!PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.WebGL) &&
                !PlayerSettings.GetGraphicsAPIs(BuildTarget.WebGL).SequenceEqual(new[] { GraphicsDeviceType.OpenGLES3 }))
                result.errors.Add("Select OpenGLES3 as the only Web graphics API for this WebGL 2 audit.");

            if (PackageInfo.GetAllRegisteredPackages().Any(p => p.name == "com.unity.addressables"))
                result.warnings.Add("Addressables detected. Catalogs, groups, content updates and remote bundles build separately. " +
                    "Provide Web materials in the Web groups and build/test their content. Register local player dependencies under Dynamic Roots.");
            var roots = new SortedDictionary<string, bool>(StringComparer.Ordinal);
            foreach (string scene in scenes) roots[scene] = true;
            foreach (var root in BridgeSettings.instance.dynamicRoots)
            {
                if (!root) { result.errors.Add("Replace or remove the missing Dynamic Roots entry."); continue; }
                string path = AssetDatabase.GetAssetPath(root);
                if (AssetDatabase.IsValidFolder(path)) result.errors.Add("Register a concrete asset instead of the folder " + path);
                else roots[path] = true;
            }
            foreach (string path in AssetDatabase.GetAllAssetPaths())
            {
                if ((!path.StartsWith("Assets/") && !path.StartsWith("Packages/")) || path == Recipe.PathName ||
                    AssetDatabase.IsValidFolder(path) || path.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/Editor Default Resources/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.StartsWith("Assets/StreamingAssets/", StringComparison.OrdinalIgnoreCase)) continue;
                if (path.IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) >= 0) roots[path] = true;
                else if (includeLoosePrefabs && path.StartsWith("Assets/") && path.EndsWith(".prefab") && !roots.ContainsKey(path))
                    roots[path] = false;
            }
            int index = 0;
            foreach (var root in roots)
            {
                if (interactive && EditorUtility.DisplayCancelableProgressBar("Finding build dependencies", root.Key,
                    (float)index / roots.Count)) throw new OperationCanceledException();
                index++;
                if (!AssetDatabase.LoadMainAssetAtPath(root.Key)) { result.errors.Add("Missing build root " + root.Key); continue; }
                foreach (string path in AssetDatabase.GetDependencies(root.Key, true))
                {
                    if (!result.paths.TryGetValue(path, out var owners)) result.paths[path] = owners = new List<string>();
                    owners.Add(root.Key);
                    if (root.Value) result.used.Add(path);
                }
            }
            return result;
        }
    }
}
