using System;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class ExtraChecks
    {
        public static void Run()
        {
            string dir = "Assets/BridgeProbe-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            var settings = BridgeSettings.instance;
            GameObject prefab = null;
            ComputeShader compute = null;
            try
            {
                var parent = Resources.Load<Material>("ColorCards/Converted");
                var variant = new Material(parent.shader) { parent = parent };
                variant.SetColor("_Tint", Color.cyan);
                AssetDatabase.CreateAsset(variant, dir + "/Variant.mat");
                var root = new GameObject("Shared variant");
                try
                {
                    root.AddComponent<MeshRenderer>().sharedMaterials = new[] {variant, variant};
                    prefab = PrefabUtility.SaveAsPrefabAsset(root, dir + "/TwoSlots.prefab");
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
                var loose = Audit.Run(Inventory.Scenes(), true, true);
                if (!loose.Text.Contains("Prefab only: " + dir + "/Variant.mat") ||
                    loose.recipe.entries.Any(e => e.material.Key == AssetKey.Of(variant).Key)) throw new Exception("Loose prefab scope error.");
                settings.dynamicRoots.Add(prefab);
                var used = Audit.Run(Inventory.Scenes(), true, true);
                WebBuild.Check(used);
                if (used.recipe.entries.Count(e => e.material.Key == AssetKey.Of(variant).Key) != 1)
                    throw new Exception("Shared material variant was not deduplicated.");
                WebBuild.Apply(used);
                var mapped = AssetDatabase.LoadAllAssetsAtPath(Recipe.PathName).OfType<Material>().Single(m => m.name == variant.name + " (Web)");
                if (mapped.GetColor("_Tint") != Color.cyan) throw new Exception("Material variant override lost.");
                settings.dynamicRoots.Remove(prefab);
                try { WebBuild.Verify(); throw new Exception("Stale root was accepted."); }
                catch (BuildFailedException ex) { if (!ex.Message.Contains("approved Web plan differs")) throw; }
                var clean = Audit.Run(Inventory.Scenes(), true, true);
                WebBuild.Apply(clean);
                string first = File.ReadAllText(Recipe.PathName);
                WebBuild.Apply(clean);
                if (first != File.ReadAllText(Recipe.PathName) ||
                    AssetDatabase.LoadAllAssetsAtPath(Recipe.PathName).OfType<Material>().Count() != 2)
                    throw new Exception("Apply left stale imported materials or changed a repeated plan.");
                File.WriteAllText(dir + "/Work.compute", "#pragma kernel UpdatePixels\n[numthreads(1,1,1)] void UpdatePixels(uint3 id : SV_DispatchThreadID) {}");
                AssetDatabase.ImportAsset(dir + "/Work.compute");
                compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(dir + "/Work.compute");
                settings.dynamicRoots.Add(compute);
                if (!Audit.Run(Inventory.Scenes(), true, false).errors.Any(e => e.Contains("guard the dispatch"))) throw new Exception("Missing compute diagnostic.");
                settings.guardedCompute.Add(compute);
                WebBuild.Check(Audit.Run(Inventory.Scenes(), true, false));
                Debug.Log("VERIFIED prefab scope, shared material variant overrides, stale approvals, repeated Apply, stale subasset removal and guarded compute.");
            }
            finally
            {
                settings.dynamicRoots.Remove(prefab);
                settings.dynamicRoots.Remove(compute);
                settings.guardedCompute.Remove(compute);
                AssetDatabase.DeleteAsset(dir);
                WebBuild.Apply(Audit.Run(Inventory.Scenes(), true, true));
            }
        }
    }
}
