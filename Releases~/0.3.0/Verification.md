# 0.3.0

| Unity Editor | Pipeline | Checks |
| --- | --- | --- |
| 6000.0.65f1 | Built-in | 94 Edit Mode tests, Chrome, Firefox, Windows |
| 6000.0.65f1 | URP 17.0.4 | 144 Edit Mode tests, Chrome, Firefox, Windows |
| 6000.3.17f1 | URP 17.3.0 | Standard material rendering and Web Build Profile quality settings |

The Built-in and URP projects on Unity 6.0 installed the release tarball, recovered from an interrupted Web build and built Color Cards twice. Both Windows players used the original shaders. All 1,060 shader compiler results matched expectations.

Chrome 158.0.8127.37 and Firefox 161.0 drew the three sample cards. On both pipelines, a converted material and a fallback with a renamed keyword changed from green to red with strict variant matching. Chrome used an NVIDIA GeForce RTX 4060 Ti with ANGLE Direct3D 11.

| Workflow | Result |
| --- | --- |
| Dashboard | An empty scene list disabled the build button. Changing the scene list required another check. A material override could be previewed, discarded or saved. Reverting after approval restored the previous plan. Upgrading from preview.11 kept the approved plan. |
| URP | Chrome and Firefox ran the stock template and scenes with decals, sprites, text, terrain and water. Particle tests covered alpha, fog and vertex lighting. The audit caught a missing depth texture when a runtime keyword enabled soft particles. |
| Shader Graph | Restoring shared dependencies raised the number ready for a mesh draw from 15 to 47 of 58 sample graphs. |
| Addressables 2.7.6 | The audit warned about separately built content. The catalog kept the desktop shader and drew its supplied Web material green in both browsers. |

Unity 6.4 through 6.6 were last tested on earlier previews.

[Detailed results](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0/Verification.zip)

Package SHA-256 `b576a3325aef55914bfc0c686193b034756add3b178cd54e2abe27f118de2025`
