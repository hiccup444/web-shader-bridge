# Compatibility

Use the Built-in Render Pipeline or URP at every Web quality level. Install **Web Build Support** for your Unity Editor. The package targets WebGL 2 (OpenGL ES 3.0). The URP player tests used forward rendering.

## Tested with 0.3.2

| Unity Editor | Pipeline | Tests on Windows x64 |
| --- | --- | --- |
| 6000.0.65f1 | Built-in and URP 17.0.4 | Edit Mode suites and WebGL 2 builds. Chrome and Firefox rendered the player material from a shared asset file and the runtime copy of a fallback material. |
| 6000.3.17f1 | URP 17.3.0 | Color Cards preparation, registered shader variants and EditorOnly scene tests. |

[0.3.2 test results](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.2/Releases~/0.3.2/Verification.md) | [0.3.1 test results](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.1/Releases~/0.3.1/Verification.md)

## Tested with 0.3.0

| Unity Editor | Pipeline | Tests on Windows x64 |
| --- | --- | --- |
| 6000.0.65f1 | Built-in and URP 17.0.4 | Color Cards in Chrome and Firefox, repeated and interrupted Web builds, original shaders in Windows players |
| 6000.3.17f1 | URP 17.3.0 | Standard material replacements and Web Build Profile quality settings |

[Browser versions, GPU and test results](https://github.com/hiccup444/web-shader-bridge/blob/main/Releases~/0.3.0/Verification.md)

## Earlier preview releases

| Unity Editor | Pipeline | Tests |
| --- | --- | --- |
| 6000.0.65f1 | Built-in and URP 17.0.4 | Clean install, repeat and interrupted Web builds, Chrome and Firefox, Windows after Web. URP 2D sprite lighting, terrain, particles, water, Shader Graph and UI. [Build matrix](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.0-preview.9/Releases~/0.3.0-preview.4/Verification.md) |
| 6000.0.65f1 | Built-in and URP 17.0.4 | Legacy and Mobile VertexLit Blended particle alpha, fog and lighting in both browsers. [Particle results](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.0-preview.9/Releases~/0.3.0-preview.8/Verification.md) |
| 6000.3.17f1 | Built-in and URP 17.3.0 | Shader galleries, URP material mapping, Web Build Profile quality overrides. [Quality checks](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.0-preview.9/Releases~/0.3.0-preview.2/Verification.md) |
| 6000.4.12f1, 6000.5.11f1, 6000.6.11f1 | URP 17.4.0, 17.5.0, 17.6.0 respectively | Eight Standard materials per Editor in Chrome and Firefox. Windows kept the originals. [Version matrix](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.0-preview.9/Releases~/0.3.0-preview.7/Verification.md) |

The starter rules cover UnityChan Toon Shader 2.0.9 and TextMesh Pro Essentials. The Toony Colors Pro 2 Hybrid rule checks the shaders and property types in your project. I haven't tested its appearance with the licensed assets.

Other tests covered a separate Addressables 2.7.6 catalog, Unity UI 2.0.0 with TextMesh Pro Essentials, and the setup warning for HDRP 17.0.4. [Third-party shaders tested](Real-shaders.md)

## Web effects

- **VFX Graph and compute.** Use Shuriken particles, a raster pass or a CPU implementation. Indirect draws and GPU skinning need a different path on WebGL 2. Ordinary skinned meshes can use CPU skinning. Register guarded compute only after testing the alternative. [Unity Web graphics APIs](https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/webgl/develop/graphics/web-graphics-apis-intro)
- **Geometry and tessellation.** Supply a raster fallback. Set a lighter fallback if a shader exceeds the target GPU's texture or vertex limits.
- **HDRP.** Migrate the pipeline and materials to URP or Built-in before scanning. [Unity migration guide](https://docs.unity.com/en-us/engine/6000.6/manual/render-pipelines/universal-render-pipeline/introduction/installing-and-configuring-urp/migrating-from-hdrp/convert-hdrp-shaders-to-urp)

WebGPU, XR and deferred rendering haven't been tested. [Runtime loads, Addressables and AssetBundles](index.md#build-coverage)
