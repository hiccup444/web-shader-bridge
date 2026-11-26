using System.Collections;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public class WebMaterialPair : MonoBehaviour
    {
        public Renderer reviewed;
        public Renderer reference;
        public Camera view;

        IEnumerator Start()
        {
            yield return null;
            yield return new WaitForEndOfFrame();
#if UNITY_WEBGL && !UNITY_EDITOR
            var original = reviewed.sharedMaterial;
            var control = reference.sharedMaterial;
            var left = Sample(reviewed.transform.position);
            var right = Sample(reference.transform.position);
            Debug.Log("MATERIAL_PAIR_PIXELS " + left + " / " + right);
            bool sameColor = Mathf.Abs(left.r - right.r) < 5 && Mathf.Abs(left.g - right.g) < 5 && Mathf.Abs(left.b - right.b) < 5;
            bool passed = original.shader == control.shader && original.shader.name == "Universal Render Pipeline/Lit" &&
                original.GetColor("_BaseColor") == control.GetColor("_BaseColor") && sameColor && right.g > 30 && right.b > 50;
            Debug.Log("MATERIAL_PAIR " + (passed ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
#else
            bool passed = reviewed.sharedMaterial.shader.name == "Studio/Glass Refraction";
            Debug.Log("MATERIAL_PAIR_ORIGINAL " + (passed ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
            Application.Quit(passed ? 0 : 1);
#endif
        }

        Color32 Sample(Vector3 position)
        {
            var pixel = view.WorldToScreenPoint(position);
            var texture = new Texture2D(1, 1, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(Mathf.Floor(pixel.x), Mathf.Floor(pixel.y), 1, 1), 0, 0);
            texture.Apply();
            Color32 result = texture.GetPixel(0, 0);
            Destroy(texture);
            return result;
        }
    }
}
