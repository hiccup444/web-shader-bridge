using System;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class AddressableProbe
    {
        public static void Run()
        {
            ReleaseProbe.Addressables();
            const string path = "Assets/CatalogOnly.mat";
            const string compatiblePath = "Assets/CatalogWeb.mat";
            var shader = Shader.Find("Fieldwork/Color Cards/Desktop");
            if (!shader) throw new InvalidOperationException("Import the sample before the content test.");
            if (!AssetDatabase.LoadAssetAtPath<Material>(path)) AssetDatabase.CreateAsset(new Material(shader), path);
            if (!AssetDatabase.LoadAssetAtPath<Material>(compatiblePath))
            {
                var compatible = new Material(Shader.Find("Fieldwork/Color Cards/Original"));
                compatible.SetColor("_Color", Color.green);
                AssetDatabase.CreateAsset(compatible, compatiblePath);
            }
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), settings.DefaultGroup).address = "catalog-card";
            settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(compatiblePath), settings.DefaultGroup).address = "catalog-web-card";
            AssetDatabase.SaveAssets();
            var pre = File.ReadAllBytes(path);
            var web = File.ReadAllBytes(compatiblePath);
            var audit = Audit.Run(Array.Empty<string>(), true, false);
            if (audit.Text.Contains(path) || audit.Text.Contains(compatiblePath)) throw new Exception("A separate catalog entry became a player root.");
            AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult result);
            if (!string.IsNullOrEmpty(result.Error)) throw new Exception(result.Error);
            if (!File.ReadAllBytes(path).SequenceEqual(pre) || !File.ReadAllBytes(compatiblePath).SequenceEqual(web))
                throw new Exception("Catalog material source changed.");
            Debug.Log("VERIFIED separate Web Addressables content build and out-of-coverage diagnostic.");
        }
    }
}
