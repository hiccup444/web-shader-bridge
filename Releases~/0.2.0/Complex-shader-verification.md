# Web Shader Bridge 0.2.0 verification

Release artifact: [com.fieldwork.web-shader-bridge-0.2.0.tgz](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.0/com.fieldwork.web-shader-bridge-0.2.0.tgz)

SHA-256: f817b157ff087a4772cee8120d0c48bd490fce35b7548d3cbb2c3ace8089d09f

Test records collected 2026-11-25 09:00 UTC. The evidence archive includes individual shader decisions, keyword sets, browser measurements, asset hashes, desktop shader names and test results. Its build and browser tables identify the exact tarball used in each run.

The exact shipping archive passed 1 recorded browser runs. Earlier runs are identified by their own hashes. An Editor regression on the shipping archive also confirmed that a generated Keijiro material variant inherits Concrete Albedo and retains its authored green tint. A new Built-in project installed the shipping tarball and ran WebBuild.Verify. The fresh URP install and final URP player rerun were still in progress at the 4 AM EST cutoff. The URP player and browser results below used earlier revisions.

## Installation and build

Install the .tgz through Package Manager using **Install package from tarball**. Switch the active build profile to **Web**, open **Tools > Web Shader Bridge**, then use **Scan**, **Preview** and **Apply**. Apply records a project-local plan. A normal player build or batch build validates the plan before using it.

| Tested configuration | Coverage |
| --- | --- |
| Unity 6000.0.65f1, Built-in | Clean tarball installation, WebGL 2, published materials, repeat builds, intentional failure and interruption, Windows D3D11 after Web. |
| Unity 6000.0.65f1, URP 17.0.4 | Separate projects for forward rendering and URP 2D. WebGL 2, terrain, particles, Shader Graph, water, instancing, sprites and published material presets. |
| Unity 6000.3.17f1, Built-in and URP 17.3.0 | Companion LTS gallery player checks. |
| Chrome 158.0.8127.37 and Firefox 160.0.1 on Windows | WebGL 2 browser readbacks. Chrome exercised ANGLE D3D11 on an NVIDIA GeForce RTX 4060 Ti. The published preset checks also ran with SwiftShader. |
| Addressables 2.7.6 and HDRP 17.0.4 | Separate Web catalog build and diagnostic in Addressables. HDRP rejection named the pipeline and the Graphics and Web quality settings to change. |

## Real shaders

The fixtures pin 198 upstream files from 12 repositories. Some checks use an unmodified published shader. Others introduce a desktop renderer restriction into a separate copy and compare the result with the published original. No third-party shader source or binaries are bundled in the release.

| Case | Observed result |
| --- | --- |
| DELTation toon, Lite and fur | All three unmodified shader families rendered magenta in the control player. Correcting the legacy URP tag fixed them. Ten published presets matched their independently corrected references, including transparency, emission and specular lighting. |
| UnityChan Toon Shader 2 | Kept the working raster shader and clipping material. A restricted four-pass shader matched the original. A tessellated material used an explicitly selected raster sibling. |
| Roystan toon | A converted forward pass retained the linked shadow caster, source texture, tiling and offset. After the material-copy fix the render differed at zero of 102,400 sampled pixels. |
| Keijiro triplanar | Both published presets retained their albedo textures, normals and occlusion. Restricted surface shader copies matched the original concrete and tile materials. |
| Cyanilux lighting and bmjoy water | The Toon graph rendered in the gallery, and the ShadowReceiver graph compiled. The water graph responded to a change below the surface at 99,200 of 102,400 pixels. Missing camera color and depth textures each produced a separate advisory. |
| Built-in transparent water and UIEffect | A restricted GrabPass water shader retained refraction. Particle billboard, terrain and sprite materials rendered in the component scenes. Switching sepia off changed pixels in the canvas readbacks (Grab-B 34267/102400, Field-urp 34279/102400). The soft-mask variant reported its missing include when the extension was absent and compiled when supplied. |
| KinoGlitch and texture arrays | Analog and digital effects matched the published originals. Disabling their effects changed 15,585 and 16,384 pixels respectively in 128 x 128 readbacks. Switching slices changed all 16,384 pixels in the two-layer array fixture. |
| Instancing and 2D lighting | The instanced URP material drew distinct red and blue instances in one draw. The normal-mapped sprite matched its original under red, blue and combined lights. |
| Resources and material state | A Material Variant loaded by string kept its tint. Players checked custom tag overrides, a disabled shadow-caster pass and render queue 2475. |
| Shader and material remapping | A UnityChan cutout mapped to URP Lit retained texture scale, normals and alpha clipping. Disabling the normal map changed 82,531 pixels. Disabling cutoff changed 17,838. |
| Poiyomi Toon | Unity's GLES3 compiler accepted the Poiyomi Toon 9.3 and 10.0 base and emission materials after lowering the five target-5.0 passes. Browser fidelity for this pair remains unverified. Chrome linked 4 of 4 Unity-generated base-pass programs in a separate WebGL 2 driver probe with the WebGL uniform-location capability set to zero. |

## Compiler and build checks

| Keyword matrix | Kept | Converted | Unresolved |
| --- | ---: | ---: | ---: |
| Built-in | 344 | 0 | 0 |
| URP | 304 | 128 | 0 |

These counts are shader and keyword combinations. The separate corpus includes deliberate unsupported cases. Geometry grass, tessellation without a raster implementation, and a material requesting random-write buffers receive fallback diagnostics. A material sharing the same shader with the buffer feature off keeps the original. Diagnostics include the pass and active keywords that Unity exposes.

The release suite checks shared materials, nested shader includes, failed conversions, property and keyword remapping, stale approvals, removed generated subassets, and preservation of material state. The lifecycle test terminated a disposable editor after the Web build entered its checkpoint, then rebuilt, repeated the build and ran a Windows player using the desktop shader names.

A separate control project reproduced Unity changing a source Simple Lit material during a native material copy. The change set queue 2450, the TransparentCutout tag and alpha-to-coverage. Copying from a temporary material preserved the source values and the original file hash after saving. Both control traces are in the evidence archive.

## Interpreting the renders

The gallery compares a 320 x 320 pixel readback against a reference after the lighting settles. An RGB channel difference greater than 3/255 counts as a changed pixel. The allowed difference is under one pixel in 1,000. The specialized effects have their own controls for visibility, transmission, light color, slice selection or instancing. A web control that intentionally renders magenta is marked CONTROL.

External Addressables catalogs and bundles need their own Web materials and content builds. Register player-side materials, prefabs and other serialized roots for dynamic loads. Runtime-only shader selection, global keyword changes, project renderer features and target-device limits need a player test. Each WebGL-incompatible GPU effect needs an authored raster or CPU implementation.

See WebGL-shader-checks.png for the browser captures and [Shader-verification-evidence.zip](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.0/Shader-verification-evidence.zip) for the per-case data.
