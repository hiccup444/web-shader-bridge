# Web Shader Bridge 0.3.0-preview.5

## VertexLit Blended particles

| Run | Chrome | Firefox | Windows |
| --- | --- | --- | --- |
| 6000.0.65f1 / URP 17.0.4 | Both reference pairs matched | Both matched | Both original shaders and queues retained |
| 6000.3.17f1 / URP 17.3.0 | Both reference pairs matched | Both matched | Both original shaders and queues retained |
| Earlier preview.4 / 6000.0.65f1 | Both pairs differed at 4,204 pixels | Outside this run | Outside this run |

The Legacy and Mobile Web replacements matched the stock URP particle references in RGB. Switching to opaque or turning emission off changed 4,204 pixels. Windows kept both originals and their queues (3000 and 3109). Unity 6.0 passed 114 Edit Mode tests.

[Output alpha, Mobile fog and per-vertex lighting in preview.8](../../../Releases~/0.3.0-preview.8/Verification.md)

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.5/com.fieldwork.web-shader-bridge-0.3.0-preview.5-0df9a67f2d26.tgz) | [Test data](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.5/Evidence.zip)

Tarball SHA-256 `a628b5ad3d6dd154716ac5b9a55ff9ac40264aa83d33fc3b6e1efa0771db1ceb`
