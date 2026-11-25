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
            var shader = Shader.Find("Fieldwork/Color Cards/Desktop");
            if (!shader) throw new InvalidOperationException("Import the sample before the content test.");
            var mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), settings.DefaultGroup).address = "catalog-card";
            AssetDatabase.SaveAssets();
            var pre = File.ReadAllBytes(path);
            var audit = Audit.Run(Array.Empty<string>(), true, false);
            if (audit.Text.Contains(path)) throw new Exception("The separate catalog entry was treated as a player root.");
            AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult result);
            if (!string.IsNullOrEmpty(result.Error)) throw new Exception(result.Error);
            if (!File.ReadAllBytes(path).SequenceEqual(pre)) throw new Exception("Catalog material source changed.");
            Debug.Log("VERIFIED separate Web Addressables content build and out-of-coverage diagnostic.");
        }
    }
}
