using System;
using System.Collections;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class BlitGallery : MonoBehaviour
    {
        public Texture2D input;
        public Texture2D noise;
        public Material[] actual;
        public Material[] reference;
        Texture2D readback;
        RenderTexture buffer;

        IEnumerator Start()
        {
            yield return null;
            const int size = 128;
            readback = new Texture2D(size, size, TextureFormat.RGBA32, false);
            buffer = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
            bool ok = true;
            for (int i = 0; i < actual.Length; i++)
            {
                Color32[] off = Draw(reference[i], i, false);
                Color32[] expected = Draw(reference[i], i, true);
                Color32[] result = Draw(actual[i], i, true);
                int changed = ComplexGallery.Differences(result, expected);
                int effect = ComplexGallery.Differences(result, off);
                bool pass = actual[i].shader.name.StartsWith("Hidden/Fieldwork/Web/") && changed < result.Length / 1000 && effect > result.Length / 30;
                ok &= pass;
                Debug.Log("BLIT " + reference[i].shader.name + " delta=" + changed + " effect=" + effect + "/" + result.Length + " result=" + (pass ? "pass" : "fail"));
            }
            RenderTexture.ReleaseTemporary(buffer);
            Destroy(readback);
            Debug.Log("BLIT_SUITE " + (ok ? "PASS" : "FAIL") + " " + SystemInfo.graphicsDeviceType);
        }

        Color32[] Draw(Material material, int index, bool effect)
        {
            if (index == 0)
            {
                material.SetVector("_ScanLineJitter", new Vector4(effect ? .2f : 0, .15f, 0, 0));
                material.SetVector("_ColorDrift", new Vector4(effect ? .15f : 0, 1, 0, 0));
                material.SetVector("_VerticalJump", Vector4.zero);
                material.SetFloat("_HorizontalShake", 0);
            }
            else if (index == 1)
            {
                material.SetTexture("_NoiseTex", noise);
                material.SetTexture("_TrashTex", noise);
                material.SetFloat("_Intensity", effect ? .85f : 0);
            }
            else material.SetFloat("_Slice", effect ? 1 : 0);
            var previous = RenderTexture.active;
            Graphics.Blit(input, buffer, material, 0);
            RenderTexture.active = buffer;
            readback.ReadPixels(new Rect(0, 0, buffer.width, buffer.height), 0, 0, false);
            var pixels = readback.GetPixels32();
            RenderTexture.active = previous;
            return pixels;
        }
    }
}
