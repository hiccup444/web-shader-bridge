# Third-party shader tests

The source links point to the versions used in the tests. Where the table says "restricted copy", the test added a desktop renderer restriction or raised the shader target on a copy, then compared its Web output with the original.

| Source | Cases tested |
| --- | --- |
| UnityChan Toon Shader 2 | Opaque and clipping shaders, a restricted four-pass copy and a tessellation-to-raster fallback. [Source](https://github.com/unity3d-jp/UnityChanToonShaderVer2_Project/tree/add3a5afb97f7cc62393b6d63f91ce2525d3ebbb) |
| DELTation URP Toon Shader | Old URP tag on the full, Lite, fur and instanced shaders. Ten material presets. [Source](https://github.com/Delt06/urp-toon-shader/tree/6981f7dc931b53a0bd797725f4dac30b824041d7) |
| Cyanilux custom lighting | Toon and ShadowReceiver graphs with custom lighting includes. Toon rendered in the gallery. [Source](https://github.com/Cyanilux/URP_ShaderGraphCustomLighting/tree/92b8718f8537a45a831d14b87099879bf006c885) |
| Keijiro StandardTriplanar | Concrete and tile presets with albedo, normals and occlusion on a restricted surface shader. [Source](https://github.com/keijiro/StandardTriplanar/tree/33544a08761f8f028f5e76785c697ad3df7370e4) |
| Daniel Shervheim stylized water | GrabPass refraction over a visible bottom. [Source](https://github.com/danielshervheim/unity-stylized-water/tree/d209d15bd8af8404b55c149ea3e9d8e1b7d453b3) |
| bmjoy water | Depth fade, subgraphs and diagnostics for missing camera color or depth. [Source](https://github.com/bmjoy/shader-water-unity/tree/a8d1ac2dac37200120e1b2b86414dd073df49141) |
| UIEffect and SoftMaskForUGUI | Canvas rendering and the soft-mask keyword, with and without the optional include. [UIEffect](https://github.com/mob-sakai/UIEffect/tree/95500b6c7301d0d8f5cf395ef7311effc0c55196) [SoftMask](https://github.com/mob-sakai/SoftMaskForUGUI/tree/8e5e5318cf0b8f30a491ae7fe5973bb32570f108) |
| KinoGlitch | Analog and digital blits with the effects on and off. [Source](https://github.com/keijiro/KinoGlitch/tree/e102950361c260aba8967d55f14212b5a70f4cce) |
| Roystan grass | Geometry and tessellation diagnostics. The grass needs another way to generate blades on Web. [Source](https://github.com/IronWarrior/UnityGrassGeometryShader/tree/efd2eb0d2962be0abdc36cc3fa3fc85b70da6e25) |
| Roystan toon | Restricted forward pass with a linked shadow caster. [Source](https://github.com/IronWarrior/UnityToonShader/tree/4095d68736e5051d6ebba32210863385bc858017) |
| Poiyomi Toon 9.3 and 10.0 | Four base and emission materials, including the 10.0 integer cluster mask. [Source](https://github.com/poiyomi/PoiyomiToonShader/tree/d06bec7815cb9cb58fd345ff58bb45dc7b7359b2) |
| Mochie's Unity Shaders | Standard, Lite, Mobile, LED, Glass, Water and Particle cases. Includes missing LTCGI and a Mobile-to-Standard normal-map remap. [Source](https://github.com/MochiesCode/Mochies-Unity-Shaders/tree/cf00c152ca5d62b599d386b82b0809253625b4dd) |
| NiloCat URP Toon | Clipped forward and shadow passes with the URP LOD cross-fade helper. [Source](https://github.com/ColinLeung-NiloCat/UnityURPToonLitShaderExample/tree/fbe276e0df1d1f9379e13581c20b6a080a1a6977) |
| Keijiro NoiseShader and KinoBokeh | Noise frequency changes and two explicit Bokeh blit passes. [NoiseShader](https://github.com/keijiro/NoiseShader/tree/550100d4a74de1ba90eb1b8e90f25f9dbeec28d2) [KinoBokeh](https://github.com/keijiro/KinoBokeh/tree/34d807576baeb6ba64a6637f447e29a9a3860c4e) |
| Unity UI Extensions | UI particle, additive, blend and cutout variants in both pipelines. Legacy vertex-lit needs a URP fallback. [Source](https://github.com/Unity-UI-Extensions/com.unity.uiextensions/tree/d47f838ba918bbb9b26f242bd944940a711f525f) |
| TextMesh Pro | Full and mobile distance-field text on a Canvas with an atlas, outline and underlay. |

[Run the shader tests](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.2/Verification~/RealShaders~/README.md)
