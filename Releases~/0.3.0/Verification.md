# 0.3.0

| Unity Editor | Pipeline | Checks |
| --- | --- | --- |
| 6000.0.65f1 | Built-in | 94 Edit Mode tests, Chrome, Firefox, Windows |
| 6000.0.65f1 | URP 17.0.4 | 144 Edit Mode tests, Chrome, Firefox, Windows |
| 6000.3.17f1 | URP 17.3.0 | Standard material rendering and Web Build Profile quality settings |

Both baseline projects installed the tarball, ran Color Cards after an interrupted Web build, and passed a repeat build. Windows drew the original shaders. All 1,060 compiler cases matched.

Chrome 158.0.8127.37 and Firefox 161.0 drew the three sample cards. On both pipelines, a converted material and a fallback with a renamed keyword changed from green to red with strict variant matching. Chrome used an NVIDIA GeForce RTX 4060 Ti with ANGLE Direct3D 11.

| Workflow | Result |
| --- | --- |
| Dashboard | Empty and changed scene lists disabled the build button. Comparison, discard, save, approve and revert passed. A preview.11 project kept its approved plan on upgrade. |
| URP | The stock template, decals, sprites, text, terrain and water ran in browsers. Particle scenes checked alpha, fog and vertex lighting. Runtime soft particles reported a missing depth texture. |
| Shader Graph | Restoring shared dependencies raised the number ready for a mesh draw from 15 to 47 of 58 sample graphs. |
| Addressables 2.7.6 | The audit warned about separately built content. The catalog kept the desktop shader and drew its supplied Web material green in both browsers. |

Unity 6.4 through 6.6 were last tested on earlier previews.

[Detailed results](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0/Verification.zip)

Package SHA-256 `b576a3325aef55914bfc0c686193b034756add3b178cd54e2abe27f118de2025`
