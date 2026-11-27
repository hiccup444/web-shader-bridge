# Web Shader Bridge 0.3.0-preview.2

## Standard to URP/Lit

Eight materials covered matte, glossy, cutout, fade, transparent, metallic map, specular map and albedo-alpha gloss. On 6000.0.65f1 with URP 17.0.4, each matched a stock URP/Lit reference in Chrome and Firefox. Across each 192 by 192 RGB frame, zero pixels differed by more than four channel levels. Windows D3D11 used the original Standard shaders.

## Rendering settings and Build Profiles

On 6000.0.65f1 the Web quality repair preserved desktop assignments after reopening the project. On 6000.3.17f1 with URP 17.3.0, the active profile kept its quality order and used the repaired default in Chrome. The tests covered both Forward+ workarounds. Unity tracks the browser symptoms in [UUM-79248](https://issuetracker.unity.com/issues/22047) and [UUM-111609](https://issuetracker.unity.com/issues/13594).

## Regression matrix

| Unity 6000.0.65f1 | Built-in | URP 17.0.4 |
| --- | ---: | ---: |
| Shader corpus | 58/58 | 95/95 |
| Keyword combinations | 344/344 | 432/432 |
| Community shaders and explicit passes | 84/84 | 47/47 |
| Edit Mode tests in clean tarball installs | 70/70 | 95/95 |

The first report recorded 226 compiler decisions. The completed runs on the same tarball cover 1,060. The archive retains the first 226 under `historical/preview2-cutoff`.

Both pipelines passed sample, repeat-build, interrupted-build and Windows checks. Other runs covered 58 Shader Graph examples, 13 build regressions, 42 native shader cases, Addressables and HDRP. The earlier preview.1 failed the eight-material comparison and refused the Unity 6.3 profile override.

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.2/com.fieldwork.web-shader-bridge-0.3.0-preview.2.tgz) | [Test data](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.2/Verification.zip)

Tarball SHA-256 `19a4ed674376ab07fd659dca1a7c7d18a08c59faafb2bdf36041a317a1f72214`
