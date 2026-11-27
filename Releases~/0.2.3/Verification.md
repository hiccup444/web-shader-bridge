# Web Shader Bridge 0.2.3

Moved the UPM package into `Packages/com.fieldwork.web-shader-bridge`. Existing Git installs need the new `?path=/Packages/com.fieldwork.web-shader-bridge` URL. The Editor code, runtime, tests and sample match 0.2.2.

| Unity 6000.0.65f1 | Result |
| --- | --- |
| Built-in, tarball install | 59 Edit Mode tests passed. Color Cards rendered in Chrome. |
| URP 17.0.4, Git install | 61 Edit Mode tests passed. Color Cards rendered in Chrome. |
| Upgrade from 0.2.2 | All 26 imported sample files and the three material shader references survived the URL change. |

[Shader tests on the same code](../0.2.2/Verification.md)

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.3/com.fieldwork.web-shader-bridge-0.2.3.tgz)

Tarball SHA-256 `02bab71efaf7e25116f5817498b66b7843e401a7a6557c1f422f3c9f822d47b1`
