# Web Shader Bridge 0.3.0-preview.4

## Particle materials

| Editor / URP | Chrome pairs | Firefox pairs | Effect controls per browser | Windows original materials |
| --- | ---: | ---: | ---: | ---: |
| 6000.0.65f1 / 17.0.4 | 22/22 | 22/22 | 16/16 | 22/22 |
| 6000.3.17f1 / 17.3.0 | 22/22 | 22/22 | 16/16 | 22/22 |
| 6000.0.65f1 / 17.0.4 (Linear) | 22/22 | 22/22 | 16/16 | 22/22 |

Both Standard particle shaders used seven blend modes. The extra cases covered flipbooks, soft particles, emission, distortion, camera fade and custom queues. Zero pixels exceeded the four-level RGB tolerance in the 112 by 112 comparisons. Preview.3 failed 19 of the 22 pairs. Stock URP uses emitter UVs, so materials that depend on tiling, offset or a particular camera fade may need a custom shader.

Of 15 stock surface shaders, five drew in native URP and retained their RGB checksums. The audit flagged the ten that drew nothing. Of 14 stock Legacy and Mobile particle shaders, 12 drew in native URP. Both VertexLit Blended shaders drew nothing. These tests used one material setup per shader. The default Lit suggestion in preview.4 started opaque. [Later legacy material fixes](../../Verification~/Results~/LegacySurfaces/README.md)

## Release matrix

| Unity 6000.0.65f1 | Built-in | URP 17.0.4 |
| --- | ---: | ---: |
| Shader corpus | 58/58 | 95/95 |
| Keyword combinations | 344/344 | 432/432 |
| Community shaders and passes | 84/84 | 47/47 |
| Clean-install Edit Mode tests | 73/73 | 112/112 |

The archive contains all 1,060 compiler decisions. Fresh Built-in and URP projects imported Color Cards, recovered from interrupted Web builds, rebuilt, and used the original shaders on Windows. The gallery projects reused prepared scenes and rebuilt against this tarball.

Other runs covered 58 Shader Graph examples, 10 custom draw cases, 13 build regressions, 42 native shader conditions, eight Standard material pairs, HDRP and a separate Addressables catalog. Both Editors passed 29 decal and camera checks each. The Unity 6.3 Web quality profile built and rendered in Chrome. Browser versions were Chrome 158.0.8127.37 and Firefox 160.0.1 on Windows.

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.4/com.fieldwork.web-shader-bridge-0.3.0-preview.4.tgz) | [Test data](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.4/Verification.zip)

Tarball SHA-256 `c1bf0976b796cb55eb3a927687463a583f38396600ab93de3c3449d73afb99da`
