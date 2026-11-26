# Web Shader Bridge 0.3.0-preview.2

The [UPM tarball](com.fieldwork.web-shader-bridge-0.3.0-preview.2.tgz) has SHA-256 `19a4ed674376ab07fd659dca1a7c7d18a08c59faafb2bdf36041a317a1f72214`. Its 97 files matched the staged Git package tree. The [verification archive](Verification.zip) records the completed checks at the time testing stopped.

## Completed on this tarball

- Unity 6000.0.65f1 passed all 95 URP 17.0.4 and 70 Built-in Edit Mode tests in separate fresh tarball installs. Both projects built Color Cards, passed Chrome and Firefox readbacks, recovered from an interrupted build, repeated the Web build and ran the following Windows player.
- Eight Built-in Standard materials matched independently configured URP/Lit references in both browsers. Across 36,864 pixels per material, no RGB channel differed by more than four on any pixel. Cutout covered 6,538 pixels and the transparent albedo-alpha gloss case covered 13,098. Fade and Transparent produced distinct highlights. The Windows D3D11 player used the original Standard shaders. All 16 source and reference material files retained their hashes.
- Unity 6000.0.65f1 and 6000.3.17f1 both repaired and reopened Web quality settings. Both versions applied the two lighting workarounds on copies. On Unity 6.3 with URP 17.3.0 the Web player started with the active profile's repaired default and pipeline. Other checks covered a non-default row, an empty override, a read-only profile and a desktop profile explicitly sharing the row.
- The Editor window completed material preview and approval. The [Rendering tab](Rendering.png) shows the Forward+ shadow warning and both repairs above optional speedups. These checks exercise detection and repair. Unity documents the original browser symptoms in [UUM-79248](https://issuetracker.unity.com/issues/22047) and [UUM-111609](https://issuetracker.unity3d.com/issues/urp-slash-lit-and-urp-slash-simple-lit-and-shaders-based-on-these-do-not-render-in-webgl-player).
- The 58 official Shader Graph samples, 13 focused regression tests, native shader comparison, direct renderer feature, URP field and community projects, HDRP diagnostic and external Addressables catalog completed.

## Compiler matrix at cutoff

Testing stopped at the owner's request. The archive contains all 226 verified individual results from completed suites on this tarball. The planned matrix has 1,060 cases. Interrupted or stale compiler reports contribute zero rows.

| Pipeline and suite | Verified results |
| --- | ---: |
| builtin/corpus | Incomplete |
| builtin/stress | Incomplete |
| builtin/community | 84 completed |
| urp/corpus | 95 completed |
| urp/stress | Incomplete |
| urp/community | 47 completed |

The remaining supplemental players and a fresh Unity install from the published Git tag were outstanding at cutoff. The [previous preview](../0.3.0-preview.1/Verification.md) has its own completed matrix. The archive labels its seven-material failure separately from this release. A development fixture initially sampled a startup frame. The completed material tests used a fixed render target and explicitly checked both interpretations of albedo alpha.
