# Web Shader Bridge 0.2.1

## Build checks

Unity 6000.0.65f1 passed 50 Edit Mode tests in Built-in and 52 in URP 17.0.4. Both projects imported Color Cards, recovered from an interrupted Web build, built twice, and ran on Windows D3D11 with the original shaders. Removing a required fallback blocked a build. Restoring it allowed two builds in the same Editor process.

All 1,060 compiler results matched expectations. The shader gallery covered 58 Built-in and 95 URP cases, keyword tests covered 344 and 432, and community shaders covered 84 and 47. The tests also caught a deliberately broken Triplanar shader.

## Materials and passes

- Poiyomi base and emission, lilToon Lite, UniVRM MToon and TextMesh Pro matched their references. Full lilToon opaque and cutout exceeded the test GPU's 32-texture limit and could draw the shader's own fallback.
- Mochie LED and Standard, two KinoBokeh passes, NiloCat outlines and Keijiro NoiseShader ran in their respective pipelines. The Light Volumes control changed from red to green when the light changed.
- Linked pass and keyword selection matched the native players on 6000.0.65f1 and 6000.3.17f1. Custom renderer features and Unity 6.3 profile overrides were checked separately.
- Addressables 2.7.6 loaded both catalog-only materials and drew the Web-ready one. HDRP 17.0.4 produced the expected setup error.

## Known issues

The audit agreed with the native player on only 3 of 9 conditional renderer cases. It sometimes selected the wrong pass or missed an inline fallback. [0.2.2 fix](../0.2.2/Verification.md)

On Windows, the pinned NiloCat shader needs URP's `ShaderLibrary/LODCrossFade.hlsl` for LOD cross-fade. With cross-fade off, the D3D11 player used the original shaders.

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.1/com.fieldwork.web-shader-bridge-0.2.1.tgz) | [Test data](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.1/Verification.zip)

Tarball SHA-256 `f83f7679507dfd49c654816374f3f9627e20beb411c56a82dfd357d5741f510b`
