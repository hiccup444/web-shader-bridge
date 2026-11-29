using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Fieldwork.WebShaderBridge.Editor;

namespace Fieldwork.WebShaderBridge.Tests
{
    public class EditorOnlySceneTests
    {
        string folder, path;
        Scene previous, scene;
        bool single;

        [SetUp]
        public void SetUp()
        {
            folder = "Assets/EditorOnlyTest-" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            path = folder + "/Level.unity";
            previous = SceneManager.GetActiveScene();
            single = string.IsNullOrEmpty(previous.path) && SceneManager.sceneCount == 1;
            if (single && previous.isDirty) Assert.Ignore("Save the open scene before running these tests.");
            scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, single ? NewSceneMode.Single : NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
        }

        [TearDown]
        public void TearDown()
        {
            if (scene.IsValid())
            {
                if (single) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                else
                {
                    SceneManager.SetActiveScene(previous);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
            AssetDatabase.DeleteAsset(folder);
        }

        Material MakeMaterial(string name, Shader shader = null)
        {
            var material = new Material(shader ? shader : Shader.Find("Unlit/Color"));
            AssetDatabase.CreateAsset(material, folder + "/" + name + ".mat");
            return material;
        }

        static MeshRenderer Draw(string name, Material material, Transform parent = null)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent);
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        (ShaderReferenceAsset pair, Material player, Material guide) MakePair(string file, Shader playerShader, Shader guideShader)
        {
            var pair = ScriptableObject.CreateInstance<ShaderReferenceAsset>();
            AssetDatabase.CreateAsset(pair, file);
            var player = new Material(playerShader) { name = "Player" };
            var guide = new Material(guideShader) { name = "Guide" };
            AssetDatabase.AddObjectToAsset(player, pair);
            AssetDatabase.AddObjectToAsset(guide, pair);
            AssetDatabase.SaveAssets();
            return (pair, player, guide);
        }

        Shader ShaderWithRequirement(string requirement)
        {
            string shaderPath = folder + "/Visualization.shader";
            File.WriteAllText(shaderPath, "Shader \"Hidden/BridgeTest/Visualization\" { SubShader { Pass {\n" +
                "CGPROGRAM\n#pragma vertex V\n#pragma fragment F\n" + requirement + "\n" +
                "float4 V(float4 p : POSITION) : SV_POSITION { return p; }\n" +
                "float4 F() : SV_Target { return 1; }\nENDCG\n} } Fallback Off }");
            AssetDatabase.ImportAsset(shaderPath);
            return AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
        }

        [Test]
        public void EditorOnlyHierarchyDoesNotBlockWebBuild()
        {
            var material = MakeMaterial("Visualization", ShaderWithRequirement("#pragma require geometry"));
            var root = new GameObject("Gizmos") { tag = "EditorOnly" };
            Draw("Guide", material, root.transform);
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
            var audit = Audit.Run(new[] { path }, false, false, writeReport: false);
            Assert.That(audit.errors.Where(e => e.Contains(folder) || e.Contains(material.shader.name)), Is.Empty, audit.Text);
            root.tag = "Untagged";
            Assert.IsTrue(EditorSceneManager.SaveScene(scene));
            audit = Audit.Run(new[] { path }, false, false, writeReport: false);
            Assert.That(audit.errors.Any(e => e.Contains(folder) || e.Contains(material.shader.name)), Is.True, audit.Text);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyTheReferencedMaterialInASharedFileNeedsAWebShader(bool sameShader)
        {
            var shader = ShaderWithRequirement(sameShader ? "#pragma multi_compile_local _ GUIDE\n#pragma require geometry : GUIDE" : "#pragma require geometry");
            var (_, player, guide) = MakePair(folder + "/Pair.asset", sameShader ? shader : Shader.Find("Unlit/Color"), shader);
            if (sameShader)
            {
                guide.EnableKeyword("GUIDE");
                EditorUtility.SetDirty(guide);
                AssetDatabase.SaveAssetIfDirty(guide);
            }
            Draw("Player", player);
            var tools = new GameObject("Tools") { tag = "EditorOnly" };
            Draw("Guide", guide, tools.transform);
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
            var audit = Audit.Run(new[] { path }, false, false, writeReport: false);
            Assert.That(audit.buildMaterials, Does.Contain(player));
            Assert.That(audit.buildMaterials, Has.No.Member(guide), audit.Text);
            Assert.That(audit.errors.Where(e => e.Contains(folder) || e.Contains(shader.name)), Is.Empty, audit.Text);

            Draw("Player guide", guide);
            Assert.IsTrue(EditorSceneManager.SaveScene(scene));
            audit = Audit.Run(new[] { path }, false, false, writeReport: false);
            Assert.That(audit.unresolved, Does.Contain(guide), audit.Text);
        }

        [Test]
        public void AGuideUsedByAnEditorAnimationCanStillBeReviewedInALoosePrefab()
        {
            var shader = ShaderWithRequirement("#pragma require geometry");
            var (pair, player, guide) = MakePair(folder + "/Pair.asset", Shader.Find("Unlit/Color"), shader);
            Draw("Player", player);
            var clip = new AnimationClip { legacy = true };
            AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(Renderer), "m_Materials.Array.data[0]"),
                new[] { new ObjectReferenceKeyframe { time = 0, value = guide } });
            AssetDatabase.CreateAsset(clip, folder + "/Preview.anim");
            var tools = new GameObject("Tools", typeof(Animation)) { tag = "EditorOnly" };
            tools.GetComponent<Animation>().clip = clip;
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
            var prefabPath = folder + "/Optional.prefab";
            var template = Draw("Optional", guide);
            PrefabUtility.SaveAsPrefabAsset(template.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(template.gameObject);
            var audit = Audit.Run(new[] { path }, false, true, writeReport: false);
            Assert.That(audit.buildMaterials, Has.No.Member(guide));
            Assert.That(audit.errors.Where(e => e.Contains(folder)), Is.Empty, audit.Text);
            Assert.That(audit.notes.Any(n => n.Contains("Prefab only:") && n.Contains(prefabPath) && n.Contains("(Guide)")), Is.True, audit.Text);

            pair.shader = shader;
            EditorUtility.SetDirty(pair);
            AssetDatabase.SaveAssetIfDirty(pair);
            var roots = BridgeSettings.instance.dynamicRoots;
            roots.Add(pair);
            try
            {
                audit = Audit.Run(new[] { path }, false, false, writeReport: false);
                Assert.That(audit.buildMaterials, Has.No.Member(guide));
                Assert.That(audit.errors.Any(e => e.Contains(AssetDatabase.GetAssetPath(shader))), Is.True, audit.Text);
            }
            finally { roots.Remove(pair); }
        }

        [TestCase("scene")]
        [TestCase("dynamic")]
        [TestCase("preloaded")]
        [TestCase("container")]
        [TestCase("resources")]
        public void IndependentReferencesKeepTheSelectedSubAssets(string source)
        {
            if (source == "resources") AssetDatabase.CreateFolder(folder, "Resources");
            string file = folder + (source == "resources" ? "/Resources" : "") + "/Pair.asset";
            var shader = Shader.Find("Unlit/Color");
            var (_, player, guide) = MakePair(file, shader, shader);
            Draw("Player", player);
            Draw("Guide", guide).tag = "EditorOnly";
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
            var roots = BridgeSettings.instance.dynamicRoots;
            var preloaded = PlayerSettings.GetPreloadedAssets();
            Scene other = default;
            string[] scenes = { path };
            var holder = ScriptableObject.CreateInstance<ShaderReferenceAsset>();
            AssetDatabase.CreateAsset(holder, folder + "/Holder.asset");
            try
            {
                foreach (var chosen in new[] { player, guide })
                {
                    switch (source)
                    {
                        case "scene":
                            if (!other.IsValid()) other = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                            SceneManager.SetActiveScene(other);
                            Draw(chosen.name, chosen);
                            string second = folder + "/Other.unity";
                            Assert.IsTrue(EditorSceneManager.SaveScene(other, second));
                            scenes = new[] { second, path };
                            break;
                        case "dynamic": roots.Remove(player); roots.Add(chosen); break;
                        case "preloaded": PlayerSettings.SetPreloadedAssets(preloaded.Append(chosen).ToArray()); break;
                        case "container":
                            holder.material = chosen;
                            EditorUtility.SetDirty(holder);
                            AssetDatabase.SaveAssetIfDirty(holder);
                            if (!roots.Contains(holder)) roots.Add(holder);
                            break;
                    }
                    var inventory = Inventory.Collect(scenes, false);
                    Assert.That(inventory.IncludesMaterial(file, player), Is.True);
                    Assert.That(inventory.IncludesMaterial(file, guide), Is.EqualTo(chosen == guide || source == "resources"));
                }
            }
            finally
            {
                roots.Remove(player);
                roots.Remove(guide);
                roots.Remove(holder);
                if (source == "preloaded") PlayerSettings.SetPreloadedAssets(preloaded);
                if (other.IsValid())
                {
                    SceneManager.SetActiveScene(scene);
                    EditorSceneManager.CloseScene(other, true);
                }
            }
        }

        [Test]
        public void PrefabOverridesAndInactiveSceneReferencesSurviveFiltering()
        {
            var hidden = MakeMaterial("Hidden");
            var inherited = MakeMaterial("Inherited");
            var replacement = MakeMaterial("Replacement");
            var serialized = MakeMaterial("Serialized");
            var environment = MakeMaterial("Environment", Shader.Find("Skybox/Procedural"));
            var template = Draw("Building", inherited);
            var tagged = Draw("Tools", hidden, template.transform);
            tagged.tag = "EditorOnly";
            Draw("Environment preview", environment, tagged.transform);
            Draw("Shared preview", serialized, tagged.transform);
            var prefab = PrefabUtility.SaveAsPrefabAsset(template.gameObject, folder + "/Building.prefab");
            UnityEngine.Object.DestroyImmediate(template.gameObject);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            var renderer = instance.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = replacement;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            var holder = new GameObject("Runtime sky");
            holder.AddComponent<Skybox>().material = serialized;
            holder.SetActive(false);
            RenderSettings.skybox = environment;
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));

            var inventory = Inventory.Collect(new[] { path }, true);
            Assert.That(inventory.used, Does.Contain(AssetDatabase.GetAssetPath(replacement)));
            Assert.That(inventory.used, Does.Contain(AssetDatabase.GetAssetPath(serialized)));
            Assert.That(inventory.used, Does.Contain(AssetDatabase.GetAssetPath(environment)));
            Assert.That(inventory.used, Does.Not.Contain(AssetDatabase.GetAssetPath(hidden)));
            Assert.That(inventory.used, Does.Not.Contain(AssetDatabase.GetAssetPath(inherited)));
            inventory.CollectSceneCameras(path);
            Assert.That(inventory.normalDraws, Does.Contain(replacement));
            Assert.That(inventory.normalDraws, Has.No.Member(hidden));
            Assert.That(inventory.normalDraws, Has.No.Member(serialized));
        }

        [Test]
        public void UnsavedTagChangeLeavesTheSavedBuildAndOpenSceneIntact()
        {
            var material = MakeMaterial("Visible");
            var renderer = Draw("Visible", material);
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
            renderer.tag = "EditorOnly";
            EditorSceneManager.MarkSceneDirty(scene);
            var inventory = Inventory.Collect(new[] { path }, false);
            Assert.That(inventory.used, Does.Contain(AssetDatabase.GetAssetPath(material)));
            Assert.That(renderer.CompareTag("EditorOnly"));
            Assert.That(scene.isDirty);
        }

        [Test]
        public void IndependentRootsKeepMaterialsFromTaggedObjects()
        {
            AssetDatabase.CreateFolder(folder, "Resources");
            var resource = MakeMaterial("Resources/AlwaysLoaded");
            var dynamic = MakeMaterial("Runtime");
            var shared = MakeMaterial("Shared");
            var ignored = MakeMaterial("Hidden");
            var root = new GameObject("Tools") { tag = "EditorOnly" };
            foreach (var material in new[] { resource, dynamic, shared, ignored })
                Draw(material.name, material, root.transform);
            Draw("Live", shared).gameObject.SetActive(false);
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
            var roots = BridgeSettings.instance.dynamicRoots;
            roots.Add(dynamic);
            try
            {
                var inventory = Inventory.Collect(new[] { path }, false);
                foreach (var material in new[] { resource, dynamic, shared })
                    Assert.That(inventory.used, Does.Contain(AssetDatabase.GetAssetPath(material)));
                Assert.That(inventory.used, Does.Not.Contain(AssetDatabase.GetAssetPath(ignored)));
                Assert.That(inventory.paths[AssetDatabase.GetAssetPath(dynamic)], Does.Not.Contain(path));
                Assert.That(inventory.paths[AssetDatabase.GetAssetPath(resource)], Does.Not.Contain(path));
            }
            finally { roots.Remove(dynamic); }
        }
    }
}
