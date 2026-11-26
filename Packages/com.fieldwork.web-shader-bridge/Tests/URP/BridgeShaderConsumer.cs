using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Fieldwork.WebShaderBridge.Tests
{
    public sealed class BridgeShaderConsumer : ScriptableRendererFeature
    {
        public Shader effect;
        public ScriptableObject owner;
        public override void Create() {}
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData) {}
    }
}
