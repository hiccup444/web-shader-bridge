using System;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class UnsupportedProbe
    {
        public static void Run()
        {
            var type = Type.GetType("UnityEngine.Rendering.HighDefinition.HDRenderPipelineAsset, Unity.RenderPipelines.HighDefinition.Runtime", true);
            var asset = (RenderPipelineAsset)ScriptableObject.CreateInstance(type);
            var old = GraphicsSettings.defaultRenderPipeline;
            try
            {
                GraphicsSettings.defaultRenderPipeline = asset;
                var errors = Inventory.Collect(Array.Empty<string>(), false).errors;
                if (!errors.Any(e => e.Contains("HDRenderPipelineAsset") && e.Contains("Built-in or URP")))
                    throw new Exception("Expected HDRP remediation.\n" + string.Join("\n", errors));
                Debug.Log("VERIFIED HDRP rejection: " + errors.First());
            }
            finally { GraphicsSettings.defaultRenderPipeline = old; UnityEngine.Object.DestroyImmediate(asset); }
        }
    }
}
