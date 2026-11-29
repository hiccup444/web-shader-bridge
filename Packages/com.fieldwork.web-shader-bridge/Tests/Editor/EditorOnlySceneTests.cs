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

        [Test]
        public void EditorOnlyHierarchyDoesNotBlockWebBuild()
        {
            string shaderPath = folder + "/Visualization.shader";
            File.WriteAllText(shaderPath, "Shader \"Hidden/BridgeTest/Visualization\" { SubShader { Pass {\n" +
                "CGPROGRAM\n#pragma vertex V\n#pragma fragment F\n#pragma require geometry\n" +
                "float4 V(float4 p : POSITION) : SV_POSITION { return p; }\n" +
                "float4 F() : SV_Target { return 1; }\nENDCG\n} } Fallback Off }");
            AssetDatabase.ImportAsset(shaderPath);
            var material = MakeMaterial("Visualization", AssetDatabase.LoadAssetAtPath<Shader>(shaderPath));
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
