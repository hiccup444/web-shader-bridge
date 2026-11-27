#if FIELDWORK_TEST_URP
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Tests
{
    public class ParticlePreviewTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void ParticlePreviewShowsStreamsForTheEffectiveWebMaterial(bool useFallback)
        {
            if (!Inventory.WebPipelines().All(p => p && p.GetType().Name == "UniversalRenderPipelineAsset"))
                Assert.Ignore("Requires a configured URP Web project.");

            var target = AssetDatabase.LoadAssetAtPath<Shader>(
                "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesUnlit.shader");
            Assert.IsNotNull(target);
            var material = new Material(useFallback ? Shader.Find("Particles/Standard Unlit") : target);
            var rules = BridgeSettings.instance.fallbacks;
            FallbackRule rule = null;
            try
            {
                if (useFallback)
                {
                    material.SetFloat("_Mode", 2);
                    material.SetFloat("_FlipbookMode", 1);
                    rule = FallbackSuggestions.Suggest(material, target);
                    rule.alwaysUseOnWeb = true;
                    rules.Add(rule);
                }
                else
                {
                    material.EnableKeyword("_FLIPBOOKBLENDING_ON");
                    material.EnableKeyword("_NORMALMAP");
                }

                var defaultDraw = Audit.PreviewAsset(material);
                Assert.IsEmpty(defaultDraw.errors, defaultDraw.Text);
                Assert.IsNull(defaultDraw.particlePreview);

                var particleDraw = Audit.PreviewAsset(material, particles: true);
                Assert.IsEmpty(particleDraw.errors, particleDraw.Text);
                Assert.AreSame(rule, particleDraw.selectedRule);
                StringAssert.Contains("Custom Vertex Streams", particleDraw.particlePreview);
                StringAssert.Contains("UV2 and AnimBlend", particleDraw.particlePreview);
                if (!useFallback) StringAssert.Contains("Normal and Tangent", particleDraw.particlePreview);
            }
            finally
            {
                if (rule != null) rules.Remove(rule);
                Object.DestroyImmediate(material);
            }
        }
    }
}
#endif
