# 0.3.2

| Unity Editor | Pipeline | Results on Windows x64 |
| --- | --- | --- |
| 6000.0.65f1 | Built-in | 121 Edit Mode tests passed. The WebGL 2 player passed in Chrome and Firefox. |
| 6000.0.65f1 | URP 17.0.4 | 173 Edit Mode tests passed. The WebGL 2 player passed in Chrome and Firefox. |
| 6000.3.17f1 | URP 17.3.0 | 17 registered variant tests and 12 EditorOnly scene tests passed. |

The Web builds kept the player material from `Pair.asset` and skipped its editor-only sibling. With strict variant matching enabled, Chrome and Firefox rendered the expected colors before and after a keyword change. The fallback material used `RIM` in its forward pass and kept a keywordless shadow pass.

The URP Color Cards project recovered from an interrupted build and built twice for Web. The next Windows build ran with the original shaders. The sample source files stayed unchanged.

Package SHA-256 `3eb4a15001dfaa2b3a10c1eb551b83f645948b4b7817eb7c3d8909cc3bb3850e`

[Download test results](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.2/Verification.zip)
