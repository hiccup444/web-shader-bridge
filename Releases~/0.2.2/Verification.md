# Web Shader Bridge 0.2.2

In Unity Package Manager, choose **Install package from git URL** and enter `https://github.com/hiccup444/web-shader-bridge.git#v0.2.2`.

The [0.2.2 tarball](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.2/com.fieldwork.web-shader-bridge-0.2.2.tgz) has SHA-256 `8ae0654c2a1ce42d2852d61489dca146cdb1f897aa890a390e09c44e36d76c37`.

With Web active, right-click a material and choose **Web Shader Bridge > Preview for WebGL 2**. The preview shows the shader, material keywords, proposed source changes and fallback mappings. Choose **Save Web shader copy** to export a verified candidate. To use substitutions in a player, open **Tools > Web Shader Bridge**, preview the project and apply the reviewed plan before building normally.

## Conditional renderer restrictions

On Unity 6000.0.65f1, a successful GLES compilation can still describe a pass Unity omits from the player. Version 0.2.2 asks the shader importer which conditional renderer pragmas it kept. It recognizes a declared ShaderLab fallback after a closing brace on the same line.

Three independent WebGL 2 players built without the bridge drew red for the primary shader and green for its fallback. The exact release audit agreed on all 39 cases. The fixtures exercised nested and pragma-bearing includes, function macros, token pasting, arithmetic and bitwise expressions, line continuations, stage definitions, keyword groups, and enabled and disabled materials. A second Editor run checked the results against the saved pixels and verified the source-file hashes.

## Texture limits

The audit reports compiled fragment sampler declarations that exceed the 16 texture units guaranteed by WebGL 2. A driver can support more. Sampler arrays count each element. The warning gives the shader, pass and variant. For a material that exceeds the target GPU's limit, choose a lighter shader as its Web fallback, then map the color, texture and feature properties it needs.

If a shader already has a declared fallback, single-asset Preview can show a proposed edit that restores its primary pass. That preview reports texture use for the proposed pass. To check the original path's budget, preview the named fallback directly with the same material keywords.

## Release scope

The release baseline is Unity 6000.0.65f1 with Built-in or URP 17.0.4 on Windows x64. The [0.2.1 verification](../0.2.1/Verification.md) records the earlier artifact's 1,060 compiler fixture decisions, its Unity 6000.3.17f1 / URP 17.3.0 checks, and the pinned Poiyomi, Mochie, UniVRM, lilToon and TextMesh Pro comparisons. It also documents the upstream NiloCat Windows LOD include issue and the limits of full lilToon on a 32-texture device.

## Recorded release checks

The tarball contains 122 files. Each file matched its Git blob at commit `c023a9fbbae420c749fde59d7b81f5dafb069dca`. Unity Package Manager resolved that commit in a fresh 6000.0.65f1 project and imported Color Cards.

The combined fixture also built its own independent WebGL player and checked all 39 conditions in a single project. A second 39-case audit passed in batch mode with `-nographics`.

| Project | Observed results |
| --- | --- |
| Fresh Built-in sample | tarball installed, Color Cards imported and plan approved, 59 Edit Mode tests passed, missing fallback rejected, compiler failure rejected, build interrupted and recovered, WebGL player built, repeat WebGL build passed, Windows player built, Windows player confirmed original shaders, Chrome passed, card pixels matched, Firefox passed |
| Fresh URP 17.0.4 sample | tarball installed, Color Cards imported and plan approved, 61 Edit Mode tests passed, missing fallback rejected |
| Built-in shader gallery | material plans verified, WebGL and Windows players built, Chrome passed, Firefox passed |
| URP 17.0.4 shader gallery | material plans verified, WebGL and Windows players built, Chrome passed, Firefox passed |
| Unity 6000.3.17f1 / URP 17.3.0 | 61 Edit Mode tests passed, material plans verified |
| Built-in community materials | community matrix matched, material plans verified, WebGL player built |
| URP community materials | community matrix matched, material plans verified, WebGL player built, Chrome passed, Firefox passed |

Deliberately changing the Triplanar fixture made corpus return a failure.

Addressables 2.7.6 rebuilt its separate Web catalog. Chrome loaded both catalog-only materials by address and rendered the compatible material as green.

HDRP 17.0.4 produced the expected unsupported-pipeline diagnostic.

Built-in upgraded from 0.2.1 with the existing approved plan. After an intentional build failure, two consecutive Web builds succeeded in the same Editor process with zero errors. All 26 sample source files kept their hashes.

Built-in rendered all three sample colors correctly in Chrome after the upgrade and retries.

URP 17.0.4 upgraded from 0.2.1 with the existing approved plan. After an intentional build failure, two consecutive Web builds succeeded in the same Editor process with zero errors. All 26 sample source files kept their hashes.

URP 17.0.4 rendered all three sample colors correctly in Chrome after the upgrade and retries.

An independent Sol 6.2 review tested upstream lilToon. Preview reported 42 and 50 compiled fragment texture units on full opaque passes and 46 and 54 on cutout. The Lite materials passed the texture check. The review verified explicit color and main texture mappings for opaque, cutout and tessellation materials.

The mapped lilToon materials and authored Lite conversion matched all four reference renders. Changing only the Lite material tint changed 101,724 of 102,400 sampled pixels. The browser still reported ten texture-limit warnings for the original full donor passes.

## Compiler evidence recovered after publication

The original evidence cutoff was November 25, 2026, at 19:59:49 UTC. At that cutoff the stress runs had matched 256 of 344 Built-in cases and 240 of 432 URP cases. The published count of 284 covered the corpus and community suites. The original ZIP's `compiler-cases.tsv` contained only the 47 URP community rows. The original 284-row gate export is included at `historical/cutoff/recorded-cases.tsv`. Its shader, variant and decision fields match the recovered corpus and community reports.

All six completed reports were recovered from the original run directories. The fixture tarballs match the release SHA-256, Unity exited successfully for each report, and all 1,060 distinct compiler rows matched their expectations.

| Compiler suite | Built-in | URP 17.0.4 |
| --- | --- | --- |
| Gallery corpus | 58 of 58 | 95 of 95 |
| Keyword stress | 344 of 344 | 432 of 432 |
| Community | 84 of 84 | 47 of 47 |

The updated ZIP puts all 1,060 rows and their diagnostics in `compiler-cases.tsv`. It preserves the 47-row original under `historical/cutoff/compiler-cases.tsv`, includes the six raw TSVs and records counts and checksums in `compiler/manifest.json`.

[Download the verification evidence](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.2/Verification.zip).
