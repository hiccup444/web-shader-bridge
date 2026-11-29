# 0.3.1

| Unity Editor | Pipeline | Results on Windows x64 |
| --- | --- | --- |
| 6000.0.65f1 | Built-in | 103 Edit Mode tests passed. WebGL 2 player passed in Chrome and Firefox. |
| 6000.0.65f1 | URP 17.0.4 | 155 Edit Mode tests passed. WebGL 2 player passed in Chrome and Firefox. |
| 6000.3.17f1 | URP 17.3.0 | Color Cards prepared successfully. All 11 registered variant tests passed. |

With strict variant matching enabled, both Web players rendered green with the keyword off and red with it on. The four cases used an original material, a shader referenced only by a collection, a converted shader and a fallback with a renamed keyword.

Two Built-in builds requested a variant that needs geometry shaders. In the first build, only the collection referenced the shader. The second added a scene material with the keyword off. Unity stopped both builds and identified the collection and keyword.

Package SHA-256 `af19e2718a5e694da608e1640a1616dcb08dae679c37c953a5f412237c79e6fb`

[Download test results](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.1/Verification.zip) | [0.3.0 build and compiler tests](../0.3.0/Verification.md)
