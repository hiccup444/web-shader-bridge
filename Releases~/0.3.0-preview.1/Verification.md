# Web Shader Bridge 0.3.0-preview.1

## Material review and Shader Graph

On Unity 6000.0.65f1 with URP 17.0.4, the material window converted two renderer lists and applied a reviewed URP/Lit replacement to a GrabPass glass material. Chrome and Firefox rendered the glass against a stock URP reference. Windows used the original. Web-only camera texture and depth-copy repairs preserved the desktop quality assignments.

Of 58 official Shader Graph 17.0.4 examples, 41 reported a missing subgraph when the shared sample assets were omitted. With those assets installed, 47 were ready for a mesh draw and 11 needed review. A separate water test checked the transparent Web queue, the edge detection test required camera depth, and a broken Fern include named its Custom Function.

## Compiler matrix

| Suite | Built-in | URP 17.0.4 |
| --- | ---: | ---: |
| Shader corpus | 58/58 | 95/95 |
| Keyword matrix | 344/344 | 432/432 |
| Community shaders and explicit passes | 84/84 | 47/47 |
| Total | 486/486 | 574/574 |

Both clean projects passed Edit Mode (70 Built-in, 82 URP), recovered from interrupted Web builds and built for Windows. Chrome 158.0.8127.37 and Firefox 160.0.1 ran the sample, gallery and community players. The native player covered 42 shader cases. Unity 6000.3.17f1 ran the galleries and Edit Mode tests with Built-in and URP 17.3.0.

Indexed renderer features could still report texture requirements from another renderer using the same material. Check the camera and pass before changing settings.

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.1/com.fieldwork.web-shader-bridge-0.3.0-preview.1.tgz) | [Test data](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.1/Verification.zip)

Tarball SHA-256 `430c26120c85b84d7494e7f83ba43424b8169c0e454e9709562c2151e1202e48`
