# VertexLit particle checks in preview.5

Preview.5 introduced a Web-only replacement for the stock Legacy and Mobile VertexLit Blended particle shaders. In a URP project, preview the material and choose **Use URP/Particles/Lit on Web**. The preview describes differences in lighting, output alpha, UV transforms and Mobile fog. Existing generic rules can be reviewed and upgraded in the material window.

The [preview.5 test tarball](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.5/com.fieldwork.web-shader-bridge-0.3.0-preview.5-0df9a67f2d26.tgz) has SHA-256 `a628b5ad3d6dd154716ac5b9a55ff9ac40264aa83d33fc3b6e1efa0771db1ceb`. The [evidence archive](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.5/Evidence.zip) contains the named tests, seven frames per comparison, browser counts and Windows receipts.

| Run | Chrome | Firefox | Windows |
| --- | --- | --- | --- |
| 6000.0.65f1 / URP 17.0.4 | Both reference pairs matched | Both matched | Both original shaders and queues retained |
| 6000.3.17f1 / URP 17.3.0 | Both reference pairs matched | Both matched | Both original shaders and queues retained |
| Earlier preview.4 / 6000.0.65f1 | Both pairs differed at 4,204 pixels | Outside this run | Outside this run |

The URP references use an alpha-blended two-sided surface and textured emission. Every current browser comparison found zero pixels above four RGB channel levels. Switching the reference to opaque or disabling emission changed 4,204 pixels in each control. The generated queues were 3000 and 3109. Unity 6.0 also passed 114 package Edit Mode cases.

These focused checks cover two particle shaders. Preview.4 remains the tagged release with the full compatibility matrix. The comparison uses RGB frames and a stock URP lighting model. See the [later scene tests](../../../Releases~/0.3.0-preview.8/Verification.md) for output alpha, fog and per-vertex lighting.

Run `Verification~/vertexlit.py` with `--editor`, `--project` and `--package` from a checkout. Use an empty project directory. Add `--previous` to reproduce the preview.4 comparison in Chrome.
