using System.Collections;
using System.Linq;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public class DecalPlayer : MonoBehaviour
    {
        public Camera view;
        public int projectorLayer;
        public bool verifySharedShader;
        public int originalLayer;

        IEnumerator Start()
        {
            var target = new RenderTexture(96, 96, 24, RenderTextureFormat.ARGB32);
            view.targetTexture = target;
            int originalMask = view.cullingMask;
            view.cullingMask = originalMask & ~(1 << projectorLayer);
            for (int i = 0; i < 6; i++) yield return new WaitForEndOfFrame();
            var plain = Pixels(target);
            view.cullingMask = originalMask;
            for (int i = 0; i < 6; i++) yield return new WaitForEndOfFrame();
            var drawn = Pixels(target);
            view.cullingMask &= ~(1 << projectorLayer);
            for (int i = 0; i < 4; i++) yield return new WaitForEndOfFrame();
            var hidden = Pixels(target);
            int changed = 0, returned = 0;
            for (int i = 0; i < drawn.Length; i++)
            {
                Color32 p = drawn[i], q = plain[i];
                if (p.g > p.r + 50 && p.g > p.b + 35 && Mathf.Abs(q.g - q.r) < 12 && Mathf.Abs(q.g - q.b) < 12) changed++;
                if (Mathf.Abs(q.r - hidden[i].r) > 4 || Mathf.Abs(q.g - hidden[i].g) > 4 || Mathf.Abs(q.b - hidden[i].b) > 4) returned++;
            }
            int covered = plain.Count(p => p.r > 35 && p.g > 35 && p.b > 35);
            Debug.Log("DECAL_PIXELS colored=" + changed + " visibleFloor=" + covered + " changedAfterHide=" + returned +
                " center=" + plain[48 * 96 + 48] + "/" + drawn[48 * 96 + 48]);
            bool ok = covered > 4000 && changed > 300 && changed < covered && returned < 12;
            if (verifySharedShader)
            {
                int Blue(Color32[] frame) => frame.Count(p => p.b > p.g + 60 && p.b > p.r + 80);
                int blue = Blue(hidden);
                view.cullingMask &= ~(1 << originalLayer);
                for (int i = 0; i < 5; i++) yield return new WaitForEndOfFrame();
                int without = Blue(Pixels(target));
                Debug.Log("DECAL_VARIANT_PIXELS blueOriginal=" + blue + " afterHide=" + without + " greenReplacement=" + changed);
                Debug.Log("DECAL_VARIANTS " + (ok && blue > 100 && without < 10 ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
            }
            else Debug.Log("DECAL_PROJECTOR " + (ok ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
            view.cullingMask = originalMask;
            view.targetTexture = null;
            Destroy(target);
        }

        static Color32[] Pixels(RenderTexture target)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            var pixels = image.GetPixels32();
            Destroy(image);
            return pixels;
        }
    }
}
