# Upstream shader checks

The fixtures exercise published shaders and materials in separate Built-in and URP projects. A restricted copy is a regression input made by adding a desktop renderer list or raising a target. The upstream shader remains the visual reference.

| Source | Check |
| --- | --- |
| UnityChan Toon Shader 2 | Keep the opaque and clipping raster shaders. Convert a restricted four-pass copy. Map a tessellated material to the family's raster shader. Compare the result with the raster material. [Source](https://github.com/unity3d-jp/UnityChanToonShaderVer2_Project/tree/add3a5afb97f7cc62393b6d63f91ce2525d3ebbb) |
| DELTation URP Toon Shader | Repair the old pipeline tag on the full, Lite, fur, and custom instanced shaders. Exercise the material passes and ten published presets, including emission, transparency, rim and specular lighting. References use the canonical pipeline tag. [Source](https://github.com/Delt06/urp-toon-shader/tree/6981f7dc931b53a0bd797725f4dac30b824041d7) |
| Cyanilux custom lighting | Keep the Toon and ShadowReceiver graphs with their custom lighting includes. Render the Toon graph in the gallery. [Source](https://github.com/Cyanilux/URP_ShaderGraphCustomLighting/tree/92b8718f8537a45a831d14b87099879bf006c885) |
| Keijiro StandardTriplanar | Keep the original Built-in surface shader. Compare a restricted copy using the author's concrete and tile textures, normals and occlusion maps. [Source](https://github.com/keijiro/StandardTriplanar/tree/33544a08761f8f028f5e76785c697ad3df7370e4) |
| Daniel Shervheim stylized water | Exercise Built-in GrabPass and compare a restricted copy with the original over a visible bottom. [Source](https://github.com/danielshervheim/unity-stylized-water/tree/d209d15bd8af8404b55c149ea3e9d8e1b7d453b3) |
| bmjoy water | Use the URP graph and its depth-fade and UV subgraphs. Change the color below the water and read back the result. Check diagnostics with camera color and depth textures disabled. [Source](https://github.com/bmjoy/shader-water-unity/tree/a8d1ac2dac37200120e1b2b86414dd073df49141) |
| UIEffect and SoftMaskForUGUI | Render the UIEffect shader on a CanvasRenderer. Probe its soft-mask keyword with the optional include absent and present. [UIEffect](https://github.com/mob-sakai/UIEffect/tree/95500b6c7301d0d8f5cf395ef7311effc0c55196), [SoftMask](https://github.com/mob-sakai/SoftMaskForUGUI/tree/8e5e5318cf0b8f30a491ae7fe5973bb32570f108) |
| KinoGlitch | Run the analog and digital image effects with Graphics.Blit. Compare restricted copies against the original shaders with the effect on and off. [Source](https://github.com/keijiro/KinoGlitch/tree/e102950361c260aba8967d55f14212b5a70f4cce) |
| Roystan grass | Report the geometry and tessellation stages. A Web implementation needs blades from a mesh, CPU code or another raster technique. [Source](https://github.com/IronWarrior/UnityGrassGeometryShader/tree/efd2eb0d2962be0abdc36cc3fa3fc85b70da6e25) |
| Roystan toon | Convert a restricted forward pass while preserving the linked shadow caster from another shader. [Source](https://github.com/IronWarrior/UnityToonShader/tree/4095d68736e5051d6ebba32210863385bc858017) |
| Poiyomi Toon 9.3 and 10.0 | The Built-in avatar fixture uses the published five-pass shaders and separate base and emission materials. Its reference edits the shader target explicitly. [Source](https://github.com/poiyomi/PoiyomiToonShader/tree/d06bec7815cb9cb58fd345ff58bb45dc7b7359b2) |

The stock Unity cases cover Standard, URP Lit and Simple Lit, particles, terrain, sprites, vegetation and skyboxes. Compiler rows state the material keywords used. Separate browser probes cover the renders described above. Renderer features, scripts, global keyword changes and platform limits in the shipping project still matter.

Run the fixtures from Verification~/RealShaders~. The verification report beside the release tarball records the exact artifact, editor versions, browser results and remaining limits.
