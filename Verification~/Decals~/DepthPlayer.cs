using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Fieldwork.WebShaderBridge.Verification
{
    public class DepthPlayer : MonoBehaviour
    {
        public bool compatibility;
        public Camera view;
        public Transform occluder;

        IEnumerator Start()
        {
            var target = new RenderTexture(96, 96, 24, RenderTextureFormat.ARGB32);
            view.targetTexture = target;
            var data = view.GetUniversalAdditionalCameraData();
            string[] modes = { "No feature", "Screen Space decals", "SSAO", "Zero intensity SSAO", "Late full screen", "Early full screen" };
            bool success = true;
            for (int i = 0; i < modes.Length; i++)
            {
                data.SetRenderer(i);
                for (int frame = 0; frame < 8; frame++)
                {
                    occluder.position = new Vector3((frame + i) % 2 == 0 ? -.78f : .78f, 0, 0);
                    yield return new WaitForEndOfFrame();
                }
                var previous = RenderTexture.active;
                RenderTexture.active = target;
                var image = new Texture2D(96, 96, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 96, 96), 0, 0);
                image.Apply();
                RenderTexture.active = previous;
                var pixels = image.GetPixels32();
                int hot = pixels.Count(p => p.g > p.b + 80);
                int empty = pixels.Count(p => p.b > p.g + 80);
                var spot = view.WorldToViewportPoint(occluder.position);
                int index = Mathf.RoundToInt(spot.y * 95) * 96 + Mathf.RoundToInt(spot.x * 95);
                int opposite = Mathf.RoundToInt(spot.y * 95) * 96 + Mathf.RoundToInt((1 - spot.x) * 95);
                bool validDepth = pixels[opposite].b > pixels[opposite].g + 80 && hot > 200 && hot < 3400 && empty > 4000 && pixels[index].g > pixels[index].b + 80;
                bool expected = i == 1 || i == 2 || i == 5 || i == 4 && !compatibility;
                bool ok = hot + empty > 8500 && validDepth == expected;
                Debug.Log("DEPTH_SOURCE " + modes[i] + " expected=" + expected + " observed=" + validDepth + " near=" + hot + " far=" + empty + " spot=" + pixels[index]);
                success &= ok;
                Destroy(image);
            }
            Debug.Log("DEPTH_SOURCES " + (success ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
            view.targetTexture = null;
            Destroy(target);
        }
    }
}
