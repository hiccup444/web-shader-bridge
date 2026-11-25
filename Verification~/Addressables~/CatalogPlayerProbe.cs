using System.Collections;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class CatalogPlayerProbe : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartProbe() => new GameObject("Catalog probe").AddComponent<CatalogPlayerProbe>();

        IEnumerator Start()
        {
            var original = Addressables.LoadAssetAsync<Material>("catalog-card");
            var compatible = Addressables.LoadAssetAsync<Material>("catalog-web-card");
            yield return original;
            yield return compatible;
            bool ok = original.Status == AsyncOperationStatus.Succeeded && compatible.Status == AsyncOperationStatus.Succeeded;
            if (ok)
            {
                var material = compatible.Result;
                var target = RenderTexture.GetTemporary(16, 16, 0);
                var previous = RenderTexture.active;
                var pixels = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                try
                {
                    Graphics.Blit(Texture2D.whiteTexture, target, material, 0);
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(8, 8, 1, 1), 0, 0);
                    Color pixel = pixels.GetPixel(0, 0);
                    ok = original.Result.shader.name == "Fieldwork/Color Cards/Desktop" &&
                        material.shader.name == "Fieldwork/Color Cards/Original" && pixel.g > .9f && pixel.r < .1f && pixel.b < .1f;
                    Debug.Log("CATALOG MATERIALS " + original.Result.shader.name + " / " + material.shader.name + " " + pixel);
                }
                finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); Destroy(pixels); }
            }
            Debug.Log("ADDRESSABLE_WEB " + (ok ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
            Addressables.Release(original);
            Addressables.Release(compatible);
        }
    }
}
