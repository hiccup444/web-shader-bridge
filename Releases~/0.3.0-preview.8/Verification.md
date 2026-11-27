# Web Shader Bridge 0.3.0-preview.8

## Legacy and Mobile VertexLit Blended particles

Both URP replacements write more alpha into a render texture and light a coarse mesh differently near a small point light. Mobile particles used the scene fog color in both pipelines. Use a custom fallback if compositing or lighting depends on the original behavior.

| Center pixel, 8-bit channels | Built-in Legacy | Built-in Mobile | URP replacement for either |
| --- | ---: | ---: | ---: |
| Alpha after one half-transparent particle over clear alpha 64 | 64 | 96 | 160 |
| RGB with fog off or before the fog starts | 109, 21, 13 | 109, 21, 13 | 109, 21, 13 |
| RGB beyond the end of green linear fog | 0, 128, 0 | 0, 128, 0 | 0, 128, 0 |
| Red with emission and point light off | 0 | 0 | 0 |
| Red with the point light on, four-vertex quad | 0 | 0 | 128 |
| Red with the same light and a 16-by-16 grid | 47 | 47 | 128 |

Unity 6000.0.65f1 on Windows. One project rendered the Built-in shaders. A second used the approved replacements and a stock URP 17.0.4 Particles/Lit reference. The point light reached the middle of the particle but missed its corners.

Chrome 158.0.8127.37 matched all 12 replacement frames to their references in every RGBA channel. Firefox 161.0 agreed on all 32 center samples. All 19 Editor material checks passed.

[Run the tests](../../Verification~/README.md#legacy-particle-shaders) | [Tarball and test data](https://github.com/hiccup444/web-shader-bridge/releases/tag/v0.3.0-preview.8) | [Earlier Unity version checks](../0.3.0-preview.7/Verification.md)

Tarball SHA-256 `a7595f1bf14137e055761028886d26374823c4114bc56fb510f7b51d6f560b13`
