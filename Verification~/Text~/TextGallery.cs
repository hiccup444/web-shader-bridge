using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class TextGallery : MonoBehaviour
    {
        public TextMeshProUGUI label;
        public Material[] reference, converted;
        public Material control;

        IEnumerator Start()
        {
            Time.timeScale = 0;
            while (!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            yield return new WaitForSecondsRealtime(2);
            bool ok = true;
            for (int i = 0; i < reference.Length; i++)
            {
                yield return Show(reference[i]);
                var original = ComplexGallery.Pixels();
                yield return Show(converted[i]);
                var actual = ComplexGallery.Pixels();
                int changed = ComplexGallery.Differences(original, actual);
                int lit = actual.Count(p => p.r > 48 || p.g > 48 || p.b > 48);
                int baseline = original.Count(p => p.r > 48 || p.g > 48 || p.b > 48);
                ok &= changed < actual.Length / 1000 && lit > 1000 && converted[i].shader.name.StartsWith("Hidden/Fieldwork/Web/");
                Debug.Log("TEXT ATLAS " + reference[i].shader.name + " changed=" + changed + "/" + actual.Length + " lit=" + lit + " reference=" + baseline);
                if (i != 0) continue;
                yield return Show(control);
                int difference = ComplexGallery.Differences(original, ComplexGallery.Pixels());
                ok &= difference > 1000;
                Debug.Log("TEXT CONTROL changed=" + difference);
            }
            Debug.Log("TEXT_GALLERY " + (ok ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
        }

        IEnumerator Show(Material material)
        {
            label.fontSharedMaterial = material;
            label.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();
            for (int i = 0; i < 5; i++) yield return null;
            yield return new WaitForEndOfFrame();
        }
    }
}
