using UnityEngine;

namespace Fieldwork.WebShaderBridge
{
    public sealed class WebMaterialTable : ScriptableObject
    {
        public Material[] originals = new Material[0];
        public Material[] replacements = new Material[0];
        public ShaderVariantCollection runtimeVariants;
        public string fingerprint;

#if UNITY_WEBGL && !UNITY_EDITOR
        // Keep the shared instances alive across scene changes and Resources unloads.
        static WebMaterialTable active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Load()
        {
            active = Resources.Load<WebMaterialTable>("Fieldwork/WebMaterialTable");
            if (!active) return;
            for (int i = 0; i < active.originals.Length; i++)
            {
                var material = active.originals[i];
                var replacement = active.replacements[i];
                material.shader = replacement.shader;
                material.CopyPropertiesFromMaterial(replacement);
            }
        }
#endif
    }
}
