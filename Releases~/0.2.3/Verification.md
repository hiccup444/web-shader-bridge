# Web Shader Bridge 0.2.3

In Unity Package Manager, choose **Install package from git URL** and paste this URL.

```text
https://github.com/hiccup444/web-shader-bridge.git?path=/Packages/com.fieldwork.web-shader-bridge#v0.2.3
```

The [UPM tarball](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.3/com.fieldwork.web-shader-bridge-0.2.3.tgz) has SHA-256 `02bab71efaf7e25116f5817498b66b7843e401a7a6557c1f422f3c9f822d47b1`.

This release moves the Unity package into `Packages/com.fieldwork.web-shader-bridge`. Maintainers run the [release fixtures](../../Verification~/README.md) from the repository checkout.

The archive contains 78 files. Its Editor and runtime code, package tests, Color Cards sample and Unity metadata match 0.2.2 byte for byte. The [0.2.2 report](../0.2.2/Verification.md) records the shader compatibility checks for that code.

## Installation checks

- **Built-in, Unity 6000.0.65f1.** A fresh project installed the tarball, imported Color Cards and passed all 59 Edit Mode tests. The WebGL build completed with zero errors. Chrome rendered the original, converted and fallback cards in green, blue and red.
- **Git install, Unity 6000.0.65f1 with URP 17.0.4.** Unity Package Manager resolved the URL above to commit `8d98f0ecc874760a7a1acd82f6f2c13eb0daaf66` and imported Color Cards in a fresh project. All 61 Edit Mode tests passed. The WebGL build completed with zero errors, and Chrome rendered all three cards correctly.
- **Upgrade from 0.2.2.** A project with the old Git dependency switched to the new URL. Its existing Color Cards scene and all three material shader references resolved. All 26 files in the imported sample kept their hashes.
- **Repository fixtures.** The Built-in real-shader gallery prepared and verified its material plans using fixtures from the checkout. The sample runner also rejected a test tarball containing a Python verification script.

The Git install and tarball contained the same 78 file paths. On the Windows test machine, the content comparison accounted for Git's line endings and the `_fingerprint` field Unity adds to its cached manifest.
