using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class LegacyRuleWindow
    {
        public static void Check()
        {
            const string path = "Assets/Opacity/Capture.unity";
            var fade = AssetDatabase.LoadAssetAtPath<Material>("Assets/Opacity/Diffuse source.mat");
            var cutout = AssetDatabase.LoadAssetAtPath<Material>("Assets/Opacity/Cutout_Diffuse source.mat");
            var settings = BridgeSettings.instance;
            var original = settings.fallbacks.ToArray();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(BridgeWindow);
            BridgeWindow window = null;
            try
            {
                settings.fallbacks.RemoveAll(rule => rule?.material == fade || rule?.material == cutout);
                FallbackRule Earlier(Material source)
                {
                    var rule = FallbackSuggestions.Suggest(source, Shader.Find("Universal Render Pipeline/Lit"));
                    rule.alwaysUseOnWeb = true;
                    settings.fallbacks.Add(rule);
                    return rule;
                }
                var oldFade = Earlier(fade);
                var oldCutout = Earlier(cutout);
                oldCutout.keywords.Add(new KeywordMap { operation = KeywordMap.Operation.Disable, to = "_ALPHATEST_ON" });
                settings.SaveRules();
                WebBuild.Apply(Audit.Run(new[] { path }, true, false));
                byte[] rulesBefore = File.ReadAllBytes("ProjectSettings/WebShaderBridge.asset");
                byte[] planBefore = File.ReadAllBytes(Recipe.PathName);
                if (!EditorApplication.ExecuteMenuItem("Tools/Web Shader Bridge")) throw new Exception("Missing project window menu.");
                window = Resources.FindObjectsOfTypeAll<BridgeWindow>().Single();
                type.GetMethod("Run", flags).Invoke(window, new object[] { true });
                Material[] Offers() => (Material[])type.GetField("earlierStandard", flags).GetValue(window);
                if (!Offers().ToHashSet().SetEquals(new[] { fade, cutout }) || !LegacyDiffuse.CanKeepOverrides(fade, oldFade) ||
                    LegacyDiffuse.CanKeepOverrides(cutout, oldCutout)) throw new Exception("Expected one upgrade and one manual review.");
                if (!rulesBefore.SequenceEqual(File.ReadAllBytes("ProjectSettings/WebShaderBridge.asset")) ||
                    !planBefore.SequenceEqual(File.ReadAllBytes(Recipe.PathName))) throw new Exception("The preview changed existing approvals.");
                var upgrade = FallbackSuggestions.UpgradeStandard(fade, oldFade);
                type.GetMethod("UseReplacement", flags).Invoke(window, new object[] { fade, upgrade });
                var table = AssetDatabase.LoadAssetAtPath<WebMaterialTable>(Recipe.PathName);
                var currentFade = table.replacements[Array.IndexOf(table.originals, fade)];
                var currentCutout = table.replacements[Array.IndexOf(table.originals, cutout)];
                if (currentFade.shader != LegacyDiffuse.TargetShader() || currentFade.renderQueue != 3000 ||
                    currentCutout.shader != oldCutout.fallback || oldCutout.legacyDiffuse || !Offers().ToHashSet().SetEquals(new[] { cutout }))
                    throw new Exception("The approved upgrade changed the other material or left its own replacement stale.");
                Debug.Log("LEGACY_RULE_WINDOW PASS offered=2 upgraded=1 manual=1 previewPreserved=True");
            }
            finally
            {
                if (window) window.Close();
                settings.fallbacks.Clear();
                settings.fallbacks.AddRange(original);
                settings.SaveRules();
                WebBuild.Apply(Audit.Run(new[] { path }, true, false));
            }
        }
    }
}
