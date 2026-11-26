# Web Shader Bridge 0.3.0-preview.2

Tested the [UPM tarball](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.2/com.fieldwork.web-shader-bridge-0.3.0-preview.2.tgz) with SHA-256 `19a4ed674376ab07fd659dca1a7c7d18a08c59faafb2bdf36041a317a1f72214`. Its 97 files matched Git package tree `f85d6d1024b52465b32880f357b33102bbb0c874`. The [evidence archive](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.2/Verification.zip) includes the individual compiler decisions, Editor tests, source hashes, profile assignments and browser readbacks.

A separate fresh project installed the documented Git URL at `v0.3.0-preview.2`, resolved commit `822b05a681ba5f34ede607eb923f158c4880dc02` and imported Color Cards. The Git installation receipt records Unity's manifest fingerprint and Windows line-ending normalization.

## Standard to URP/Lit

Unity 6000.0.65f1 with URP 17.0.4 prepared eight Built-in Standard materials. Each generated material was drawn on the same sphere as a separately configured stock URP/Lit reference. Chrome and Firefox compared 192 by 192 RGB frames. The table counts pixels whose largest channel difference exceeded four. The test also required visible geometry, holes in the cutout, a matte-to-gloss change and a highlight difference between Fade and Transparent.

| Material | Chrome differing pixels | Firefox differing pixels |
| --- | ---: | ---: |
| Matte | 0/36864 | 0/36864 |
| Glossy | 0/36864 | 0/36864 |
| Cutout | 0/36864 | 0/36864 |
| Fade | 0/36864 | 0/36864 |
| Transparent | 0/36864 | 0/36864 |
| Metallic map | 0/36864 | 0/36864 |
| Specular map | 0/36864 | 0/36864 |
| Fade with albedo gloss | 0/36864 | 0/36864 |

The following Windows D3D11 player used the original Standard shaders. The original and reference material files kept their pre-scan hashes through both builds. URP and Built-in have different lighting models. These comparisons measure the approved URP replacement against the intended URP surface state and appearance.

## Rendering settings and Build Profiles

The Edit Mode tests distinguish Forward+ with additional light shadows from Forward, Deferred and Forward+ without those shadows. The window shows both workarounds above optional speedups. The profile fixtures applied both workarounds and checked the copied renderer and shadow settings. These tests exercise detection and repair. Unity's original Chrome reports document the browser symptoms. [UUM-79248](https://issuetracker.unity.com/issues/22047) and [UUM-111609](https://issuetracker.unity3d.com/issues/urp-slash-lit-and-urp-slash-simple-lit-and-shaders-based-on-these-do-not-render-in-webgl-player).

| Editor and URP | Quality checks |
| --- | --- |
| 6000.0.65f1 and URP 17.0.4 | Repaired the Web platform level inherited by Build Profiles, applied a second repair to the same level and reopened the project. Desktop kept its assignments. |
| 6000.3.17f1 and URP 17.3.0 | Replaced the active Web profile's selected level and default, preserved its list order and built through that profile. Chrome read the two selected levels, repaired default and copied pipeline from the player. A separate run checked a non-default level, an empty override, an explicitly shared desktop level and a read-only profile. |

The Editor workflow also exercised Prepare for Web, fallback review, acceptance and Unity's normal build validator. The archive includes a capture of the Rendering settings tab from the running Unity Editor.

## Regression matrix

| Unity 6000.0.65f1 | Built-in | URP 17.0.4 |
| --- | ---: | ---: |
| Shader corpus | 58/58 | 95/95 |
| Keyword combinations | 344/344 | 432/432 |
| Community shaders and explicit passes | 84/84 | 47/47 |
| Edit Mode tests in clean tarball installs | 70/70 | 95/95 |

The original tagged report contained 226 completed compiler decisions. This verification finishes all 1,060 on the same tarball. The earlier 226 rows are preserved under `historical/preview2-cutoff` and counted once in the completed matrix. The archive includes `compiler-cases.tsv`, six raw reports and their source-row references. Both clean installs built Color Cards for WebGL 2, ran it in Chrome and Firefox, repeated the build, recovered from an interrupted build and built the Windows player. The gallery and community fixtures reused existing scenes and build caches, installed the release tarball and rebuilt their players.

The release exercised all 58 official Shader Graph sample assets, the 13 focused build regressions, the 42-case native shader comparison, duplicate UsePass donors and the direct-shader URP renderer feature. Supplemental projects covered HDRP detection, an external Addressables catalog, terrain, water, particles, sprites, instancing, property blocks, explicit blits, texture arrays, material presets, avatars and TextMesh Pro. The secondary galleries used Unity 6000.3.17f1 with Built-in and URP 17.3.0. Each project's actions and source checks are recorded in `build-verification.json`. Chrome 158.0.8127.37 and Firefox 160.0.1 ran on Windows.

## Earlier results

The published preview 1 failed the initial seven-material Chrome comparison and all eight cases in the final fixture. Its profile editor also refused the active quality override on Unity 6.3. These reproductions are archived separately under `historical/preview-1`. During development the first screen-readback fixture also captured a startup frame and its first cutout pattern barely exposed the background from the camera angle. The release test uses an offscreen render target, a checker mask and an explicit cutout coverage control. The superseded development package and partial runs are excluded from the release counts.

See the [preview 1 verification](../0.3.0-preview.1/Verification.md) for its separate release results.
