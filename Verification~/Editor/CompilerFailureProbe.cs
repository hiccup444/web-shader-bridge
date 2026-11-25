using System;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class CompilerFailureProbe
    {
        public static void Run()
        {
            string dir = "Assets/BridgeCompile-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(dir + "/Resources");
            const string code = @"Shader ""Hidden/Fieldwork/FailedProgram"" {
Properties { _Color (""Color"", Color) = (1,1,1,1) }
SubShader { Pass {
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#pragma target 4.5
float4 vert(float4 v : POSITION) : SV_POSITION { return v; }
float4 frag() : SV_Target {
#if defined(SHADER_API_GLES3)
return NoWebFunction();
#else
return 1;
#endif
}
ENDCG
} } }";
            File.WriteAllText(dir + "/Fail.shader", code);
            File.WriteAllText(dir + "/Mixed.shader", code.Replace("FailedProgram", "MixedProgram")
                .Replace("target 4.5", "target 3.5\n#pragma shader_feature_local _ BROKEN_WEB")
                .Replace("defined(SHADER_API_GLES3)", "defined(SHADER_API_GLES3) && defined(BROKEN_WEB)"));
            AssetDatabase.Refresh();
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(dir + "/Fail.shader");
            var mixed = AssetDatabase.LoadAssetAtPath<Shader>(dir + "/Mixed.shader");
            var broken = new Material(shader);
            var badVariant = new Material(mixed);
            badVariant.EnableKeyword("BROKEN_WEB");
            AssetDatabase.CreateAsset(broken, dir + "/Fail.mat");
            AssetDatabase.CreateAsset(badVariant, dir + "/BadVariant.mat");
            AssetDatabase.CreateAsset(new Material(mixed), dir + "/Resources/GoodVariant.mat");
            var settings = BridgeSettings.instance;
            var target = Shader.Find("Unlit/Color");
            var rule = new FallbackRule {shader = shader, fallback = target};
            var overrideRule = new FallbackRule {material = badVariant, fallback = target};
            settings.dynamicRoots.Add(broken);
            settings.dynamicRoots.Add(badVariant);
            try
            {
                var misses = Audit.Run(Inventory.Scenes(), true, false);
                if (!misses.errors.Any(e => e.Contains("Candidate failed") && e.Contains("NoWebFunction")) ||
                    !misses.errors.Any(e => e.Contains("BROKEN_WEB") && e.Contains("BadVariant.mat")))
                    throw new Exception(misses.Text);
                settings.fallbacks.Add(rule);
                settings.fallbacks.Add(overrideRule);
                WebBuild.Apply(Audit.Run(Inventory.Scenes(), true, true));
                var report = BuildPipeline.BuildPlayer(Inventory.Scenes(), "Players/FallbackWeb", BuildTarget.WebGL, BuildOptions.None);
                if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                    throw new Exception("Failed shader prevented fallback build.");
                Debug.Log("VERIFIED failed GLES candidate, built-in fallback, and mixed working and failing keyword variants in one player.");
            }
            finally
            {
                settings.dynamicRoots.Remove(broken);
                settings.dynamicRoots.Remove(badVariant);
                settings.fallbacks.Remove(rule);
                settings.fallbacks.Remove(overrideRule);
                WebBuild.Apply(Audit.Run(Inventory.Scenes(), true, true));
                AssetDatabase.DeleteAsset(dir);
            }
        }
    }
}
