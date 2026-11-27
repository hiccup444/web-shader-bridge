# Web Shader Bridge 0.3.0-preview.6

## Legacy materials in URP

| Original shader | Suggested Web shader | Settings checked |
| --- | --- | --- |
| Legacy Shaders/Transparent/Diffuse | URP/Simple Lit | Alpha blending, depth writes off, texture tiling, offset and tint |
| Legacy Shaders/Transparent/Cutout/Diffuse | URP/Simple Lit | Alpha cutoff, depth writes on, texture tiling, offset and a custom render queue |
| Legacy Shaders/Particles/VertexLit Blended | URP/Particles/Lit | Two-sided alpha blending, textured emission and queue |
| Mobile/Particles/VertexLit Blended | URP/Particles/Lit | Two-sided alpha blending, textured emission and a custom queue |

On Unity 6000.0.65f1 / URP 17.0.4, all four replacements matched their stock URP references in Chrome and Firefox within four RGB levels. Windows kept the original materials. An older opaque fade rule upgraded correctly. A conflicting cutout override needed manual review. Legacy Transparent/Specular still needs a custom fallback.

Both 6000.0.65f1 / URP 17.0.4 and 6000.3.17f1 / URP 17.3.0 passed 117 Edit Mode tests. The latter also ran both particle comparisons and the Windows originals check. A clean Built-in project passed 73 Edit Mode tests, rendered Color Cards in Chrome, rebuilt for Web and ran on Windows D3D11. All 1,060 compiler decisions matched.

[Current install](../../../README.md#quick-start) | [Later alpha, fog and lighting tests](../../../Releases~/0.3.0-preview.8/Verification.md)

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.6/com.fieldwork.web-shader-bridge-0.3.0-preview.6-3b2f864ed452.tgz) | [Test data](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.6/Evidence.zip)

Tarball SHA-256 `c9d38e0fe82e7860c94433115d6e3a4a3b296b532e10b9d41ea423b50e9d4ec0`
