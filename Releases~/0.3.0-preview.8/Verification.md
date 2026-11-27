# Web Shader Bridge 0.3.0-preview.8

## Legacy and Mobile VertexLit Blended particles

The suggested URP replacements change destination alpha and how a small point light falls across a particle. Mobile fog took the scene color in both pipelines on the tested Web players. Use a custom fallback if the effect needs the original alpha or lighting.

| Center pixel, 8-bit channels | Built-in Legacy | Built-in Mobile | URP replacement for either |
| --- | ---: | ---: | ---: |
| Alpha after one half-transparent particle over clear alpha 64 | 64 | 96 | 160 |
| RGB with fog off or before the fog starts | 109, 21, 13 | 109, 21, 13 | 109, 21, 13 |
| RGB beyond the end of green linear fog | 0, 128, 0 | 0, 128, 0 | 0, 128, 0 |
| Red with emission and point light off | 0 | 0 | 0 |
| Red with the point light on, four-vertex quad | 0 | 0 | 128 |
| Red with the same light and a 16-by-16 grid | 47 | 47 | 128 |

Both WebGL 2 players used Unity 6000.0.65f1 on Windows. One clean project drew the original shaders in Built-in without the bridge. A second installed the preview.8 tarball with URP 17.0.4, accepted the two suggested Web replacements and drew an independently configured stock Particles/Lit material as a control. Chrome 158.0.8127.37 and Firefox 161.0 agreed on every center sample.

The scene draws one mesh particle into an RGBA render texture. An orthographic camera keeps the particle the same size near and far. The point light reaches the middle of the quad but none of its four corners. Subdividing the quad gives the original vertex shaders a lit center vertex. The URP renderer uses per-pixel additional lights.

Chrome captured 13 Built-in and 19 URP frames at 64 by 64 pixels. Across the 12 replacement-to-reference comparisons, the largest difference anywhere in RGBA was zero. Firefox checked the same 32 center samples. The archive includes all 32 Chrome PNGs, frame checksums, browser logs, per-browser results and the 19 passing Editor material checks.

## Package and earlier runs

The tarball contains 104 files. SHA-256 is `a7595f1bf14137e055761028886d26374823c4114bc56fb510f7b51d6f560b13`. The Git install receipt in the evidence archive records the resolved tag, package contents and Color Cards sample import.

The [preview.7 report](../0.3.0-preview.7/Verification.md) covers later Unity 6 Editors and Windows players. The [preview.4 report](../0.3.0-preview.4/Verification.md) covers the broader compiler and build matrix. Those runs used their respective release tarballs.

[Run the scene tests](../../Verification~/README.md#legacy-particle-shaders) | [Download the tarball and evidence](https://github.com/hiccup444/web-shader-bridge/releases/tag/v0.3.0-preview.8)
