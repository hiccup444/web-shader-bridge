# 0.3.0-preview.11

| Unity | Pipeline | Verified |
| --- | --- | --- |
| 6000.0.65f1 | Built-in | 83 Edit Mode tests, Chrome, Firefox and Windows |
| 6000.0.65f1 | URP 17.0.4 | 131 Edit Mode tests, Chrome, Firefox and Windows |
| 6000.3.17f1 | URP 17.3.0 | Eight Standard material mappings in Chrome and Firefox, originals on Windows, Web Build Profile quality repairs |

Both baseline projects installed the tarball and imported Color Cards. The Web build recovered from interruption, repeated successfully and left the original shaders in the Windows player. All 1,060 compiler cases matched their expected results.

## Dashboard

- Reviewed 25 materials sharing one shader in groups of 10, 10 and 5. Build and Run opened Unity's WebGL build handler with the run option enabled.
- Editing a shader or build scene disabled **Build and Run Web**. After a script reload, the last review stayed visible and the dashboard required a new check.
- Switching Web Build Profiles disabled the build button in both directions. The saved plan changed only after the next preparation.
- The stock 3D URP template prepared twice with three compatible materials and no plan changes.
- Cancel preserved the material plan, rules, quality settings and undo history.
- Upgrading from preview.10 preserved the plan, rules and 404 materials.

## Rendering

- Audited 58 graphs from Unity's Feature Examples and Production Ready Shaders. Restoring the shared sample dependencies increased the number ready for a mesh draw from 15 to 47.
- Checked direct shader references in renderer features, conditional passes and duplicate UsePass names against Web player output.
- Runtime color writes reached the replacement property on Web and the original property on Windows.
- Addressables 2.7.6 kept the separate catalog outside the player plan. Both browsers loaded the catalog materials and drew its Web fallback.
- Compared Legacy and Mobile VertexLit Blended particle alpha, fog and vertex lighting in Chrome and Firefox.
- Additional URP player scenes covered decals and depth, 2D sprite lighting, TextMesh Pro, terrain, water and UI.

Unity 6.4 through 6.6 were not rerun for this preview.

[Download the detailed results](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.11/Verification.zip)

Package SHA-256 `e3b2f639da455c6b05b4dbf399247bf59536f39f93ca269621fb22d69c24f238`
