using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class PlayerProbe : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartProbe() => new GameObject("Release probe").AddComponent<PlayerProbe>();

        IEnumerator Start()
        {
            while (Application.platform == RuntimePlatform.WebGLPlayer && !SplashScreen.isFinished)
                yield return null;
            yield return null;
            var center = Resources.Load<Material>("ColorCards/Converted");
            var right = Resources.Load<Material>("ColorCards/Fallback");
            bool shared = center == GameObject.Find("Converted").GetComponent<Renderer>().sharedMaterial;
            bool web = Application.platform == RuntimePlatform.WebGLPlayer;
            bool names = web ? center.shader.name.StartsWith("Hidden/Fieldwork/Web/") && right.shader.name.EndsWith("/Original") :
                center.shader.name.EndsWith("/Restricted") && right.shader.name.EndsWith("/Desktop");
            bool colors = center.GetColor("_Tint").b > 0.9f && right.GetColor(web ? "_Color" : "_Ink").r > 0.9f;
            Debug.Log("COLOR_CARDS " + (shared && names && colors ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType +
                " " + center.shader.name + " " + right.shader.name);
            if (!web) Application.Quit(shared && names && colors ? 0 : 1);
        }
    }
}
