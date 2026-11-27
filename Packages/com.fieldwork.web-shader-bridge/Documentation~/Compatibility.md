# Compatibility

The [preview.8 scene report](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.0-preview.8/Releases~/0.3.0-preview.8/Verification.md) covers VertexLit particle output alpha, fog and lighting.

The [preview.7 verification report](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.0-preview.7/Releases~/0.3.0-preview.7/Verification.md) lists the exact Editor and URP versions exercised with preview.7. The [preview.6 material checks](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.0-preview.7/Verification~/Results~/LegacySurfaces/README.md) cover Legacy Diffuse fade and cutout and the Legacy and Mobile VertexLit Blended particles. Legacy Transparent/Specular needs a separate fallback.

The [preview 3 report](https://github.com/hiccup444/web-shader-bridge/blob/main/Releases~/0.3.0-preview.3/Verification.md) records the release checks for stock URP decals, camera texture timing and shared renderer features. The [preview 2 report](https://github.com/hiccup444/web-shader-bridge/blob/main/Releases~/0.3.0-preview.2/Verification.md) covers Built-in Standard materials in URP, browser-specific lighting warnings and Web profile quality repairs. The [preview 1 report](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.0-preview.1/Releases~/0.3.0-preview.1/Verification.md) records the tests for the material review window, Web quality settings and Shader Graph samples. The matrix below identifies the Editor and pipeline used for each earlier release check.

The release baseline is Unity 6000.0.65f1 (a18e2220bd50) on Windows x64. Install Web Build Support from the same editor installation. Select WebGL 2 in the Web graphics settings.

The table includes checks from earlier releases. The [0.2.4 verification report](https://github.com/hiccup444/web-shader-bridge/blob/main/Releases~/0.2.4/Verification.md) lists the runs completed against the 0.2.4 tarball.

| Configuration tested | Result |
| --- | --- |
| Built-in, bundled with 6000.0.65f1 | Clean tarball install, WebGL 2 player build, browser color check, repeat build and Windows D3D11 player. Standard kept its original shader in the audit. |
| Universal Render Pipeline 17.0.4 | Separate clean tarball install, forward WebGL 2 player build and browser color check. URP/Lit kept its original shader in the audit. |
| URP 2D Renderer 17.0.4 | A converted Sprite Lit material matched the original under red, blue and combined point lights with a secondary normal texture. |
| Built-in, bundled with 6000.3.17f1 | Built and ran the UnityChan gallery in WebGL 2. |
| Universal Render Pipeline 17.3.0, Unity 6000.3.17f1 | Built and ran the DELTation and Cyanilux gallery in WebGL 2. |
| Addressables 2.7.6 | Built a separate Web catalog. A browser player loaded both catalog-only materials by address and drew the Web-compatible one. |
| Unity UI 2.0.0 and TextMesh Pro Essentials | The fixture renders full and mobile distance-field text on a Canvas with the font atlas, outline and underlay. |
| High Definition Render Pipeline 17.0.4 | Rejected with instructions for Graphics settings, Web quality overrides and material migration. |
| Chrome 158.0.8127.37 on Windows | The original, converted and fallback cards rendered green, blue and red. The runtime probe checked material identity and shader names. |
| Firefox 160.0.1 on Windows | Checked Built-in and URP gallery renders with WebGL 2. |
| Unity Test Framework 1.6.0 | Edit Mode tests ran with Web active in both supported pipelines. |

The compiler target is OpenGL ES 3.0 through WebGL 2. The URP lighting tests use forward rendering. WebGPU, XR, deferred rendering and external catalog conversion are outside this release. Device limits, global keyword changes and runtime shader selection still need a player test on the hardware you ship to. See [Upstream shader checks](Real-shaders.md) for the shader and material families tested.

The release reports record artifact hashes and observed build and browser results. The [verification fixtures](https://github.com/hiccup444/web-shader-bridge/tree/v0.2.4/Verification~) run from a checkout of the repository.

Unity can compile a pass in the Editor even when its renderer restrictions keep it out of the player. For conditional restrictions in an authored vertex/fragment pass, the bridge checks which restriction Unity imports for the Web platform. The conditional verification fixture builds a player without the bridge, reads the pixels drawn by each shader, then installs the tarball and compares the audit with those pixels.

## Web effects

VFX Graph and compute dispatch need an alternative for WebGL 2. Use a Particle System (Shuriken), a mesh animation, a raster pass or CPU code suited to the effect. Indirect draws and GPU skinning require a different code path on this target. Ordinary skinned meshes can use CPU skinning. See [Unity's Web graphics API comparison](https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/webgl/develop/graphics/web-graphics-apis-intro).

For HDRP projects, migrate the render pipeline and materials first. See [Unity's HDRP to URP migration guide](https://docs.unity.com/en-us/engine/6000.6/manual/render-pipelines/universal-render-pipeline/introduction/installing-and-configuring-urp/migrating-from-hdrp/convert-hdrp-shaders-to-urp).
