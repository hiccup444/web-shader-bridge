using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.SceneManagement;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed class Inventory
    {
        internal readonly Dictionary<string, List<string>> paths = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        internal readonly List<string> warnings = new List<string>();
        internal readonly List<string> errors = new List<string>();
        internal readonly HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
        internal readonly Dictionary<Material, HashSet<GraphCamera>> graphCameras = new Dictionary<Material, HashSet<GraphCamera>>();
        internal readonly HashSet<Material> normalDraws = new HashSet<Material>();
        internal readonly Dictionary<Material, HashSet<GraphCamera>> projectors = new Dictionary<Material, HashSet<GraphCamera>>();
        internal readonly HashSet<Material> particles = new HashSet<Material>();
        internal readonly Dictionary<Material, HashSet<int>> featurePasses = new Dictionary<Material, HashSet<int>>();
        internal readonly Dictionary<Shader, HashSet<int>> shaderPasses = new Dictionary<Shader, HashSet<int>>();
        internal readonly HashSet<GraphCamera> sceneCameras = new HashSet<GraphCamera>();
        internal readonly Dictionary<(RenderPipelineAsset pipeline, Object renderer, Object target), HashSet<(int pass, int renderEvent)>> rendererPasses =
            new Dictionary<(RenderPipelineAsset, Object, Object), HashSet<(int, int)>>();
        internal readonly HashSet<Shader> featureShaders = new HashSet<Shader>();
        internal readonly HashSet<string> directShaders = new HashSet<string>(StringComparer.Ordinal);
        internal readonly Dictionary<Material, HashSet<int>> cameraRenderers = new Dictionary<Material, HashSet<int>>();
        readonly HashSet<string> referencedPrefabs = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<ScriptableObject> prefabOwners = new HashSet<ScriptableObject>();
        readonly HashSet<string> wholeAssets = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<Material> materialRoots = new HashSet<Material>();
        readonly HashSet<Material> inheritedOnly = new HashSet<Material>();
        readonly Dictionary<string, Material[]> materialFiles = new Dictionary<string, Material[]>(StringComparer.Ordinal);
        internal bool urp, skinned;

        void Record(string path, string owner, bool inBuild)
        {
            if (!paths.TryGetValue(path, out var owners)) paths[path] = owners = new List<string>();
            if (!owners.Contains(owner)) owners.Add(owner);
            if (inBuild) used.Add(path);
        }

        static bool IsProjectAsset(string path) => path.StartsWith("Assets/", StringComparison.Ordinal) ||
            path.StartsWith("Packages/", StringComparison.Ordinal);

        static IEnumerable<Object> References(Object owner, string skip = null)
        {
            using var data = new SerializedObject(owner);
            var property = data.GetIterator();
            bool descend = true;
            var visited = new HashSet<long>();
            while (property.Next(descend))
            {
                if (property.propertyPath == skip || property.propertyPath == "m_CorrespondingSourceObject" ||
                    property.propertyPath == "m_PrefabInstance" || property.propertyPath == "m_PrefabAsset") { descend = false; continue; }
                descend = property.propertyType == SerializedPropertyType.Generic ||
                    property.propertyType == SerializedPropertyType.ManagedReference && visited.Add(property.managedReferenceId);
                if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue)
                    yield return property.objectReferenceValue;
            }
        }

        internal Material[] MaterialsAt(string path)
        {
            if (!materialFiles.TryGetValue(path, out var materials) || materials.Any(m => !m))
                materialFiles[path] = materials = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().ToArray();
            return materials;
        }

        internal bool IncludesObject(string path, Object asset) => wholeAssets.Contains(path) ||
            !selectedObjects.TryGetValue(path, out var objects) || objects.Contains(asset);

        internal bool IncludesMaterial(string path, Material material) => !inheritedOnly.Contains(material) && IncludesObject(path, material);

        internal bool MaterialUse(string path, Material material, out bool inBuild, out List<string> owners)
        {
            owners = paths[path];
            bool included = IncludesMaterial(path, material);
            inBuild = used.Contains(path) && included;
            if (inBuild || !editorMaterialFiles.Contains(path)) return included;
            return !inheritedOnly.Contains(material) && looseMaterialOwners.TryGetValue(material, out owners);
        }

        HashSet<Object> SelectedObjects(string path)
        {
            if (!selectedObjects.TryGetValue(path, out var objects)) selectedObjects[path] = objects = new HashSet<Object>();
            return objects;
        }

        void SettingMaterial(Material material, string owner, bool normal)
        {
            string path = AssetDatabase.GetAssetPath(material);
            if (!IsProjectAsset(path)) return;
            Record(path, owner, true);
            SelectedObjects(path).Add(material);
            materialRoots.Add(material);
            if (normal) normalDraws.Add(material);
        }

        void CollectMaterials(Object asset, string owner)
        {
            if (asset is Material direct) materialRoots.Add(direct);
            string root = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(root) || !IsProjectAsset(root)) return;
            var dependencies = AssetDatabase.GetDependencies(root, true).ToHashSet();
            if (editorMaterialFiles.Overlaps(dependencies)) dependencies = SelectMaterialObjects(root, dependencies, new[] { asset }, false);
            foreach (string path in dependencies)
            {
                var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                if (type == typeof(Material) || type == typeof(GameObject) || typeof(ScriptableObject).IsAssignableFrom(type) ||
                    path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                {
                    Record(path, owner, true);
                    if (!editorMaterialFiles.Contains(path)) wholeAssets.Add(path);
                    if (type == typeof(GameObject) && path == root) referencedPrefabs.Add(path);
                }
            }
        }

        internal void CollectPipelineMaterials(RenderPipelineAsset pipeline)
        {
            string owner = "Web render pipeline " + AssetDatabase.GetAssetPath(pipeline);
            using var data = new SerializedObject(pipeline);
            var renderers = data.FindProperty("m_RendererDataList");
            var owners = new HashSet<Object> { pipeline };
            if (renderers != null)
                for (int i = 0; i < renderers.arraySize; i++) owners.Add(renderers.GetArrayElementAtIndex(i).objectReferenceValue);
            var visited = new HashSet<(Object, bool)>();
            void Visit(Object asset, string skip = null, bool featureShader = false)
            {
                if (asset is Material material) { SettingMaterial(material, owner, true); return; }
                if (featureShader && asset is Shader shader)
                {
                    string path = AssetDatabase.GetAssetPath(shader);
                    if (!string.IsNullOrEmpty(path))
                    {
                        Record(path, owner, true);
                        featureShaders.Add(shader);
                    }
                    return;
                }
                if (featureShader && owners.Contains(asset)) return;
                if (!(asset is ScriptableObject || asset is GameObject) || !visited.Add((asset, featureShader))) return;
                if (asset is GameObject) { CollectMaterials(asset, owner); return; }
                foreach (var child in References(asset, skip)) Visit(child, featureShader: featureShader);
            }
            Visit(pipeline, "m_RendererDataList");
            if (renderers == null) return;
            for (int i = 0; i < renderers.arraySize; i++)
            {
                var renderer = renderers.GetArrayElementAtIndex(i).objectReferenceValue;
                if (!renderer) continue;
                Visit(renderer, "m_RendererFeatures");
                using var serialized = new SerializedObject(renderer);
                var features = serialized.FindProperty("m_RendererFeatures");
                if (features == null) continue;
                for (int j = 0; j < features.arraySize; j++)
                {
                    var feature = features.GetArrayElementAtIndex(j).objectReferenceValue;
                    if (!feature) continue;
                    using var settings = new SerializedObject(feature);
                    if (settings.FindProperty("m_Active")?.boolValue == false) continue;
                    void RecordPass(Object target, int pass)
                    {
                        var key = (pipeline, renderer, target);
                        if (!rendererPasses.TryGetValue(key, out var set)) rendererPasses[key] = set = new HashSet<(int, int)>();
                        var injection = settings.FindProperty("injectionPoint") ?? settings.FindProperty("settings.Event");
                        set.Add((pass, injection?.intValue ?? -1));
                    }
                    string materialField, passField;
                    switch (feature.GetType().FullName)
                    {
                        case "UnityEngine.Rendering.Universal.FullScreenPassRendererFeature":
                            materialField = "passMaterial"; passField = "passIndex"; break;
                        case "UnityEngine.Rendering.Universal.RenderObjects":
                        case "UnityEngine.Experimental.Rendering.Universal.RenderObjects":
                            var mode = settings.FindProperty("settings.overrideMode")?.intValue;
                            if (mode == 2 && settings.FindProperty("settings.overrideShader")?.objectReferenceValue is Shader shader)
                            {
                                var pass = settings.FindProperty("settings.overrideShaderPassIndex");
                                if (pass == null) continue;
                                if (!shaderPasses.TryGetValue(shader, out var indices)) shaderPasses[shader] = indices = new HashSet<int>();
                                indices.Add(pass.intValue);
                                RecordPass(shader, pass.intValue);
                                Record(AssetDatabase.GetAssetPath(shader), "Render Objects shader override in " + AssetDatabase.GetAssetPath(renderer), true);
                            }
                            if (mode != 1) continue;
                            materialField = "settings.overrideMaterial"; passField = "settings.overrideMaterialPassIndex"; break;
                        default: Visit(feature, featureShader: true); continue;
                    }
                    if (!(settings.FindProperty(materialField)?.objectReferenceValue is Material material)) continue;
                    var index = settings.FindProperty(passField);
                    if (index == null) continue;
                    SettingMaterial(material, owner, false);
                    if (!featurePasses.TryGetValue(material, out var passes)) featurePasses.Add(material, passes = new HashSet<int>());
                    passes.Add(index.intValue);
                    RecordPass(material, index.intValue);
                }
            }
        }

        static bool HasRendererChoices(RenderPipelineAsset pipeline)
        {
            using var data = new SerializedObject(pipeline);
            return data.FindProperty("m_RendererDataList")?.arraySize > 1;
        }

        void CollectPrefabReferences(Object owner)
        {
            if (!owner || owner is ScriptableObject settings && !prefabOwners.Add(settings)) return;
            foreach (var reference in References(owner))
            {
                if (!EditorUtility.IsPersistent(reference)) continue;
                if (reference is GameObject || reference is Component)
                    referencedPrefabs.Add(AssetDatabase.GetAssetPath(reference));
                else if (reference is ScriptableObject asset) CollectPrefabReferences(asset);
            }
        }

        void CollectProjector(MonoBehaviour component, IEnumerable<GraphCamera> cameras)
        {
            if (!component || component.GetType().FullName != "UnityEngine.Rendering.Universal.DecalProjector") return;
            using var data = new SerializedObject(component);
            if (!(data.FindProperty("m_Material")?.objectReferenceValue is Material material)) return;
            if (!projectors.TryGetValue(material, out var draws)) projectors[material] = draws = new HashSet<GraphCamera>();
            if (cameras == null) draws.Add(GraphCamera.Default);
            else draws.UnionWith(cameras);
        }

        void CollectPrefabDraws(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) return;
            foreach (var component in prefab.GetComponentsInChildren<MonoBehaviour>(true))
            {
                CollectPrefabReferences(component);
                CollectProjector(component, null);
            }
            var renderers = prefab.GetComponentsInChildren<Renderer>(true);
            skinned |= renderers.Any(r => r is SkinnedMeshRenderer);
            foreach (var renderer in renderers)
                foreach (var material in renderer.sharedMaterials)
                    if (material)
                    {
                        normalDraws.Add(material);
                        if (renderer.GetType().Name == "ParticleSystemRenderer") particles.Add(material);
                        if (cameraRenderers.TryGetValue(material, out var cameras)) cameras.Add(-1);
                        if (graphCameras.TryGetValue(material, out var inputs)) inputs.Add(GraphCamera.Default);
                    }
        }

        internal readonly List<string> lighting = new List<string>();

        readonly Dictionary<string, string[]> sceneDependencies = new Dictionary<string, string[]>(StringComparer.Ordinal);
        readonly HashSet<string> inspectedScenes = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> editorMaterialFiles = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<Material, List<string>> looseMaterialOwners = new Dictionary<Material, List<string>>();
        readonly Dictionary<string, HashSet<Object>> selectedObjects = new Dictionary<string, HashSet<Object>>(StringComparer.Ordinal);
        readonly Dictionary<string, HashSet<Object>> sceneInputs = new Dictionary<string, HashSet<Object>>(StringComparer.Ordinal);

        IEnumerable<string> DirectDependencies(string path) => sceneDependencies.TryGetValue(path, out var direct)
            ? direct : AssetDatabase.GetDependencies(path, false);

        static bool IsScene(string path) => path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase);

        HashSet<string> BuildDependencies(string root, bool lightingOnly, bool interactive, Dictionary<string, string[]> materialDependencies = null,
            bool inspectScenes = true)
        {
            var reached = new HashSet<string>(StringComparer.Ordinal) { root };
            var pending = new[] { root };
            while (pending.Length != 0)
            {
                var next = new HashSet<string>(StringComparer.Ordinal);
                bool Narrowed(string path) => materialDependencies != null && materialDependencies.ContainsKey(path);
                foreach (string path in pending.Where(Narrowed)) next.UnionWith(materialDependencies[path]);
                foreach (string path in pending.Where(IsScene))
                {
                    if (inspectScenes && inspectedScenes.Add(path)) CollectSceneCameras(path, lightingOnly, true, interactive);
                    next.UnionWith(DirectDependencies(path));
                }
                var assets = pending.Where(p => !IsScene(p) && !Narrowed(p)).ToArray();
                if (assets.Length != 0)
                {
                    var dependencies = AssetDatabase.GetDependencies(assets, true);
                    if (dependencies.Any(p => IsScene(p) || Narrowed(p))) next.UnionWith(AssetDatabase.GetDependencies(assets, false));
                    else reached.UnionWith(dependencies);
                }
                next.ExceptWith(reached);
                reached.UnionWith(next);
                pending = next.ToArray();
            }
            return reached;
        }

        void FilterSceneDependencies(Scene scene, Transform[] hierarchy, HashSet<Transform> excluded, bool interactive)
        {
            var direct = new HashSet<string>(AssetDatabase.GetDependencies(scene.path, false), StringComparer.Ordinal);
            var inputs = new HashSet<Object>();
            var removedInputs = new HashSet<Object>();
            void Collect(Object owner, HashSet<Object> assets, HashSet<Object> visited)
            {
                if (!owner || !visited.Add(owner)) return;
                foreach (var reference in References(owner))
                {
                    string path = AssetDatabase.GetAssetPath(reference);
                    if (!string.IsNullOrEmpty(path) && path != scene.path) assets.Add(reference);
                    else if (reference is Material || reference is ScriptableObject) Collect(reference, assets, visited);
                }
            }

            var visitedLive = new HashSet<Object>();
            var visitedRemoved = new HashSet<Object>();
            for (int i = 0; i < hierarchy.Length; i++)
            {
                if (interactive && (i % 64) == 0 && EditorUtility.DisplayCancelableProgressBar("Finding build dependencies",
                    scene.path, (float)i / hierarchy.Length)) throw new OperationCanceledException();
                var node = hierarchy[i];
                // Scene instances serialize a link to the prefab, including materials overridden in this scene.
                if (PrefabUtility.IsAnyPrefabInstanceRoot(node.gameObject))
                    direct.Remove(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(node.gameObject));
                bool stripped = excluded.Contains(node);
                foreach (var component in node.GetComponents<Component>())
                    if (component && !(component is Transform))
                        Collect(component, stripped ? removedInputs : inputs, stripped ? visitedRemoved : visitedLive);
            }
            var removed = removedInputs.Select(AssetDatabase.GetAssetPath).ToHashSet();
            removedInputs.RemoveWhere(a => !IsProjectAsset(AssetDatabase.GetAssetPath(a)));
            if (removedInputs.Count != 0)
                foreach (var material in EditorUtility.CollectDependencies(removedInputs.ToArray()).Concat(removedInputs).OfType<Material>().Distinct())
                {
                    string file = AssetDatabase.GetAssetPath(material);
                    if (IsProjectAsset(file) && (AssetDatabase.IsSubAsset(material) || MaterialsAt(file).Length > 1)) editorMaterialFiles.Add(file);
                }
            // Unity stores baked navigation and occlusion data outside the GameObject hierarchy.
            direct.RemoveWhere(path =>
            {
                if (!removed.Contains(path)) return false;
                var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                return type != null && type != typeof(Object) && type.Name != "NavMeshData" && type.Name != "OcclusionCullingData";
            });
            // A skybox can also be assigned to an editor visualization.
            if (Unsupported.SetOverrideLightingSettings(scene))
            {
                try { Collect(Unsupported.GetRenderSettings(), inputs, visitedLive); }
                finally { Unsupported.RestoreOverrideLightingSettings(); }
            }
            foreach (var asset in new Object[] { Lightmapping.GetLightingSettingsForScene(scene), Lightmapping.GetLightingDataAssetForScene(scene) })
                if (asset) inputs.Add(asset);
            var live = inputs.Select(AssetDatabase.GetAssetPath).ToHashSet();
            foreach (string path in direct.Except(live).Where(IsProjectAsset))
                inputs.Add(AssetDatabase.LoadMainAssetAtPath(path));
            live.Remove("");
            direct.UnionWith(live);
            sceneDependencies[scene.path] = direct.ToArray();
            sceneInputs[scene.path] = inputs;
        }

        HashSet<Object> SceneInputs(string path, bool interactive)
        {
            if (sceneInputs.TryGetValue(path, out var inputs)) return inputs;
            // Scenes without tagged objects need exact references only when another scene shares a material file with them.
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var hierarchy = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
                FilterSceneDependencies(scene, hierarchy, new HashSet<Transform>(), interactive);
                return sceneInputs[path];
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        HashSet<string> SelectMaterialObjects(string root, HashSet<string> paths, IEnumerable<Object> roots, bool interactive, bool loose = false)
        {
            var files = editorMaterialFiles.Where(paths.Contains).ToArray();
            var inputs = new HashSet<Object>(roots.Where(a => a && !(a is SceneAsset)));
            if (!loose)
                foreach (string scene in paths.Where(IsScene)) inputs.UnionWith(SceneInputs(scene, interactive));
            inputs.RemoveWhere(a => !a || !IsProjectAsset(AssetDatabase.GetAssetPath(a)));
            var reachable = new HashSet<Object>(EditorUtility.CollectDependencies(inputs.ToArray()));
            reachable.UnionWith(inputs);
            var byFile = reachable.Where(a => a).ToLookup(AssetDatabase.GetAssetPath);
            var edges = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (string file in files)
            {
                var objects = byFile[file].ToArray();
                if (loose)
                {
                    foreach (var material in objects.OfType<Material>())
                    {
                        if (!looseMaterialOwners.TryGetValue(material, out var owners)) looseMaterialOwners[material] = owners = new List<string>();
                        owners.Add(root);
                    }
                }
                else SelectedObjects(file).UnionWith(objects);
                // GetDependencies(file) also includes shaders from siblings that the player never loads.
                var dependencies = EditorUtility.CollectDependencies(objects).Where(a => a).Select(AssetDatabase.GetAssetPath);
                edges[file] = AssetDatabase.GetDependencies(file, false).Intersect(dependencies).ToArray();
            }
            var result = BuildDependencies(root, false, interactive, edges, !loose);
            result.RemoveWhere(p => edges.ContainsKey(p) && !byFile[p].Any());
            return result;
        }

        internal void CollectSceneCameras(string path, bool lightingOnly = false, bool filterDependencies = false, bool interactive = false)
        {
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path)) return;
            var scene = SceneManager.GetSceneByPath(path);
            bool preview = !scene.IsValid() || !scene.isLoaded || filterDependencies && scene.isDirty;
            if (preview) scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var assigned = Lightmapping.GetLightingSettingsForScene(scene);
                var light = assigned ? assigned : Lightmapping.lightingSettingsDefaults;
                if (light)
                {
                    if (light.realtimeGI) lighting.Add(path + ": Realtime GI is enabled. Bake indirect lighting for WebGL 2.");
                    if (light.bakedGI && light.directionalityMode == LightmapsMode.CombinedDirectional &&
                        (assigned && IsProjectAsset(AssetDatabase.GetAssetPath(assigned)) ||
                         IsProjectAsset(AssetDatabase.GetAssetPath(Lightmapping.GetLightingDataAssetForScene(scene)) ?? "")))
                        lighting.Add(path + ": Directional lightmaps are selected. Check the bake in a Web player. For a non-directional bake, change Directional Mode and regenerate lighting.");
                }
                var roots = scene.GetRootGameObjects();
                var hierarchy = roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
                var excluded = new HashSet<Transform>();
                foreach (var node in hierarchy)
                    if (node.CompareTag("EditorOnly") || node.parent && excluded.Contains(node.parent)) excluded.Add(node);
                if (filterDependencies && excluded.Count != 0) FilterSceneDependencies(scene, hierarchy, excluded, interactive);
                if (lightingOnly) return;
                var cameras = new List<(int mask, int renderer, GraphCamera input)>();
                foreach (var cam in roots.SelectMany(r => r.GetComponentsInChildren<Camera>(false)).Where(c => c.enabled && !excluded.Contains(c.transform)))
                {
                    var additional = cam.GetComponent("UniversalAdditionalCameraData");
                    int index = -1;
                    var siblings = new Stack<int>();
                    for (var t = cam.transform; t; t = t.parent) siblings.Push(t.GetSiblingIndex());
                    var input = new GraphCamera { name = path + " / " + cam.name, id = AssetDatabase.AssetPathToGUID(path) + "/" + string.Join("/", siblings), color = 2, depth = 2 };
                    if (additional)
                    {
                        using var data = new SerializedObject(additional);
                        index = data.FindProperty("m_RendererIndex")?.intValue ?? -1;
                        input.color = data.FindProperty("m_RequiresOpaqueTextureOption")?.intValue ?? 2;
                        input.depth = data.FindProperty("m_RequiresDepthTextureOption")?.intValue ?? 2;
                        input.overlay = data.FindProperty("m_CameraType")?.intValue == 1;
                    }
                    input.renderer = index;
                    cameras.Add((cam.cullingMask, index, input));
                    sceneCameras.Add(input);
                }
                foreach (var component in roots.SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true)).Where(c => c && !excluded.Contains(c.transform)))
                {
                    CollectPrefabReferences(component);
                    if (component) CollectProjector(component, cameras.Count == 0 ? null :
                        cameras.Where(c => (c.mask & (1 << component.gameObject.layer)) != 0).Select(c => c.input));
                }
                foreach (var renderer in roots.SelectMany(r => r.GetComponentsInChildren<Renderer>(true)).Where(r => !excluded.Contains(r.transform)))
                {
                    skinned |= renderer is SkinnedMeshRenderer;
                    int layer = 1 << renderer.gameObject.layer;
                    var indices = cameras.Where(c => (c.mask & layer) != 0).Select(c => c.renderer).Distinct().ToArray();
                    foreach (var material in renderer.sharedMaterials.Where(m => m))
                    {
                        normalDraws.Add(material);
                        if (renderer.GetType().Name == "ParticleSystemRenderer") particles.Add(material);
                        if (indices.Length == 0) continue;
                        if (!graphCameras.TryGetValue(material, out var inputs)) graphCameras[material] = inputs = new HashSet<GraphCamera>();
                        inputs.UnionWith(cameras.Where(c => (c.mask & layer) != 0).Select(c => c.input));
                        if (!cameraRenderers.TryGetValue(material, out var set)) cameraRenderers[material] = set = new HashSet<int>();
                        set.UnionWith(indices);
                    }
                }
            }
            finally { if (preview) EditorSceneManager.ClosePreviewScene(scene); }
        }

        void CollectGlobalMaterials(RenderPipelineGlobalSettings global)
        {
            if (!global) return;
            string owner = "Graphics > " + AssetDatabase.GetAssetPath(global);
            using var settings = new SerializedObject(global);
            var field = settings.GetIterator();
            var visited = new HashSet<long>();
            bool descend = true;
            while (field.Next(descend))
            {
                descend = field.propertyType == SerializedPropertyType.Generic;
                if (field.propertyType == SerializedPropertyType.ManagedReference)
                    descend = visited.Add(field.managedReferenceId) && !(field.managedReferenceValue is IRenderPipelineGraphicsSettings setting &&
                        !setting.isAvailableInPlayerBuild);
                if (field.propertyType != SerializedPropertyType.ObjectReference) continue;
                var asset = field.objectReferenceValue;
                if (asset is Material || asset is GameObject || asset is ScriptableObject) CollectMaterials(asset, owner);
            }
        }

        internal static string[] Scenes()
        {
            var profile = BuildProfile.GetActiveBuildProfile();
            var scenes = profile ? profile.GetScenesForBuild() : EditorBuildSettings.scenes;
            return scenes.Where(x => x.enabled).Select(x => x.path).ToArray();
        }

        internal static Object ProfileOverride(string name)
        {
            var profile = BuildProfile.GetActiveBuildProfile();
            if (!profile || EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL) return null;
            return AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(profile))
                .FirstOrDefault(asset => asset && asset.GetType().Name == name);
        }

        internal static Object RendererData(SerializedObject pipeline, int requested, out int index)
        {
            var list = pipeline.FindProperty("m_RendererDataList");
            index = requested;
            if (list == null || index < 0 || index >= list.arraySize || !list.GetArrayElementAtIndex(index).objectReferenceValue)
                index = pipeline.FindProperty("m_DefaultRendererIndex")?.intValue ?? 0;
            return list != null && index >= 0 && index < list.arraySize ? list.GetArrayElementAtIndex(index).objectReferenceValue : null;
        }

        internal static int[] WebLevels()
        {
            var levels = QualitySettings.GetActiveQualityLevelsForPlatform("WebGL");
            var custom = ProfileOverride("BuildProfileQualitySettings");
            if (custom)
            {
                using var settings = new SerializedObject(custom);
                var selected = settings.FindProperty("m_QualityLevels");
                if (selected != null && selected.arraySize != 0)
                    levels = Enumerable.Range(0, selected.arraySize).Select(i =>
                        Array.IndexOf(QualitySettings.names, selected.GetArrayElementAtIndex(i).stringValue)).Where(q => q >= 0).ToArray();
            }
            return levels;
        }

        internal static RenderPipelineAsset[] WebPipelines()
        {
            var pipelines = WebLevels()
                .Select(q => QualitySettings.GetRenderPipelineAssetAt(q) ?? GraphicsSettings.defaultRenderPipeline)
                .Distinct().ToArray();
            return pipelines.Length > 0 ? pipelines : new[] {GraphicsSettings.defaultRenderPipeline};
        }

        internal static Inventory Environment(out RenderPipelineAsset[] webPipelines)
        {
            var result = new Inventory();
            webPipelines = WebPipelines();
            var pipelines = webPipelines.Select(p => p ? p.GetType().FullName : "Built-in").Distinct().ToArray();
            if (pipelines.Length != 1 || (pipelines[0] != "Built-in" &&
                pipelines[0] != "UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset"))
                result.errors.Add("Web quality levels use " + string.Join(", ", pipelines) +
                    ". Select Built-in or URP in Graphics and every enabled Web quality level, then migrate affected materials." + (pipelines.Any(p => p.Contains("HDRenderPipeline")) ?
                    " HDRP to URP migration: " + UrpSettings.MigrationGuide : ""));
            result.urp = pipelines[0].EndsWith(".UniversalRenderPipelineAsset");
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                result.errors.Add("Install Web Build Support for this editor in Unity Hub.");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                result.errors.Add("Switch the active build profile to Web before scanning.");
            if (!PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.WebGL) &&
                !PlayerSettings.GetGraphicsAPIs(BuildTarget.WebGL).SequenceEqual(new[] { GraphicsDeviceType.OpenGLES3 }))
                result.errors.Add("Select OpenGLES3 as the only Web graphics API for this WebGL 2 audit.");
            return result;
        }

        void FindInheritedParents(IEnumerable<string> roots)
        {
            var parents = new Dictionary<string, Material>(StringComparer.Ordinal);
            var links = new Dictionary<string, HashSet<Material>>(StringComparer.Ordinal);
            foreach (string path in used)
            {
                if (path == Recipe.PathName) continue;
                var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                if (type != typeof(Material) && type != typeof(GameObject) && !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var child in MaterialsAt(path))
                {
                    if (!IncludesMaterial(path, child)) continue;
                    var parent = child.parent;
                    if (!parent || !AssetDatabase.IsMainAsset(parent)) continue;
                    string inherited = AssetDatabase.GetAssetPath(parent);
                    if (!inherited.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!links.TryGetValue(path, out var materials)) links[path] = materials = new HashSet<Material>();
                    materials.Add(parent);
                    parents[inherited] = parent;
                }
            }
            if (parents.Count == 0) return;
            foreach (string root in roots) parents.Remove(root);
            foreach (var material in materialRoots.Concat(normalDraws).Concat(featurePasses.Keys).Concat(projectors.Keys))
                parents.Remove(AssetDatabase.GetAssetPath(material));
            if (parents.Count == 0) return;
            var ambiguous = new HashSet<string>(links.Keys.Concat(parents.Keys), StringComparer.Ordinal);
            var others = used.Where(p => IsProjectAsset(p) && p != Recipe.PathName && !ambiguous.Contains(p)).ToArray();
            foreach (string scene in others.Where(sceneDependencies.ContainsKey))
                foreach (string dependency in sceneDependencies[scene]) parents.Remove(dependency);
            others = others.Where(p => !sceneDependencies.ContainsKey(p)).ToArray();
            if (others.Length != 0)
                foreach (string dependency in AssetDatabase.GetDependencies(others, false)) parents.Remove(dependency);
            foreach (string owner in ambiguous)
            {
                if (parents.Count == 0) break;
                links.TryGetValue(owner, out var inherited);
                foreach (string dep in AssetDatabase.GetDependencies(owner, false))
                {
                    if (dep == owner || !parents.TryGetValue(dep, out var parent)) continue;
                    if (inherited == null || !inherited.Contains(parent)) { parents.Remove(dep); continue; }
                    // A container can both embed a variant and directly reference its parent.
                    var assets = AssetDatabase.LoadAllAssetsAtPath(owner);
                    var objects = assets.Where(a => a && !(a is Material)).Concat(assets.OfType<GameObject>()
                        .SelectMany(g => g.GetComponentsInChildren<Component>(true)).Where(c => c)).Distinct();
                    if (objects.Any(a => References(a).Contains(parent))) parents.Remove(dep);
                }
            }
            inheritedOnly.UnionWith(parents.Values);
        }

        internal static Inventory Collect(string[] scenes, bool includeLoosePrefabs, bool interactive = false)
        {
            var result = Environment(out var webPipelines);
            if (PackageInfo.GetAllRegisteredPackages().Any(p => p.name == "com.unity.addressables"))
                result.warnings.Add("Addressables detected. Catalogs, groups, content updates and remote bundles build separately. " +
                    "Provide Web materials in the Web groups and build/test their content. Register local player dependencies under Dynamic Roots.");
            var roots = new SortedDictionary<string, bool>(StringComparer.Ordinal);
            var settingsOwners = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var namedRoots = new List<Object>();
            void SettingsRoot(Object asset, string owner)
            {
                string path = AssetDatabase.GetAssetPath(asset);
                if (string.IsNullOrEmpty(path) || !IsProjectAsset(path) || path == Recipe.PathName) return;
                roots[path] = true;
                namedRoots.Add(asset);
                if (!settingsOwners.TryGetValue(path, out var names)) settingsOwners[path] = names = new List<string>();
                if (!names.Contains(owner)) names.Add(owner);
            }
            foreach (var asset in PlayerSettings.GetPreloadedAssets()) SettingsRoot(asset, "Player Settings > Preloaded Assets");
            var profileGraphics = ProfileOverride("BuildProfileGraphicsSettings");
            using var graphics = new SerializedObject(profileGraphics ? profileGraphics : GraphicsSettings.GetGraphicsSettings());
            foreach (var field in new[] { "m_AlwaysIncludedShaders", "m_PreloadedShaders" })
            {
                var list = graphics.FindProperty(field);
                if (list == null) continue;
                for (int i = 0; i < list.arraySize; i++)
                    SettingsRoot(list.GetArrayElementAtIndex(i).objectReferenceValue, (profileGraphics ? "Web profile > Graphics" : "Graphics") +
                        (field == "m_AlwaysIncludedShaders" ? " > Always Included Shaders" : " > Preloaded Shaders"));
            }

            bool multipleRenderers = result.urp && webPipelines.Any(p => p && HasRendererChoices(p));
            if (multipleRenderers)
            {
                result.warnings.Add("The Web pipeline has multiple renderers. Scene mesh and sprite draws use camera renderer indices and culling masks. " +
                    "Test renderer changes made by scripts, additive cameras and dynamically assigned materials in the player.");
            }
            foreach (string scene in scenes) roots[scene] = true;
            foreach (var root in BridgeSettings.instance.dynamicRoots)
            {
                if (!root) { result.errors.Add("Replace or remove the missing Dynamic Roots entry."); continue; }
                string path = AssetDatabase.GetAssetPath(root);
                if (AssetDatabase.IsValidFolder(path)) result.errors.Add("Register a concrete asset instead of the folder " + path);
                else { roots[path] = true; namedRoots.Add(root); }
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
            bool scanDraws = webPipelines.Any(p => p);
            int index = 0;
            var buildScenes = new HashSet<string>(scenes, StringComparer.Ordinal);
            var byRoot = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var root in roots)
            {
                if (interactive && EditorUtility.DisplayCancelableProgressBar("Finding build dependencies", root.Key,
                    (float)index / roots.Count)) throw new OperationCanceledException();
                index++;
                var asset = AssetDatabase.LoadMainAssetAtPath(root.Key);
                if (!asset) { result.errors.Add("Missing build root " + root.Key); continue; }
                if (root.Value && scanDraws)
                {
                    if (asset is GameObject) result.referencedPrefabs.Add(root.Key);
                    if (asset is ScriptableObject) result.CollectPrefabReferences(asset);
                }
                byRoot[root.Key] = root.Value ? result.BuildDependencies(root.Key, !scanDraws, interactive) :
                    new HashSet<string>(AssetDatabase.GetDependencies(root.Key, true), StringComparer.Ordinal);
            }
            foreach (var pipeline in webPipelines.Where(p => p)) result.CollectPipelineMaterials(pipeline);
            foreach (var type in webPipelines.Where(p => p).Select(p => p.pipelineType).Where(t => t != null).Distinct())
                result.CollectGlobalMaterials(GraphicsSettings.GetSettingsForRenderPipeline(type));
            var registeredRoots = namedRoots.ToLookup(AssetDatabase.GetAssetPath);
            foreach (var root in roots)
            {
                if (!byRoot.TryGetValue(root.Key, out var dependencies)) continue;
                if (result.editorMaterialFiles.Overlaps(dependencies))
                {
                    if (interactive && EditorUtility.DisplayCancelableProgressBar("Checking shared material files", root.Key, 0f)) throw new OperationCanceledException();
                    IEnumerable<Object> inputs = registeredRoots[root.Key];
                    if (!root.Value) inputs = new[] { AssetDatabase.LoadMainAssetAtPath(root.Key) };
                    // Resources.LoadAll can load every sub-asset in the file.
                    else if (!IsScene(root.Key) && root.Key.IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) >= 0)
                        inputs = AssetDatabase.LoadAllAssetsAtPath(root.Key);
                    dependencies = result.SelectMaterialObjects(root.Key, dependencies, inputs, interactive, !root.Value);
                }
                foreach (string path in dependencies)
                {
                    result.Record(path, root.Key, root.Value);
                    if (root.Value && !result.editorMaterialFiles.Contains(path)) result.wholeAssets.Add(path);
                    if (settingsOwners.TryGetValue(root.Key, out var owners))
                        foreach (string owner in owners) result.Record(path, owner + " (" + root.Key + ")", true);
                }
            }
            if (scanDraws)
            {
                var scanned = new HashSet<string>(StringComparer.Ordinal);
                while (result.referencedPrefabs.Count > 0)
                {
                    var batch = result.referencedPrefabs.ToArray();
                    result.referencedPrefabs.Clear();
                    foreach (string prefab in batch)
                        if (scanned.Add(prefab)) result.CollectPrefabDraws(prefab);
                }
                foreach (var draw in result.cameraRenderers)
                {
                    if (result.featurePasses.ContainsKey(draw.Key)) continue;
                    string path = AssetDatabase.GetAssetPath(draw.Key);
                    if (result.paths.TryGetValue(path, out var owners) && owners.Any(owner =>
                        roots.TryGetValue(owner, out bool included) && included && !buildScenes.Contains(owner)))
                    {
                        draw.Value.Add(-1);
                        if (result.graphCameras.TryGetValue(draw.Key, out var inputs)) inputs.Add(GraphCamera.Default);
                    }
                }
            }
            foreach (string path in result.used.ToArray())
            {
                var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                bool owner = path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ||
                    type != null && typeof(ScriptableObject).IsAssignableFrom(type) && (result.wholeAssets.Contains(path) || result.selectedObjects.ContainsKey(path));
                if (!owner || !IsProjectAsset(path)) continue;
                var deps = result.DirectDependencies(path).Where(dep => result.used.Contains(dep) &&
                    AssetDatabase.GetMainAssetTypeAtPath(dep) == typeof(Shader)).ToArray();
                if (deps.Length == 0) continue;
                if (typeof(ScriptableObject).IsAssignableFrom(type))
                {
                    var assets = AssetDatabase.LoadAllAssetsAtPath(path);
                    // A font or other container can own both a material and its shader dependency.
                    if (assets.Any(a => a is Material)) deps = deps.Intersect(assets.OfType<ScriptableObject>()
                        .Where(a => result.IncludesObject(path, a)).SelectMany(a => References(a)).OfType<Shader>().Select(s => AssetDatabase.GetAssetPath(s))).ToArray();
                }
                result.directShaders.UnionWith(deps);
            }
            result.FindInheritedParents(roots.Where(r => r.Value).Select(r => r.Key));
            return result;
        }
    }
}
