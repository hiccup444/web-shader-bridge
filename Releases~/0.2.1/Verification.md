# Web Shader Bridge 0.2.1

Install the [UPM tarball](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.1/com.fieldwork.web-shader-bridge-0.2.1.tgz) through Package Manager. Its SHA-256 is `f83f7679507dfd49c654816374f3f9627e20beb411c56a82dfd357d5741f510b`.

To install this version from Git, choose **Install package from git URL** and enter `https://github.com/hiccup444/web-shader-bridge.git#v0.2.1`.

With the Web build profile active, right-click a material or shader and choose **Web Shader Bridge > Preview for WebGL 2**. A material preview uses its enabled keywords. If a conversion verifies, **Save Web shader copy** exports it. For project builds, use **Tools > Web Shader Bridge**, then **Preview** and **Apply**. Review fallback mappings before applying them.

## Changes in this release

- The audit follows Player Settings preloads, Graphics settings, Web quality pipelines and materials in active renderer features. It distinguishes a shared material on a scene renderer from a draw by pass index. It preserves independent serialized Shader references and requested shader collection variants.
- URP checks the selected renderer and its color pass. A depth pass, shadow pass or custom LightMode alone cannot satisfy a normal forward draw. The stock Full Screen Pass and Render Objects features check the pass index they use.
- Conditional renderer and target pragmas follow known platform and material keywords. The compiler checks both shader stages. Linked passes retain their donor's Web implementation and keywords, including through a second UsePass.
- Preview can keep an authored ShaderLab fallback, try the original effect, or use an explicit mapping. It offers opt-in GLES3 copies for high-output vertex shaders and the unclustered Web lighting path when the shader includes VRC Light Volumes. Property remapping lists compatible shader properties.
- Compiler fixtures check expected outcomes, missing keywords, case counts and fresh results. The browser tests compare rendered pixels and exercise controls that visibly change the output.

## Installation and player builds

Two empty projects installed the tarball through Unity Package Manager on 6000.0.65f1 (a18e2220bd50). Built-in passed 50 Edit Mode tests. URP 17.0.4 passed 52. Both projects imported Color Cards, exercised a missing fallback and a failed candidate, terminated the Editor inside a Web build callback, and then built Web twice and Windows once. The Windows players reported the original restricted and desktop shaders on Direct3D 11.

Chrome read 50,625 green, 50,625 blue and 50,625 red pixels in each Web sample. The card centers were at x = 221, 491 and 761 in the 984 by 605 capture. The runtime probe also checked shared material identity and shader names. A separate clean project installed the package directly from Git commit `f041a642a5766dba8776b354db052c430fbbfedf` and imported Color Cards from that installation.

The public batch entry points ran in each project after switching back from Windows. Scan returned an error for the unconverted source, Preview accepted the reviewed fixes and Verify accepted the saved plan. A second test removed a required fallback, requested a real Web build, restored the rule, then built twice in the same Editor process. Both retries recorded zero errors and the second player passed the browser check. The approved plan and all 26 imported sample files kept their hashes.

Addressables 2.7.6 built an independent Web catalog. The player loaded the desktop-only material by address with its original shader, then drew the Web-ready catalog material and read back RGBA (0, 255, 0, 255). HDRP 17.0.4 produced the expected diagnostic identifying the active pipeline and the Graphics and Web quality settings to change.

## Real material comparisons

- The compiler suites matched all 1,060 expected decisions: 58 Built-in and 95 URP corpus cases, 344 Built-in and 432 URP keyword cases, and 84 Built-in and 47 URP community cases. A deliberately changed Triplanar shader made both verification suites exit with code 1.
- A fresh Poiyomi 9.3 and 10.0 player matched all four base and emission references over 102,400 pixels each. The control changed 101,724 pixels. Chrome and Firefox both passed.
- The lilToon Lite conversion matched its reference over 102,400 pixels. Changing only the native Lite material tint changed 101,724 pixels. Full opaque and cutout donors exceeded the tested device's 32 texture parameters. Their wrappers and the mapped tessellation material matched the upstream output, which can use the author's fallback on this hardware.

- TextMesh Pro's full and mobile distance-field shaders matched the reference in all 102,400 sampled pixels in both pipelines. The face-color control changed 6,905 pixels. The test used the Unity UI 2.0.0 Essentials atlas, a real Canvas, outlines and underlay.
- In Built-in, both Mochie LED shaders, the three Standard variants and a Mobile-to-Standard fallback matched their references. The fallback translated the normal texture and two feature keywords. The Bokeh fixture exercised pass indices 5 and 6 separately.
- The URP player exercised the NiloCat outline and alpha clipping, Keijiro's noise Shader Graph, and two KinoBokeh passes. A separate Windows control checked the original NiloCat shader with URP LOD cross-fade disabled.
- The official UniVRM MToon 0.x and 1.0 Built-in shaders and the 1.0 URP shader matched the upstream materials with normal maps, alpha cutout and outline variants. Switching between lit and cutout changed 18,266 pixels in Built-in and 17,746 in URP. The evidence archive includes the pinned file hashes and the additional fixture. [UniVRM revision](https://github.com/vrm-c/UniVRM/tree/efd20f62f1bf0ac3fcc34de1e497324c5197d146)
- A player using the Light Volumes include from Mochie's package supplied one point light through shader globals. With the package's unclustered lighting option, changing the light from red to green to off produced RGB (117, 0, 0), (0, 117, 0) and (0, 0, 0). Each pixel matched a reference using the upstream library's own compile switch.

## Independent checks

A separate review tested the package with Unity 6000.0.65f1 on Direct3D 11 and Unity 6000.3.17f1 on native GLES3. For a linked pass with two platform implementations and the same name, both declaration orders drew the original red desktop pass and the blue WebGL pass. Enabling the local shader keyword changed the green channel on both platforms, including through a second linked shader. In the Web player the off/on pixels were RGBA (0, 0, 32, 255) and (0, 127, 32, 255).

The URP review exercised a material nested two ScriptableObjects deep in a custom renderer feature. Disabling the feature removed its draw from the audit. A normal scene draw using the same material stayed in scope. Enabled Full Screen Pass index 3 and Render Objects shader index 5 each blocked the deliberately invalid fixture. Disabled features and stale fields in Render Objects' None mode did not block it.

An active Unity 6000.3.17f1 Web Build Profile supplied its own preloaded material and always-included shader. Switching back to the classic profile restored the global preload. A profile selecting one URP quality level passed while the global configuration mixing Built-in and URP was rejected.

## Conditional renderer follow-up

A separate WebGL player without the bridge drew red for an active primary and green for its authored fallback. Version 0.2.1 agreed on three of nine conditional shaders. It reported the primary three times when the player selected a fallback, and reported three other fallback selections as unresolved. The latter shaders declared their fallback on the same line as a closing brace. See the [0.2.2 verification](../0.2.2/Verification.md) for the corrected behavior and the expanded fixture.

## Upstream Windows issue

The pinned NiloCat shader calls `LODFadeCrossFade` without importing its URP declaration. The bridge supplies that include in its Web copy. In a clean Windows project without the bridge, Unity reported a successful build with one D3D11 shader error when LOD cross-fade was enabled. Turning it off gave a clean build. The bridge fixture also built with zero errors in that configuration, and its D3D11 player confirmed all three original shader assignments. For a Windows project that needs cross-fade, include URP's `ShaderLibrary/LODCrossFade.hlsl` in the desktop shader before the helper call.

## Scope

The baseline is Unity 6000.0.65f1 and URP 17.0.4 on Windows x64. Hardware Chromium checks use an NVIDIA GeForce RTX 4060 Ti. Vertex output limits, optional integer samplers and runtime shader choices still need testing on the devices you ship to.

Supply a raster or CPU implementation for required compute, tessellation and geometry stages. A saved fallback changes the appearance according to that shader and its property mapping. Catalogs and AssetBundles build separately. A Web catalog needs compatible materials in its own groups. For script-created materials, external keyword changes and custom renderer features, register representative assets and exercise the actual draw in a player.

The [verification archive](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.1/Verification.zip) contains per-case compiler decisions, browser measurements, Editor test results, build observations, source hashes and independent control results. The [fixture instructions](../../Verification~/README.md) describe how to rerun the sample from the tarball.
