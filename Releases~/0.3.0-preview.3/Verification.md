# Web Shader Bridge 0.3.0-preview.3

Tested the [UPM tarball](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.3/com.fieldwork.web-shader-bridge-0.3.0-preview.3.tgz) with SHA-256 `5f87c1585160145d0248391f51347dad8c11e379b3f5af12af889d8e7a633280`. All 97 package files match Git tree `e7091a9ca91db89d10bf2bed42d0484cb6a4c52a`. The [evidence archive](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.3/Verification.zip) includes the individual compiler results, browser readbacks, Editor tests and source checks.

A fresh Unity project installed the README's Git URL at `v0.3.0-preview.3`, resolved commit `2bcb9687fdead4132688b6cd246d14bdc98d3fae` and imported the Color Cards sample.

## Projectors and camera textures

A stock URP Screen Space decal rendered before the bridge was installed. The same material rendered after installation. A second scene used two projectors that shared a shader. Only the material with the broken keyword combination needed a replacement. The browser test hid the retained projector and checked that its blue pixels disappeared while the green replacement stayed visible.

| Unity and URP | Browser | Native green pixels | Green with bridge | Retained blue pixels | Blue after hiding | Green replacement |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 6000.0.65f1 / 17.0.4 | Chrome | 1600 | 1600 | 288 | 0 | 1600 |
| 6000.0.65f1 / 17.0.4 | Firefox | 1600 | 1600 | 288 | 0 | 1600 |
| 6000.3.17f1 / 17.3.0 | Chrome | 1600 | 1600 | 288 | 0 | 1600 |
| 6000.3.17f1 / 17.3.0 | Firefox | 1600 | 1600 | 288 | 0 | 1600 |

The two Editor runs recorded 29 and 29 projector and depth checks. Cases cover three normal-blend settings, the pass name and LightMode tag, shared mesh and projector materials, disabled features, camera masks, runtime prefab registration and changing DBuffer to Screen Space for Web. The quality repair preserved the original renderer and feature.

Both browsers sampled a moving object under six depth configurations with Render Graph and again with Compatibility Mode. These include Screen Space decals, SSAO, zero-intensity SSAO, an early or late Full Screen pass, and a renderer without a depth provider. Unity 6.3 requires the Web target's `URP_COMPATIBILITY_MODE` scripting define for the compatibility run. Its first fixture stopped at compilation before running any cases. The archive records that attempt and the completed rerun separately.

Unity 6.0 tested all 58 official Shader Graph sample assets, including a run with missing shared subgraphs. Another 10 cases checked a sample-derived graph across mesh and renderer-feature draws, multiple cameras, explicit passes and authored fallbacks. Earlier preview.2 failed 8 of those cases and rejected the working stock projector. Those results are in `historical/preview2/`.

## Regression matrix

| Unity 6000.0.65f1 | Built-in | URP 17.0.4 |
| --- | ---: | ---: |
| Shader corpus | 58/58 | 95/95 |
| Keyword combinations | 344/344 | 432/432 |
| Community shaders and passes | 84/84 | 47/47 |
| Edit Mode tests in clean tarball installs | 73/73 | 99/99 |

All 1,060 compiler results were rerun on this tarball. Each row in `compiler-cases.tsv` links to the original report and row. All six source tables matched their recorded hashes and expected outcomes, including cases that need a fallback or a Web-only copy. The HDRP and focused suites exercise hard build errors separately.

Both fresh projects imported Color Cards, built and rendered in Chrome and Firefox, repeated the Web build, recovered after the Editor was terminated during a Web build, and built a Windows player using the original shaders. The gallery and community projects reused prepared scenes, installed this tarball and rebuilt. The archive lists which inputs and source hashes each fixture checked.

Eight Built-in Standard materials were compared with independently configured URP/Lit references at 192 by 192 pixels in Chrome and Firefox. At most 0 pixels per pair differed by more than four channel levels. The cases cover matte, glossy, cutout, fade, transparent highlights, metallic and specular maps, and albedo-alpha gloss. The following Windows player confirmed its original Standard shaders.

The remaining runs include 13 focused Edit Mode regression tests of build behavior, a 42-case native shader comparison, duplicate UsePass names, direct shader references in a URP renderer feature and 15 supplemental projects. These cover HDRP detection, an external Addressables catalog, rendering existing particle effects, terrain, water, sprites, instancing, blits and TextMesh Pro. The Unity 6.3 galleries used 6000.3.17f1 and URP 17.3.0. Its Build Profile fixture exercised explicit Web quality overrides, a profile build and a Chrome readback. Browser versions were Chrome 158.0.8127.37 and Firefox 160.0.1 on Windows.

Custom renderer features can provide camera textures at other times. Confirm those providers for the relevant camera and material after testing them in your own player. Register dynamically loaded assets before scanning. See the [compatibility matrix](../../Packages/com.fieldwork.web-shader-bridge/Documentation~/Compatibility.md) for build coverage and the [previous release report](../0.3.0-preview.2/Verification.md) for earlier results.
