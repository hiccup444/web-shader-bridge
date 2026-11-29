# Web Shader Bridge 0.2.2

## Conditional renderer restrictions

On Unity 6000.0.65f1 the audit agreed with the native Web player on all 39 primary and fallback selections, including conditional includes, macros, stage definitions and material keywords. The same 39 cases passed in batch mode with `-nographics`.

The texture warning counts sampler array elements against the 16 fragment texture units WebGL 2 guarantees. Full lilToon opaque passes used 42 and 50 units, and cutout used 46 and 54. Four mapped or Lite materials matched their references. The browser still warned about the full donor passes.

## Builds

| Configuration | Completed checks |
| --- | --- |
| Built-in, 6000.0.65f1 | 59 Edit Mode tests, Color Cards in Chrome and Firefox, missing fallback and compiler failure, interrupted and repeat Web builds, Windows originals. |
| URP 17.0.4, 6000.0.65f1 | 61 Edit Mode tests, Color Cards import and approval, missing fallback. The fresh sample run stopped there. |
| URP 17.3.0, 6000.3.17f1 | 61 Edit Mode tests and approved material plans. |
| Both 6.0 pipelines | Gallery Web and Windows builds, Chrome and Firefox. Upgrades from 0.2.1 recovered from a failed build and rebuilt twice with the sample sources intact. |
| Community shaders | Both Web players built. The URP player ran in both browsers. |
| Addressables 2.7.6 and HDRP 17.0.4 | External catalog load and draw in Chrome. Unsupported-pipeline diagnostic in HDRP. |

## Correction to the compiler results

The original report counted 284 gallery and community results, but the ZIP contained only the 47 URP community rows. At the time, the separate keyword tests had recorded 256 of 344 Built-in cases and 240 of 432 URP cases.

The updated archive includes all six completed reports from the same release tarball. All 1,060 decisions matched. `compiler-cases.tsv` contains the individual results. Under `historical/cutoff/`, `compiler-cases.tsv` is the original 47-row export and `recorded-cases.tsv` is the 284-row record.

| Compiler suite | Built-in | URP 17.0.4 |
| --- | --- | --- |
| Gallery corpus | 58 of 58 | 95 of 95 |
| Keyword stress | 344 of 344 | 432 of 432 |
| Community | 84 of 84 | 47 of 47 |

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.2/com.fieldwork.web-shader-bridge-0.2.2.tgz) | [Test data](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.2/Verification.zip)

Tarball SHA-256 `8ae0654c2a1ce42d2852d61489dca146cdb1f897aa890a390e09c44e36d76c37`
