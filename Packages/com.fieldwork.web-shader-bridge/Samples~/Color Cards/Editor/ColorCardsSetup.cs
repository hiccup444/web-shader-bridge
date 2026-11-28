using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Samples
{
    public static class ColorCardsSetup
    {
        [MenuItem("Tools/Web Shader Bridge Samples/Configure Color Cards")]
        public static void Configure()
        {
            var desktop = Shader.Find("Fieldwork/Color Cards/Desktop");
            var target = Shader.Find("Fieldwork/Color Cards/Original");
            if (!desktop || !target) throw new System.InvalidOperationException("Import the complete Color Cards sample.");
            var settings = BridgeSettings.instance;
            if (!settings.fallbacks.Any(r => !r.material && r.shader == desktop))
            {
                settings.fallbacks.Add(new FallbackRule { shader = desktop, fallback = target,
                    properties = { new PropertyMap { from = "_Ink", to = "_Color" } } });
                settings.SaveRules();
            }
            Debug.Log("Add the imported ColorCards scene to the Web profile, then open Tools > Web Shader Bridge and choose Prepare for Web.");
        }
    }
}
