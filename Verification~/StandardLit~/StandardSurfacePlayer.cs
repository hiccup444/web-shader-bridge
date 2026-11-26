using System.Collections;
using System.Linq;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public class StandardSurfacePlayer : MonoBehaviour
    {
        public Renderer[] sources, references;
        public Camera view;

        IEnumerator Start()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            var frames = new Color32[sources.Length][];
            var visiblePixels = new int[sources.Length];
            var target = new RenderTexture(192, 192, 24, RenderTextureFormat.ARGB32);
            view.targetTexture = target;
            bool ok = true;
            for (int warm = 0; warm < 4; warm++) yield return new WaitForEndOfFrame();
            for (int i = 0; i < sources.Length; i++)
            {
                var source = sources[i];
                var control = references[i];
                source.enabled = true;
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                frames[i] = Pixels(target);
                source.enabled = false;
                control.enabled = true;
                var referenceMaterial = control.sharedMaterial;
                bool albedoGloss = referenceMaterial.GetFloat("_Surface") == 1 && referenceMaterial.GetFloat("_SmoothnessTextureChannel") == 1;
                int opacityFromMap = 0;
                if (albedoGloss)
                {
                    // The stock Lit asset importer clears this keyword on transparent materials.
                    referenceMaterial.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                    yield return new WaitForEndOfFrame();
                    yield return new WaitForEndOfFrame();
                    var ordinary = Pixels(target);
                    opacityFromMap = ordinary.Count(pixel => Delta(pixel, ordinary[0]) > 18);
                    referenceMaterial.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                }
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                var reference = Pixels(target);
                control.enabled = false;
                int changed = Difference(frames[i], reference);
                var material = source.sharedMaterial;
                bool state = material.shader == control.sharedMaterial.shader &&
                    Mathf.Approximately(material.GetFloat("_Smoothness"), control.sharedMaterial.GetFloat("_Smoothness")) &&
                    material.renderQueue == control.sharedMaterial.renderQueue;
                var corner = reference[0];
                int visible = reference.Count(pixel => Delta(pixel, corner) > 18);
                visiblePixels[i] = visible;
                if (albedoGloss)
                {
                    Debug.Log("STANDARD_ALBEDO_ALPHA opacityFromMap=" + opacityFromMap + " opacityFromTint=" + visible);
                    state &= material.IsKeywordEnabled("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A") && visible > 1.5f * opacityFromMap && opacityFromMap > 100;
                }
                bool same = state && changed < reference.Length / 200 && visible > reference.Length / 30;
                Debug.Log("STANDARD_CASE " + source.name + " different=" + changed + "/" + reference.Length + " visible=" + visible +
                    " background=" + frames[i][0] + "/" + corner + " state=" + state + " pass=" + same);
                ok &= same;
            }
            int gloss = Difference(frames[0], frames[1]), cutout = Difference(frames[1], frames[2]);
            int fade = Difference(frames[1], frames[3]), highlight = Difference(frames[3], frames[4]);
            Debug.Log("STANDARD_CONTROLS gloss=" + gloss + " cutout=" + cutout + " fade=" + fade + " highlights=" + highlight);
            ok &= gloss > 20 && cutout > 20 && fade > 20 && highlight > 20 && visiblePixels[2] < visiblePixels[1] * 0.8f;
            view.targetTexture = null;
            Destroy(target);
            Debug.Log("STANDARD_SURFACES " + (ok ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
#else
            yield return null;
            string[] names = { "Matte", "Glossy", "Cutout", "Fade", "Transparent", "Metallic map", "Specular map", "Fade with albedo gloss" };
            bool ok = sources != null && sources.Length == names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                var renderer = sources != null && i < sources.Length ? sources[i] : null;
                var material = renderer ? renderer.sharedMaterial : null;
                string expected = names[i] == "Specular map" ? "Standard (Specular setup)" : "Standard";
                bool matches = material && material.name == names[i] && material.shader && material.shader.name == expected;
                Debug.Log("STANDARD_ORIGINAL " + names[i] + " shader=" + (material && material.shader ? material.shader.name : "missing") + " pass=" + matches);
                ok &= matches;
            }
            Debug.Log("STANDARD_ORIGINALS " + (ok ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
            Application.Quit(ok ? 0 : 1);
#endif
        }

        static Color32[] Pixels(RenderTexture target)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            int size = target.width;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            RenderTexture.active = previous;
            texture.Apply();
            var pixels = texture.GetPixels32();
            Destroy(texture);
            return pixels;
        }

        static int Delta(Color32 a, Color32 b) => Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));

        static int Difference(Color32[] a, Color32[] b)
        {
            int count = 0;
            for (int i = 0; i < a.Length; i++) if (Delta(a[i], b[i]) > 4) count++;
            return count;
        }
    }
}
