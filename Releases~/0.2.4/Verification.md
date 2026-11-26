# Web Shader Bridge 0.2.4

Install the [0.2.4 tarball](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.4/com.fieldwork.web-shader-bridge-0.2.4.tgz) from Unity Package Manager or use the Git URL in the [setup guide](https://github.com/hiccup444/web-shader-bridge/blob/v0.2.4/README.md).

The tarball has SHA-256 `b75c32a3a1443c7ad8160f2e2c288a566b49ae5d3909fd37d667bb0b238efd64`. All 85 files matched package tree `5d9b5baaf335431c2ae5a95326a5091b84bb7d51`. The [verification archive](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.4/Verification.zip) contains the raw compiler tables, individual decisions, Unity test results and player readbacks.

A fresh Unity project installed the published Git tag and imported Color Cards. All 85 tagged files matched the tarball. The Windows checkout used CRLF for 82 text files, and UPM added its fingerprint to the installed manifest. See the [Git installation receipt](Git-install.json).

## Reported regressions

Unity 6000.0.65f1 with URP 17.0.4 ran the same 13 focused cases on the published 0.2.2 package and this release. Ten cases failed on 0.2.2. The three passing controls covered ordinary prefab and scene rendering and a genuine GLES compiler error. All 13 passed on 0.2.4.

| Case | What Unity verified |
| --- | --- |
| Shader held by a custom renderer feature | Replacing a material preserved the directly referenced shader. The 0.2.2 WebGL player drew magenta with both keyword selections. The 0.2.4 player drew red for the default variant and green for FEATURE_TINT. The Edit Mode checks also exercised a built-in shader, inactive features and a reference back to the renderer. |
| Duplicate UsePass names | The audit resolves a named pass in the first supported donor subshader and uses the last matching definition for a single imported slot. Unity 6000.0.65f1 also exposed two individually addressable slots for one declaration. The native player drew green at index 0, red at index 1 and yellow when an ordinary Built-in mesh drew both additive passes. The keyword tests reverse which donor needs a higher target. |
| Explicit full-screen passes | A Resources material, a preloaded material and a Dynamic Root all passed an indexed full-screen draw that had no ordinary URP color pass. Reusing the material on a mesh in a prefab or scene still required a drawable color pass. A prefab whose scene instance overrode the material stayed out of that check. |
| Authored raster fallbacks | The independent WebGL player selected the authored raster fallback for geometry and tessellation. The audit agreed. A raster compiler error remained unresolved with a valid fallback present. |

Unity's named pass lookup is described in the [UsePass reference](https://docs.unity3d.com/6000.0/Documentation/Manual/SL-UsePass.html).

## Full compiler matrix

All six runs below completed against this tarball on Unity 6000.0.65f1. All 304 pinned input files from 17 upstream repositories matched their Git blob hashes. Each entry is a fixture decision for a shader and keyword selection. The community suite also records the requested pass. Compiler diagnostics include native pass information where Unity supplies it.

| Suite | Built-in | URP 17.0.4 |
| --- | ---: | ---: |
| Shader corpus | 58/58 | 95/95 |
| Keyword matrix | 344/344 | 432/432 |
| Community shaders and explicit passes | 84/84 | 47/47 |
| Total | 486/486 | 574/574 |

Across the six suites, 856 decisions kept the original, 155 verified a conversion and 21 verified a Web-only candidate. Two selected an authored raster fallback and 26 needed a fallback or a shader change.

The ZIP's top-level `compiler-cases.tsv` contains all 1,060 data rows. Each row identifies its raw report and line. The release check read the finished ZIP and compared every original field with the corresponding row. `compiler/manifest.json` records each report's digest, row counts and Unity exit code.

## Player and Editor checks

Fresh Built-in and URP projects installed the tarball and imported Color Cards. Edit Mode passed 64 tests in Built-in and 74 in URP. Both projects checked missing fallbacks, actual compiler failures, interrupted-build recovery, repeat WebGL builds and a subsequent Windows build. The Windows players reported the source shaders on Direct3D 11. The imported sample files matched their original hashes.

Chrome 158.0.8127.37 and Firefox 160.0.1 ran the sample, shader gallery and community players in both pipelines. Both galleries also built and ran on Windows. The Color Cards screenshots had separate green, blue and red regions in the expected order. The browsers ran on Windows x64. Chrome reported an NVIDIA GeForce RTX 4060 Ti through ANGLE and D3D11.

A separate Built-in WebGL player built without the bridge tested 42 shader cases, with an additional green control. The final tarball's audit matched all recorded primary and fallback selections. The duplicate-name case also measured individual pass indices and an ordinary mesh draw.

| Additional checks completed on this tarball | Configuration |
| --- | --- |
| HDRP 17.0.4 setup diagnostic | HDRP |
| Addressables 2.7.6 catalog build, catalog-only materials and browser draw | Built-in |
| Terrain, particles, sprites and water | Built-in, URP 17.0.4 |
| Published presets and runtime material variants | Built-in, URP 17.0.4 |
| Poiyomi avatar shader gallery | Built-in |
| Explicit blits and texture arrays | Built-in, URP 17.0.4 |
| URP 2D point lights and sprite normals | URP 17.0.4 |
| Instancing and material property blocks | URP 17.0.4 |
| TextMesh Pro atlas, outline and underlay | Built-in, URP 17.0.4 |
| Unity 6000.3.17f1 shader gallery and Edit Mode | Built-in (64 tests), URP 17.3.0 (74 tests) |

The first URP field Editor process exited during startup. The complete retry passed. The ZIP retains the interrupted attempt separately.

## Earlier coverage

The [corrected 0.2.2 report](../0.2.2/Verification.md) retains its original cutoff and separately records the six reports that finished on that artifact. The [0.2.1 report](../0.2.1/Verification.md) covers additional upstream comparisons, including UniVRM and lilToon. Those results belong to their respective tarballs.

The test players exercise specific materials and keyword selections. For a custom feature that creates materials at runtime, test its own pass indices and keyword changes on the target device.
