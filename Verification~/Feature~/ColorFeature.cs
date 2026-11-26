using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class ColorFeature : ScriptableRendererFeature
    {
        public Shader effect;
        internal static Shader activeShader;

        public override void Create() => activeShader = effect;
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData) {}
    }
}
