using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed class ShaderInputs
    {
        readonly Dictionary<Shader, string> shaders = new Dictionary<Shader, string>();
        readonly Dictionary<string, (string digest, string[] includes)> files = new Dictionary<string, (string, string[])>(StringComparer.Ordinal);
        readonly Dictionary<string, string[]> dependencies = new Dictionary<string, string[]>(StringComparer.Ordinal);
        static readonly HashSet<string> Extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".shader", ".shadergraph", ".shadersubgraph", ".cginc", ".hlsl", ".hlsli", ".glslinc", ".template", ".hlsltemplate"
        };

        internal string[] Dependencies(Shader shader)
        {
            string path = AssetDatabase.GetAssetPath(shader);
            if (!path.StartsWith("Assets/") && !path.StartsWith("Packages/")) return Array.Empty<string>();
            if (dependencies.TryGetValue(path, out var result)) return result;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<string>(AssetDatabase.GetDependencies(path, true).Append(path)
                .Where(p => p == path || Extensions.Contains(Path.GetExtension(p))));
            while (pending.Count > 0)
            {
                string dep = pending.Pop();
                if (!visited.Add(dep)) continue;
                if (!files.TryGetValue(dep, out var file))
                {
                    string physical = ShaderSource.Physical(dep);
                    if (!File.Exists(physical)) continue;
                    string source = File.ReadAllText(physical).Replace("\r\n", "\n");
                    using (var sha = SHA256.Create())
                        file = (Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(source))),
                            ShaderSource.Includes(dep, source).Distinct().ToArray());
                    files.Add(dep, file);
                }
                foreach (string include in file.includes) pending.Push(include);
            }
            return dependencies[path] = visited.Where(files.ContainsKey).OrderBy(p => p, StringComparer.Ordinal).ToArray();
        }

        internal string Fingerprint(Shader shader)
        {
            if (!shader) return "missing";
            if (shaders.TryGetValue(shader, out string hash)) return hash;
            var contents = new StringBuilder(Application.unityVersion).Append('\n').Append(shader.name).Append('\n');
            foreach (string dep in Dependencies(shader))
                contents.Append(dep).Append('\n').Append(files[dep].digest).Append('\n');
            return shaders[shader] = Recipe.Hash(contents.ToString());
        }
    }
}
