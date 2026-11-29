using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Editor
{
    [Serializable]
    internal class AssetKey
    {
        public string guid;
        public long fileId;
        public string builtinShader;
        public string Key => guid + "/" + fileId;

        public static AssetKey Of(Object asset)
        {
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long id))
                throw new InvalidOperationException("Save the asset before registering it: " + asset.name);
            string path = AssetDatabase.GetAssetPath(asset);
            bool builtin = !path.StartsWith("Assets/") && !path.StartsWith("Packages/");
            return new AssetKey { guid = guid, fileId = id, builtinShader = builtin && asset is Shader ? asset.name : "" };
        }

        public T Load<T>() where T : Object
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (typeof(T) == typeof(Shader) && !string.IsNullOrEmpty(builtinShader))
                return Shader.Find(builtinShader) as T;
            if (string.IsNullOrEmpty(path)) return null;
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<T>().FirstOrDefault(asset =>
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string g, out long id) && id == fileId);
        }
    }

    [Serializable]
    internal sealed class RuntimeVariant
    {
        public PassType pass;
        public string[] keywords;
        [NonSerialized] internal HashSet<string> materialKeys;
        [NonSerialized] internal string collectionPath;
        [NonSerialized] internal bool replacedOnWeb;

        internal ShaderVariantCollection.ShaderVariant For(Shader shader) =>
            new ShaderVariantCollection.ShaderVariant(shader, pass, keywords);
    }

    [Serializable]
    internal class Entry
    {
        public AssetKey material;
        public AssetKey shader;
        public bool convert;
        public bool urp;
        public bool webOnly;
        public bool legacyDiffuse;
        public bool standardLit;
        public bool standardParticles;
        public string[] optionalTextures;
        public string inputHash;
        public List<PropertyMap> properties;
        public List<KeywordMap> keywords;
        public RuntimeVariant[] runtimeVariants;
    }

    [Serializable]
    internal class Recipe
    {
        public const string Owner = "Fieldwork.WebShaderBridge/1";
        public const string PathName = "Assets/WebShaderBridge/Resources/Fieldwork/WebMaterialTable.webshaderplan";
        public string owner = Owner;
        public List<Entry> entries = new List<Entry>();

        public string Json()
        {
            entries.Sort((a, b) => string.CompareOrdinal(a.material.Key, b.material.Key));
            return JsonUtility.ToJson(this, true) + "\n";
        }

        public static string Hash(string data) => Hash128.Compute(data).ToString();

        public static void Write(string path, string data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp = System.IO.Path.Combine("Library", "WebShaderBridge-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temp, data, new UTF8Encoding(false));
                if (!File.Exists(path)) File.Move(temp, path);
                else
                {
                    for (int attempt = 0; ; attempt++)
                    {
                        try { File.Replace(temp, path, null); break; }
                        catch (IOException) when (attempt < 4) { Thread.Sleep(50 * (attempt + 1)); }
                    }
                }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
