# Web Shader Bridge 0.3.0-preview.4

## Install and verify

The [UPM tarball](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.4/com.fieldwork.web-shader-bridge-0.3.0-preview.4.tgz) has SHA-256 `c1bf0976b796cb55eb3a927687463a583f38396600ab93de3c3449d73afb99da`. All 99 files match package tree `c5d1a5bf08acfeaddee21bd460217ee2b55f6432`. The [verification archive](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.4/Verification.zip) contains individual compiler rows, named Editor checks, browser readbacks and the native particle reference images.

A fresh Unity 6000.0.65f1 project installed the README's Git URL at `v0.3.0-preview.4`, resolved commit `3844f5642d77f669ab0b95fda2390a960a192604` and imported Color Cards.

## Particle materials

The Web player draws two particles over a background and compares the replacement with an independently configured stock URP material. It checks opaque, cutout, fade, premultiplied, additive, subtractive and multiply on both Standard particle shaders. Extra cases cover flipbooks, soft particles, camera fade, emission, color mode, distortion and a custom render queue.

| Editor / URP | Chrome pairs | Firefox pairs | Effect controls per browser | Windows original materials |
| --- | ---: | ---: | ---: | ---: |
| 6000.0.65f1 / 17.0.4 | 22/22 | 22/22 | 16/16 | 22/22 |
| 6000.3.17f1 / 17.3.0 | 22/22 | 22/22 | 16/16 | 22/22 |
| 6000.0.65f1 / 17.0.4 (Linear) | 22/22 | 22/22 | 16/16 | 22/22 |

The largest difference in a replacement pair was 0 of 12,544 pixels above four RGB channel levels. Each project compared 492 material state values, checked seven camera texture cases and rebuilt for Windows. The baseline Editor ran separate Gamma and Linear projects. A separate clean run of preview.3 failed 19 of the same 22 pairs in Chrome. Its 16 effect controls passed. The earlier run is under `particles/historical/preview3/`.

The first Unity 6.0 particle fixture lost its selected pipeline when it closed a temporary scene. The completed retry restored the asset by path and passed the inheritance check. A separate historical control initially hit a URP import error at a 261-character path. It completed from a shorter path. The archive keeps the two incomplete verification attempts under `attempts/`.

A second pair of WebGL players ran the Built-in and URP shaders with no bridge installed. The archive includes 26 cases plus the empty background from each player. The native Unlit frames confirm the reverse-subtractive blend. They also show why the review window flags material UV transforms and some fades. Stock URP particle shaders use emitter UVs. A custom shader is appropriate when the original effect depends on the material offset or tiling, or needs a closer camera fade.

Four checks opened the actual Project window context menu for source and reference particle materials, a particle shader and URP/Lit. Each opened in the expected draw mode and preserved the saved approvals. The variant fixture changes a parent from additive to subtractive after approval and checks the child tint and UV overrides. Separate checks cover a parent also held by a script, a Dynamic Root and nested preloaded assets. An inherited-only parent no longer requires a separate fallback.

## Release matrix

| Unity 6000.0.65f1 | Built-in | URP 17.0.4 |
| --- | ---: | ---: |
| Shader corpus | 58/58 | 95/95 |
| Keyword combinations | 344/344 | 432/432 |
| Community shaders and passes | 84/84 | 47/47 |
| Clean-install Edit Mode tests | 73/73 | 112/112 |

All six compiler source tables and their hashes are in the archive. Every one of the 1,060 rows was reconciled with its original result, including shaders that need a fallback or Web-only copy. Hard build errors were tested separately. Clean Built-in and URP projects imported the sample, ran repeat Web builds, recovered after interruption, rendered in Chrome and Firefox, and ran Windows players with the original shaders.

Other final-tarball runs cover the 58 official Shader Graph examples, 10 custom draw cases, 13 focused Edit Mode tests of build behavior, 42 native shader conditions, eight Standard surface material pairs and 15 additional projects. The standalone HDRP and Addressables cases exercised setup detection and a separate catalog. The sample, Shader Graph and particle projects started empty. Gallery suites reused their prepared source scenes and rebuilt against this tarball.

A separate URP player drew textured test materials with 15 stock surface shaders. Five originals drew visible surfaces and retained exactly the same RGB readback checksum after installation. The other ten drew no surface in the native player, and the audit flagged all ten. For Legacy Transparent/Diffuse, Transparent/Specular and Transparent/Cutout/Diffuse, the generic Lit suggestion starts opaque. Review a custom Web fallback or use Unity's Render Pipeline Converter to upgrade the source. The individual decisions are under `stock-surfaces/`.

Fourteen legacy and mobile particle shaders bundled with Unity 6000.0.65f1 were also checked on URP 17.0.4. Twelve rendered in the native player and retained their appearance after installing the bridge. The two VertexLit Blended shaders drew no particles in the native control and the audit flagged both. The generic Lit replacement starts opaque in this release. Use a transparent particle fallback with matching emission. The Editor supplied 13 shader assets. The Blend case used the matching official source. These captures use one stock material setup per shader. Separate soft-depth and animation variants of the legacy shaders were outside this run.

Unity 6000.0.65f1 / URP 17.0.4 and Unity 6000.3.17f1 / URP 17.3.0 each ran 29 named decal and camera checks. Both built and rendered the native control, package projector, depth cases in both rendering modes, and a pair of projectors sharing one shader. Both Editors tested Web quality repairs. The 6.3 Build Profile also built and rendered in Chrome.

Browser runs used Chrome 158.0.8127.37 and Firefox 160.0.1 on Windows. GPU-only effects, external Addressables builds and unregistered script-created materials still need project-specific tests. See the [compatibility matrix](../../Packages/com.fieldwork.web-shader-bridge/Documentation~/Compatibility.md) and the [previous release](../0.3.0-preview.3/Verification.md).
