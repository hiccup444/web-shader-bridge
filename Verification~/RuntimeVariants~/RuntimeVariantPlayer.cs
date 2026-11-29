using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class RuntimeVariantPlayer : MonoBehaviour
    {
        public Material card;
        public Material mapped;
        public Material kept;

        IEnumerator Start()
        {
            yield return null;
            var pipeline = GraphicsSettings.currentRenderPipeline;
            Debug.Log("VARIANT_PIPELINE " + (pipeline ? pipeline.GetType().Name : "Built-in"));
            bool converted = Check(card, "RUNTIME_RED") && card.shader.name.StartsWith("Hidden/Fieldwork/Web/");
            var clone = new Material(mapped);
            bool fallback = Check(clone, "MAPPED_RED") && clone.shader.name == "Fixture/Fallback" && !mapped.IsKeywordEnabled("MAPPED_RED");
            Destroy(clone);
            bool original = Check(kept, "RUNTIME_RED") && kept.shader.name == "Fixture/Kept";
            var shader = Shader.Find("Fixture/Warmup");
            var runtime = shader ? new Material(shader) : null;
            bool warmup = runtime && Check(runtime, "RUNTIME_RED");
            if (runtime) Destroy(runtime);
            bool stripped = !GameObject.Find("Editor visualization");
            Debug.Log("RUNTIME_VARIANT " + (converted && fallback && original && warmup && stripped ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
        }

        static bool Check(Material material, string keyword)
        {
            bool initiallyOff = !material.IsKeywordEnabled(keyword);
            Color32 before = Draw(material);
            material.EnableKeyword(keyword);
            Color32 after = Draw(material);
            Debug.Log("VARIANT_PIXEL " + material.shader.name + " " + keyword + " initiallyOff=" + initiallyOff + " off=" + before + " on=" + after);
            return initiallyOff && before.g > 250 && before.r < 5 && before.b < 5 && after.r > 250 && after.g < 5 && after.b < 5;
        }

        static Color32 Draw(Material material)
        {
            var target = RenderTexture.GetTemporary(16, 16, 0);
            var previous = RenderTexture.active;
            var readback = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(Texture2D.whiteTexture, target, material, 0);
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(8, 8, 1, 1), 0, 0);
                return readback.GetPixel(0, 0);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Destroy(readback);
            }
        }
    }
}
