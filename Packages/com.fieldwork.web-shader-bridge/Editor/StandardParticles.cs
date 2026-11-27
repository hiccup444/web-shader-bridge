using System;
using UnityEditor;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal static class StandardParticles
    {
        const string Folder = "Packages/com.unity.render-pipelines.universal/Shaders/Particles/";
        const string Lit = Folder + "ParticlesLit.shader";
        const string Unlit = Folder + "ParticlesUnlit.shader";
        static readonly string[] Modes = { "Opaque", "Cutout", "Fade", "Premultiplied", "Additive", "Subtractive", "Multiply" };

        internal static bool StockTarget(string path) => path == Lit || path == Unlit || path == Folder + "ParticlesSimpleLit.shader";

        internal static bool IsVertexLit(Material source) => FallbackSuggestions.BuiltInMaterial(source) &&
            (source.shader.name == "Legacy Shaders/Particles/VertexLit Blended" || source.shader.name == "Mobile/Particles/VertexLit Blended");

        internal static float Mode(Material source) => IsVertexLit(source) ? 2 : source.GetFloat("_Mode");

        internal static bool IsSource(Material source) => FallbackSuggestions.BuiltInMaterial(source) &&
            (source.shader.name == "Particles/Standard Surface" || source.shader.name == "Particles/Standard Unlit" || IsVertexLit(source));

        internal static bool Supports(Material source, Shader target)
        {
            if (!target || !IsSource(source)) return false;
            string path = AssetDatabase.GetAssetPath(target);
            return (source.shader.name == "Particles/Standard Surface" || IsVertexLit(source)) && path == Lit ||
                   source.shader.name == "Particles/Standard Unlit" && path == Unlit;
        }

        internal static bool ValidMode(Material source)
        {
            float mode = Mode(source);
            return mode >= 0 && mode < Modes.Length && mode == (int)mode;
        }

        internal static string Description(Material source)
        {
            if (!ValidMode(source))
                return "This particle blend needs a custom Web replacement. Choose a shader with the same blend operation.";
            if (IsVertexLit(source))
            {
                string lighting = "Keeps alpha blending, two-sided rendering and textured emission. URP shades these particles per pixel.";
                string fog = source.shader.name == "Mobile/Particles/VertexLit Blended" ? " Check the fog color in your Web player." : "";
                return lighting + " Use a custom particle shader if compositing needs the original output alpha." + fog + TextureWarning(source);
            }
            string text = Modes[(int)source.GetFloat("_Mode")] + " particles.";
            if (source.GetFloat("_FlipbookMode") != 0) text += " Keeps flipbook blending.";
            if (source.GetFloat("_SoftParticlesEnabled") != 0 && source.GetFloat("_Mode") >= 2) text += " Soft edges need the camera depth texture.";
            if (source.GetFloat("_DistortionEnabled") != 0 && source.GetFloat("_Mode") >= 2) text += " Distortion needs the camera opaque texture.";
            text += TextureWarning(source);
            int mode = (int)source.GetFloat("_Mode");
            if (source.shader.name == "Particles/Standard Unlit" && mode == 6 && source.GetFloat("_CameraFadingEnabled") != 0)
                text += " URP Multiply can hide the camera fade. Use a custom shader if the effect needs it.";
            else if (mode == 3 && (source.GetFloat("_SoftParticlesEnabled") != 0 || source.GetFloat("_CameraFadingEnabled") != 0))
                text += " Check the premultiplied fade in the player.";
            return text;
        }

        static string TextureWarning(Material source) =>
            source.GetTextureScale("_MainTex") != Vector2.one || source.GetTextureOffset("_MainTex") != Vector2.zero
                ? " Stock URP particles use emitter UVs. Choose a custom shader to keep material tiling and offset." : "";

        internal static void SetInputs(Material source, Material target)
        {
            if (!Supports(source, target.shader) || !ValidMode(source))
                throw new ArgumentException("Choose a supported Standard particle blend or a custom Web replacement for " + source.name + ".");
            int mode = (int)Mode(source);
            target.SetFloat("_Surface", mode >= 2 ? 1 : 0);
            target.SetFloat("_AlphaClip", mode == 1 ? 1 : 0);
            target.SetFloat("_Blend", mode switch { 3 => 1, 4 or 5 => 2, 6 => 3, _ => 0 });
            target.SetFloat("_BlendOp", (int)(mode == 5 ? UnityEngine.Rendering.BlendOp.ReverseSubtract : UnityEngine.Rendering.BlendOp.Add));
            if (target.HasProperty("_BlendModePreserveSpecular")) target.SetFloat("_BlendModePreserveSpecular", 0);
            if (IsVertexLit(source))
            {
                target.SetFloat("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                target.SetFloat("_Smoothness", 0);
                return;
            }
            target.SetFloat("_FlipbookBlending", source.GetFloat("_FlipbookMode"));
            if (target.HasProperty("_Smoothness")) target.SetFloat("_Smoothness", source.GetFloat("_Glossiness"));
        }

        internal static void Validate(Material source, Material target)
        {
            string inspector = AssetDatabase.GetAssetPath(target.shader) == Lit ? "ParticlesLitShader" : "ParticlesUnlitShader";
            var type = Type.GetType("UnityEditor.Rendering.Universal.ShaderGUI." + inspector + ", Unity.RenderPipelines.Universal.Editor");
            if (type == null) throw new InvalidOperationException("Install the URP particle material inspector to prepare this replacement.");
            bool emission = IsVertexLit(source) ? target.GetColor("_EmissionColor").maxColorComponent > 0 : source.GetFloat("_EmissionEnabled") > 0;
            // URP revalidates emission when it imports the material.
            target.globalIlluminationFlags = emission ? MaterialGlobalIlluminationFlags.BakedEmissive : MaterialGlobalIlluminationFlags.None;
            ((ShaderGUI)Activator.CreateInstance(type, true)).ValidateMaterial(target);
            target.SetKeyword(target.shader.keywordSpace.FindKeyword("_EMISSION"), emission);
            if (source.rawRenderQueue >= 0) target.renderQueue = source.rawRenderQueue;
        }
    }
}
