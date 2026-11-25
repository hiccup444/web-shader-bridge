# Web Shader Bridge 0.2.2

Install the [package tarball](com.fieldwork.web-shader-bridge-0.2.2.tgz) in Unity Package Manager. Its SHA-256 is `8ae0654c2a1ce42d2852d61489dca146cdb1f897aa890a390e09c44e36d76c37`. The [walkthrough](../../Documentation~/Web-Shader-Bridge-Walkthrough.gif) shows the Editor workflow.

With Web active, right-click a material and choose **Web Shader Bridge > Preview for WebGL 2**. The preview shows the shader, material keywords, proposed source changes and fallback mappings. Choose **Save Web shader copy** to export a verified candidate. To use substitutions in a player, open **Tools > Web Shader Bridge**, preview the project and apply the reviewed plan before building normally.

## Conditional renderer restrictions

On Unity 6000.0.65f1, a successful GLES compilation can still describe a pass Unity omits from the player. Version 0.2.2 asks the shader importer which conditional renderer pragmas it kept. It recognizes a declared ShaderLab fallback after a closing brace on the same line.

Three independent WebGL 2 players built without the bridge drew red for the primary shader and green for its fallback. The exact release audit agreed on all 39 cases. The fixtures exercised nested and pragma-bearing includes, function macros, token pasting, arithmetic and bitwise expressions, line continuations, stage definitions, keyword groups, and enabled and disabled materials. A second Editor run checked the results against the saved pixels and verified the source-file hashes.

## Texture limits

The audit reports compiled fragment sampler declarations that exceed the 16 texture units guaranteed by WebGL 2. A driver can support more. Sampler arrays count each element. The warning gives the shader, pass and variant. For a material that exceeds the target GPU's limit, choose a lighter shader as its Web fallback, then map the color, texture and feature properties it needs.

## Release scope

The release baseline is Unity 6000.0.65f1 with Built-in or URP 17.0.4 on Windows x64. The [0.2.1 verification](../0.2.1/Verification.md) records the earlier artifact's 1,060 corpus decisions, its Unity 6000.3.17f1 / URP 17.3.0 checks, and the pinned Poiyomi, Mochie, UniVRM, lilToon and TextMesh Pro comparisons. It also documents the upstream NiloCat Windows LOD include issue and the limits of full lilToon on a 32-texture device.
