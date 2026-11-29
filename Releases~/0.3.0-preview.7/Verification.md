# Web Shader Bridge 0.3.0-preview.7

## Standard materials in URP

| Unity Editor | URP | Edit Mode | Chrome / Firefox, WebGL 2 | Windows after Web |
| --- | --- | ---: | --- | --- |
| 6000.0.65f1 | 17.0.4 | 19/19 | 8/8 in each browser | Original shaders, Direct3D11 |
| 6000.3.17f1 | 17.3.0 | 19/19 | Editor checks only | Editor checks only |
| 6000.4.12f1 | 17.4.0 | 19/19 | 8/8 in each browser | Original shaders, Direct3D12 |
| 6000.5.11f1 | 17.5.0 | 19/19 | 8/8 in each browser | Original shaders, Direct3D12 |
| 6000.6.11f1 | 17.6.0 | 19/19 | 8/8 in each browser | Original shaders, Direct3D12 |

The 19 Editor tests covered the stock Lit inspector, surface settings, gloss, render queues, detail UVs, rule upgrades, shader identity and browser warnings. The player tests compared eight Standard materials with stock URP references. The source materials had the same hashes before and after the Web and Windows builds.

The shader audit needed a fix for the obsolete `Object.GetInstanceID()` call in Unity 6.5. If SRP Core is missing a converter file on Windows, check the Editor install path. [Windows install workaround](../../Packages/com.fieldwork.web-shader-bridge/Documentation~/index.md#windows-reports-a-missing-srp-core-source-file)

[Legacy material tests on preview.6](../../Verification~/Results~/LegacySurfaces/README.md) | [Full build matrix on preview.4](../0.3.0-preview.4/Verification.md)

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.7/com.fieldwork.web-shader-bridge-0.3.0-preview.7.tgz) | [Test data](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.7/Verification.zip)

Tarball SHA-256 `62d92e159f669bed074d129922e1afe6fe4997c67f0995516a67cd78caef8375`
