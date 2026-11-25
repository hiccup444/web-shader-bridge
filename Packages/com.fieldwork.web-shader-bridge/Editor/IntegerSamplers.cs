using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal static class IntegerSamplers
    {
        internal const string ClusterMask = "_UdonClusterMask";
        internal const string Unclustered = "VRCLV_DISABLE_CLUSTERING";
        static readonly Regex Uniform = new Regex(@"\buniform\s+(?:(?:highp|mediump|lowp)\s+)?([iu]sampler(?:2DArray|2D|3D|Cube))\s+(\w+)");
        static readonly Regex TextureUniform = new Regex(@"\buniform\s+(?:(?:highp|mediump|lowp)\s+)?[iu]?sampler\w+\s+(\w+)(?:\s*\[\s*(\d+)\s*\])?");

        internal static int FragmentTextures(byte[] program)
        {
            // Small programs cannot exceed the portable limit without a sampler array.
            int count = 0;
            bool array = false;
            for (int i = 0; i < program.Length; i++)
            {
                if (program[i] == '[') array = true;
                if (program[i] == 's' && i + 3 < program.Length && program[i + 1] == 'a' && program[i + 2] == 'm' && program[i + 3] == 'p') count++;
            }
            if (count == 0 || count <= 16 && !array) return 0;
            string code = Encoding.UTF8.GetString(program);
            int start = code.IndexOf("#ifdef FRAGMENT", System.StringComparison.Ordinal);
            if (start < 0) return 0;
            var names = new HashSet<string>();
            int slots = 0;
            for (var m = TextureUniform.Match(code, start); m.Success; m = m.NextMatch())
                if (names.Add(m.Groups[1].Value)) slots += int.TryParse(m.Groups[2].Value, out int size) ? size : 1;
            return slots;
        }

        internal static IEnumerable<(string name, string kind)> Read(byte[] program)
        {
            int i = 1;
            for (; i + 6 < program.Length; i++)
                if (program[i] == 's' && (program[i - 1] == 'i' || program[i - 1] == 'u') &&
                    program[i + 1] == 'a' && program[i + 2] == 'm' && program[i + 3] == 'p') break;
            if (i + 6 >= program.Length) yield break;
            foreach (Match match in Uniform.Matches(Encoding.UTF8.GetString(program)))
                yield return (match.Groups[2].Value, match.Groups[1].Value);
        }

        internal static string LoadType(string source, string name)
        {
            if (string.IsNullOrEmpty(name) || !Regex.IsMatch(name, @"^[A-Za-z_]\w*$")) return null;
            var declarations = Regex.Matches(source, @"\bTexture2D\s*<\s*(u?int[1-4]?)\s*>\s+" + name + @"\s*;");
            if (declarations.Count == 0) return null;
            string type = declarations[0].Groups[1].Value;
            foreach (Match declaration in declarations)
                if (declaration.Groups[1].Value != type) return null;
            int loads = Load(name).Matches(source).Count;
            return loads != 0 && Regex.Matches(source, @"\b" + name + @"\b").Count == declarations.Count + loads ? type : null;
        }

        internal static Regex Load(string name) => new Regex(@"\b" + Regex.Escape(name) + @"\s*\.\s*Load(?=\s*\()");

        internal static bool HasUnclusteredLighting(Shader shader, string name, string source)
        {
            if (name != ClusterMask) return false;
            bool OwnsSwitch(string text) => text.Contains("VRCLV_CLUSTERING_SUPPORTED") && text.Contains(ClusterMask) &&
                Regex.IsMatch(text, @"!\s*defined\s*\(\s*VRCLV_DISABLE_CLUSTERING\s*\)");
            if (OwnsSwitch(source)) return true;
            foreach (string file in new ShaderInputs().Dependencies(shader))
                if (Path.GetFileName(file).Equals("LightVolumes.cginc", System.StringComparison.OrdinalIgnoreCase) &&
                    OwnsSwitch(ShaderSource.WithoutComments(File.ReadAllText(ShaderSource.Physical(file))))) return true;
            return false;
        }
    }
}
