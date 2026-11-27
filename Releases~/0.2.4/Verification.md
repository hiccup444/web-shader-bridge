# Web Shader Bridge 0.2.4

## Regression tests

On 6000.0.65f1 with URP 17.0.4, 10 of the 13 focused cases failed on 0.2.2. All 13 passed on 0.2.4.

| Case | Result on 0.2.4 |
| --- | --- |
| Shader referenced by a renderer feature | Replacing another material preserved the original variants. The player drew red and green as the keyword changed. |
| Duplicate UsePass names | For one imported slot, the last matching definition in the first supported donor subshader won. When Unity exposed two slots, both could be drawn by index. |
| Explicit full-screen pass | Resources, preloads and Dynamic Roots accepted an indexed draw. Using the same material on a mesh still required a color pass. |
| Authored fallback | The player used the raster fallback for geometry and tessellation. A genuine raster compiler error still blocked the build. |

## Full compiler matrix

| Suite | Built-in | URP 17.0.4 |
| --- | ---: | ---: |
| Shader corpus | 58/58 | 95/95 |
| Keyword matrix | 344/344 | 432/432 |
| Community shaders and explicit passes | 84/84 | 47/47 |
| Total | 486/486 | 574/574 |

All six reports ran on the release tarball. `compiler-cases.tsv` contains the 1,060 decisions and points to the original row for each.

## Player and Editor checks

- Fresh Built-in and URP installs passed 64 and 74 Edit Mode tests. Both recovered from interrupted builds, rebuilt for Web, and ran on Windows D3D11 with the original shaders. Color Cards also imported from the Git tag.
- Chrome 158.0.8127.37 and Firefox 160.0.1 ran the sample, gallery and community players. The Built-in audit matched the native player on all 42 shader cases.
- Additional projects covered HDRP 17.0.4, Addressables 2.7.6, terrain, water, particles, sprites, URP 2D lighting, blits, instancing and TextMesh Pro. Unity 6000.3.17f1 ran the gallery and Editor tests in Built-in and URP 17.3.0.

[Earlier results and corrected 0.2.2 archive](../0.2.2/Verification.md)

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.4/com.fieldwork.web-shader-bridge-0.2.4.tgz) | [Test data](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.4/Verification.zip)

Tarball SHA-256 `b75c32a3a1443c7ad8160f2e2c288a566b49ae5d3909fd37d667bb0b238efd64`
