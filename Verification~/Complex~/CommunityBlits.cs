using System;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class CommunityBlits : MonoBehaviour
    {
        public Material reference, converted;
        public Texture2D image;

        public bool Check()
        {
            const int size = 96;
            var target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            var pixels = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color32[] Draw(Material material, int index, Texture blur)
            {
                if (material) material.SetTexture("_BlurTex", blur);
                if (material) Graphics.Blit(image, target, material, index);
                else Graphics.Blit(image, target);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                return pixels.GetPixels32();
            }
            try
            {
                bool ok = converted.shader.name.StartsWith("Hidden/Fieldwork/Web/");
                foreach (int pass in new[] { 5, 6 })
                {
                    var expected = Draw(reference, pass, Texture2D.whiteTexture);
                    var actual = Draw(converted, pass, Texture2D.whiteTexture);
                    var control = pass == 5 ? Draw(null, 0, null) : Draw(reference, pass, Texture2D.blackTexture);
                    int delta = ComplexGallery.Differences(expected, actual), effect = ComplexGallery.Differences(actual, control);
                    ok &= delta < actual.Length / 1000 && effect > actual.Length / 40;
                    Debug.Log("KINO_BOKEH pass=" + pass + " changed=" + delta + " effect=" + effect + "/" + actual.Length);
                }
                return ok;
            }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); Destroy(pixels); }
        }
    }
}
