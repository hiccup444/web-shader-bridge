using System.Collections;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class SpriteLightProbe : MonoBehaviour
    {
        public SpriteRenderer sprite;
        public Behaviour redLight;
        public Behaviour blueLight;
        public Material original;
        public Material converted;
        Color32[] last;

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(1);
            bool ok = true;
            Color32[] redFrame = null;
            for (int mode = 0; mode < 3; mode++)
            {
                redLight.enabled = mode != 1; blueLight.enabled = mode != 0;
                sprite.sharedMaterial = original;
                yield return Capture(); var baseline = last;
                sprite.sharedMaterial = converted;
                yield return Capture();
                int diff = ComplexGallery.Differences(baseline, last);
                int red = 0, blue = 0, pink = 0;
                foreach (var p in last)
                {
                    if (p.r > 30 && p.r > p.b * 1.4f) red++;
                    if (p.b > 30 && p.b > p.r * 1.4f) blue++;
                    if (p.r > 230 && p.b > 230 && p.g < 30) pink++;
                }
                if (mode == 0) redFrame = last;
                int changed = ComplexGallery.Differences(redFrame, last);
                bool pass = diff < last.Length / 1000 && pink < last.Length / 500 &&
                    (mode != 0 || red > last.Length / 50) && (mode != 1 || (blue > last.Length / 50 && changed > last.Length / 10));
                ok &= pass;
                Debug.Log("SPRITE_LIGHT mode=" + mode + " delta=" + diff + " light-change=" + changed + " red=" + red + " blue=" + blue + " pixels=" + last.Length +
                    " result=" + (pass ? "pass" : "fail"));
            }
            ok &= converted.shader.name.StartsWith("Hidden/Fieldwork/Web/");
            Debug.Log("SPRITE_SUITE " + (ok ? "PASS" : "FAIL") + " " + SystemInfo.graphicsDeviceType);
        }

        IEnumerator Capture()
        {
            for (int frame = 0; frame < 4; frame++) { yield return null; yield return new WaitForEndOfFrame(); }
            last = ComplexGallery.Pixels();
        }
    }
}
