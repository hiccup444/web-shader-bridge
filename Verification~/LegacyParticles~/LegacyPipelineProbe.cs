using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class LegacyPipelineProbe : MonoBehaviour
    {
        public string stage;

        IEnumerator Start()
        {
            yield return new WaitForEndOfFrame();
            var pipeline = RenderPipelineManager.currentPipeline;
            Debug.Log("LEGACY_PLAYER " + stage + " pipeline=" + pipeline?.GetType().FullName + " api=" + SystemInfo.graphicsDeviceType);
        }
    }
}
