# Web Shader Bridge 0.3.0-preview.1

The [preview tarball](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.1/com.fieldwork.web-shader-bridge-0.3.0-preview.1.tgz) has SHA-256 `430c26120c85b84d7494e7f83ba43424b8169c0e454e9709562c2151e1202e48`. All 97 files matched Git package tree `0baad02b2c376b6cd54354d668a6635b7cce0c03`. The [evidence archive](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.1/Verification.zip) contains the individual compiler results, both Shader Graph sample runs, Editor test cases and player readbacks.

A fresh Unity 6000.0.65f1 project installed the published Git URL and imported Color Cards. All 97 files at the tag matched the tarball. Unity installed 95 text files with Windows line endings and added its fingerprint to the package manifest. See the [Git installation receipt](Git-install.json).

## Material review window

In a fresh URP project on Unity 6000.0.65f1, the Editor window opened on Materials. Prepare for Web checked the sample and showed a glass material using GrabPass. Review URP/Lit replacement opened the property mapping. Use URP/Lit on Web saved the reviewed plan. The build validator accepted its two renderer-list conversions and the chosen fallback. Chrome and Firefox rendered the reviewed material beside a stock URP/Lit reference and checked their colors. The following Windows player used the original glass shader. The source material and shader retained their original hashes. The archive includes screenshots of the material card, replacement review and ready state.

A separate fresh project enabled Opaque Texture on a Web-only copy of a shared quality level. It then changed the Web renderer's depth copy mode. The test checked desktop quality indices and pipeline assignments, the source pipeline value and the original renderer bytes.

## Official Shader Graph samples

Unity 6000.0.65f1, URP 17.0.4 and Shader Graph 17.0.4 audited all 29 Feature Examples and all 29 Production Ready Shaders. The first run omitted the two common sample dependencies. 41 graphs reported a missing subgraph. The second run installed the shared assets declared by both packages. Its default mesh checks reported 47 ready and 11 for review. For a mesh check that needed review, the fixture also checked explicit pass 0. These are compiler and configuration results for the default material keywords.

The field project also tested a transparent water graph. Unity batch mode reported material queue 2000 while the compiled Web subshader specified Transparent. The audit now uses the Web draw queue. A material override forcing an opaque draw still produced the required Scene Color error. The real Web player passed its water transmission check.

The fixture separately turned off the depth texture required by PostProcessEdgeDetection, verified the error, and enabled it to clear the error. A Web-only compiler error introduced into the Fern sample's shared HLSL identified its PseudoSubsurface Custom Function. The test restored the original include bytes.

## Compiler matrix

| Suite | Built-in | URP 17.0.4 |
| --- | ---: | ---: |
| Shader corpus | 58/58 | 95/95 |
| Keyword matrix | 344/344 | 432/432 |
| Community shaders and explicit passes | 84/84 | 47/47 |
| Total | 486/486 | 574/574 |

All six suites ran on the preview tarball. The archive has all 1,060 detailed decisions in `compiler-cases.tsv`, the original compiler reports and the source row for each decision. The release check matched every raw field and verified all 304 pinned input files from 17 repositories.

## Editor and player checks

- Built-in passed 70/70 Edit Mode tests. Color Cards, the shader gallery and the community player ran on Chrome and Firefox. Windows players used the original shaders.
- URP 17.0.4 passed 82/82 Edit Mode tests. Color Cards, the shader gallery and the community player ran on Chrome and Firefox. Windows players used the original shaders.

The sample, official graph corpus, renderer feature, native comparison, HDRP, Addressables and material window used fresh projects. The community, gallery and supplemental rendering suites reused their source scenes and Unity build caches. Each installed the final tarball, reran the specified Editor checks, rebuilt its player and exercised it in a browser. The evidence records the package hash for each installation. All 13 original review regressions also passed in a separate test run.

Both projects exercised missing fallbacks, real compiler failures, a terminated build, recovery, repeat WebGL builds and a following Windows build. The sample source hashes stayed intact. The independent native GLES player checked 42 shader cases and the duplicate UsePass draw. The custom URP renderer feature retained both runtime keyword variants.

The release used Chrome 158.0.8127.37 and Firefox 160.0.1 on Windows. The screenshot and readback checks cover the exercised materials, keyword sets and graphics backend.

| Supplemental check on this tarball | Configurations |
| --- | --- |
| HDRP diagnostic | HDRP 17.0.4 |
| Addressables 2.7.6 external catalog | Built-in |
| Terrain, particles, sprites and water | Built-in, URP 17.0.4 |
| Published presets and material variants | Built-in, URP 17.0.4 |
| Poiyomi avatar shaders | Built-in |
| URP 2D sprites and normals | URP 17.0.4 |
| Instancing and material property blocks | URP 17.0.4 |
| Explicit blits and texture arrays | Built-in, URP 17.0.4 |
| TextMesh Pro | Built-in, URP 17.0.4 |
| Unity 6000.3.17f1 gallery and Edit Mode | Built-in (70 tests), URP 17.3.0 (82 tests) |

## Indexed renderer features

Ordinary mesh draws check their own pipeline and camera renderer. Numbered feature passes on a shared material can still contribute texture requirements across renderers. Review the actual feature, pass and camera before accepting a settings change.

## Earlier runs

An earlier development tarball exposed the water queue issue. A separate setup attempt on that earlier tarball failed before any graph ran because the external fixture had an ambiguous PackageInfo type. Both are recorded separately from the completed final runs.

The [0.2.4 verification report](../0.2.4/Verification.md) covers the four build regressions and their reproduction on 0.2.2. The [corrected 0.2.2 report](../0.2.2/Verification.md) distinguishes the 284 results available at its original cutoff from the six completed same-artifact suites. The earlier 47-row export is preserved separately inside that historical archive.
