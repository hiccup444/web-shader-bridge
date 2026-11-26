# Real shader fixtures

Run these checks in disposable projects. Python 3 fetches the pinned shader files, includes, materials and textures. Git blob hashes in sources.json identify each input. The projects use the upstream shaders with their original asset GUIDs. Their editor scripts and third-party binaries are outside the fixture.

Check out the release tag and open a shell in the repository's `Verification~/RealShaders~` directory. Install the matching Unity Editor and Web Build Support. For Unity 6000.0.65f1 on Windows, the following commands build the URP gallery.

~~~text
python fetch.py C:/ShaderTests/data
python verify.py --editor "C:/Program Files/Unity/Hub/Editor/6000.0.65f1/Editor/Unity.exe" --package C:/ShaderTests/com.fieldwork.web-shader-bridge-0.2.4.tgz --data C:/ShaderTests/data --project C:/ShaderTests/urp-gallery --pipeline urp --suite gallery
node ../Browser~/smoke.mjs C:/ShaderTests/urp-gallery SHADER_GALLERY
~~~

For Built-in, choose a different project directory and pass --pipeline builtin. For 6000.3.17f1, pass --editor-version 6000.3.17f1 and --urp-version 17.3.0. Set CHROME_PATH or FIREFOX_PATH if your browser is outside the default Windows location. The Chromium runner uses SwiftShader by default. Set WEB_SHADER_ANGLE to d3d11 for the Windows hardware path. Both browser runners use local profiles inside the fixture directory.

| Suite | Content | Player marker |
| --- | --- | --- |
| gallery | UnityChan original and restricted raster shaders, tessellation fallback, linked shadow caster, DELTation toon and fur, Cyanilux Shader Graph, and a URP Lit cutout mapping. | SHADER_GALLERY |
| presets | Published material presets and textures, authored render state, and a tinted Material Variant loaded from Resources. | SHADER_GALLERY |
| field | Terrain, billboard particles, a SpriteRenderer, a world-space UIEffect canvas and water over an opaque surface. Built-in also exercises a restricted triplanar surface program. | FIELD_SUITE |
| blit | KinoGlitch fullscreen passes and a two-subshader texture-array fixture. Includes the optional SoftMask shader dependency. | BLIT_SUITE |
| sprite | A normal-mapped sprite under red and blue lights in URP's 2D Renderer. | SPRITE_SUITE |
| instances | One instanced draw with two colors from a property block using the published DELTation instanced preset. Requires URP. | INSTANCE_SUITE |
| avatars | Poiyomi Toon 9.3 and 10.0 with a color texture, normal map and emission control. Uses Built-in. | SHADER_GALLERY |
| community | Mochie and UI Extensions in Built-in, NiloCat and Keijiro NoiseShader in URP, plus KinoBokeh in both. Use `--actions community` for the pinned pass and keyword expectations. | SHADER_GALLERY |
| text | TextMesh Pro full and mobile distance-field shaders with a Canvas, font atlas, outlines and an underlay. | TEXT_GALLERY |

For the text suite, pass `--suite text --actions text-import prepare verify build`. The import step reads TMP Essential Resources from the installed Unity UI 2.0.0 package. Run the browser check with the TEXT_GALLERY marker.

The default actions prepare the test scene, preview and apply the plan, build the player, and run Edit Mode tests. For another pass on the same fixture, use --actions verify build tests. Use --actions corpus stress for the compiler matrix. Use --actions graph in URP to check the camera texture diagnostics. The gallery and presets suites also accept --actions windows to build and run the Windows shader-identity check after the Web build.

The browser probes read back the rendered pixels and compare known references. A channel difference greater than 3 on a 0-255 scale counts as a changed pixel. The allowed difference for a reference pair is less than one pixel in 1,000. Feature controls exercise lighting, cutout, texture sampling, color transmission or property overrides as appropriate. Add PASS --frames after FIELD_SUITE in the Chromium command to capture the central region of each field case.

The test project contains the audit, player logs and test XML. The corpus and stress reports list the expected and observed decision for every shader and keyword combination. A missing shader or keyword, unexpected conversion or fallback, or incomplete report fails the run. The optional UI soft-mask case expects a fallback when its include package is absent. See the [upstream shader checks](../../Packages/com.fieldwork.web-shader-bridge/Documentation~/Real-shaders.md) for the cases and their source revisions.
