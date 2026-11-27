# Web Shader Bridge 0.3.0-preview.3

## Projectors and camera textures

A Screen Space decal covered 1,600 green pixels before and after installing the package. In the shared-shader scene, hiding the original projector removed all 288 blue pixels while the green replacement stayed visible. Chrome and Firefox agreed on Unity 6000.0.65f1 / URP 17.0.4 and 6000.3.17f1 / URP 17.3.0.

Each Editor passed 29 projector and depth checks. Both browsers sampled moving geometry in six depth configurations under Render Graph and Compatibility Mode. On Unity 6.3 the compatibility build required the Web `URP_COMPATIBILITY_MODE` define. The initial compile failure is separate from the completed run.

Unity 6.0 checked all 58 official Shader Graph examples and 10 cases involving cameras, renderer features and explicit passes. Preview.2 failed eight of those ten and rejected the stock projector.

## Regression matrix

| Unity 6000.0.65f1 | Built-in | URP 17.0.4 |
| --- | ---: | ---: |
| Shader corpus | 58/58 | 95/95 |
| Keyword combinations | 344/344 | 432/432 |
| Community shaders and passes | 84/84 | 47/47 |
| Edit Mode tests in clean tarball installs | 73/73 | 99/99 |

Both clean installs rendered Color Cards in Chrome and Firefox, recovered from interrupted Web builds, rebuilt and ran on Windows with the original shaders. Eight Standard materials matched the stock URP references. The release also covered 13 build regressions, 42 native shader cases, Addressables, HDRP and the Unity 6.3 Web Build Profile.

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.3/com.fieldwork.web-shader-bridge-0.3.0-preview.3.tgz) | [Test data](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.3/Verification.zip)

Tarball SHA-256 `5f87c1585160145d0248391f51347dad8c11e379b3f5af12af889d8e7a633280`
