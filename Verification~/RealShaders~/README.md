# Test projects for third-party shaders

Run these commands from `Verification~/RealShaders~` to download the shader versions listed in `sources.json` and build the gallery in a new project.

```text
python fetch.py C:/ShaderTests/data
python verify.py --editor <Unity.exe> --package <release.tgz> --data C:/ShaderTests/data --project C:/ShaderTests/urp-gallery --pipeline urp --suite gallery
node ../Browser~/smoke.mjs C:/ShaderTests/urp-gallery SHADER_GALLERY
```

The baseline is Unity 6000.0.65f1 with Web Build Support. Use `--pipeline builtin` in a separate project for Built-in. For Unity 6000.3.17f1, pass `--editor-version 6000.3.17f1 --urp-version 17.3.0`.

| Suite | Cases | Player marker |
| --- | --- | --- |
| gallery | Toon, fur, linked passes, tessellation fallback, Shader Graph and cutout | SHADER_GALLERY |
| presets | Published materials, textures and a Resources variant | SHADER_GALLERY |
| field | Terrain, particles, sprites, UI and water | FIELD_SUITE |
| blit | KinoGlitch passes, texture arrays and optional SoftMask | BLIT_SUITE |
| sprite | Normal-mapped URP 2D sprite under point lights | SPRITE_SUITE |
| instances | URP instanced draw with per-instance colors | INSTANCE_SUITE |
| avatars | Built-in Poiyomi base and emission | SHADER_GALLERY |
| community | Mochie, UI Extensions, NiloCat, NoiseShader and KinoBokeh | SHADER_GALLERY |
| text | TextMesh Pro full and mobile distance-field shaders | TEXT_GALLERY |

By default the script prepares the scene, checks the plan, builds the player and runs the Edit Mode tests. Use `--actions` to run specific checks.

- `--actions corpus stress` runs the gallery compiler matrix. `--suite community --actions community` checks the published pass and keyword cases.
- `--suite text --actions text-import prepare verify build` imports the TMP atlas from Unity UI 2.0.0.
- `--actions graph` checks URP camera textures. In the gallery and presets projects, `--actions windows` builds and runs the original shaders after Web.

Set `CHROME_PATH` or `FIREFOX_PATH` for a custom browser installation. Chrome uses SwiftShader by default. Set `WEB_SHADER_ANGLE=d3d11` for hardware rendering on Windows. Add `PASS --frames` after `FIELD_SUITE` to save images.

[Shader sources and cases](../../Packages/com.fieldwork.web-shader-bridge/Documentation~/Real-shaders.md)
