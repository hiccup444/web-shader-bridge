using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public class ProfileQualityPlayer : MonoBehaviour
    {
        public string expectedDefault, original, expectedPipeline;
        public int levels;

        void Start()
        {
            var names = QualitySettings.names;
            var pipeline = QualitySettings.GetRenderPipelineAssetAt(QualitySettings.GetQualityLevel()) ?? GraphicsSettings.defaultRenderPipeline;
            bool ok = names.Length == levels && names[QualitySettings.GetQualityLevel()] == expectedDefault &&
                !names.Contains(original) && pipeline && pipeline.name == expectedPipeline;
            Debug.Log("PROFILE_LEVELS " + string.Join(", ", names) + " default=" + names[QualitySettings.GetQualityLevel()] + " pipeline=" + pipeline);
            Debug.Log("PROFILE_QUALITY " + (ok ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
        }
    }
}
