using System.Collections;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class FeaturePlayer : MonoBehaviour
    {
        public Material replaced;

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(1);
            var shader = ColorFeature.activeShader;
            bool ok = shader && replaced && replaced.shader.name == "Fieldwork/Feature/Replacement";
            if (ok)
            {
                var material = new Material(shader);
                var target = RenderTexture.GetTemporary(16, 16);
                var previous = RenderTexture.active;
                var sample = new Texture2D(1, 1);
                foreach (bool tinted in new[] { false, true })
                {
                    if (tinted) material.EnableKeyword("FEATURE_TINT");
                    Graphics.Blit(Texture2D.whiteTexture, target, material, 0);
                    RenderTexture.active = target;
                    sample.ReadPixels(new Rect(8, 8, 1, 1), 0, 0);
                    Color32 color = sample.GetPixels32()[0];
                    ok &= color.b < 5 && (tinted ? color.g > 250 && color.r < 5 : color.r > 250 && color.g < 5);
                    Debug.Log("FEATURE_PIXEL " + (tinted ? "FEATURE_TINT " : "default ") + color);
                }
                Destroy(material);
                Destroy(sample);
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
            }
            Debug.Log("FEATURE_VARIANTS " + (ok ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
        }
    }
}
