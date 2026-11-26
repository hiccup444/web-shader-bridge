# Legacy material development checks

This candidate offers Web-only replacements for four stock Built-in materials used in URP. In Package Manager, choose **Install package from git URL** and paste the following URL.

```text
https://github.com/hiccup444/web-shader-bridge.git?path=/Packages/com.fieldwork.web-shader-bridge#v0.3.0-preview.6
```

Right-click a material in the Project window, choose **Web Shader Bridge > Preview for WebGL 2**, then review the suggested shader and choose **Use ... on Web**.

| Original shader | Suggested Web shader | Settings checked |
| --- | --- | --- |
| Legacy Shaders/Transparent/Diffuse | URP/Simple Lit | Alpha blending, depth writes off, texture tiling, offset and tint |
| Legacy Shaders/Transparent/Cutout/Diffuse | URP/Simple Lit | Alpha cutoff, depth writes on, texture tiling, offset and a custom render queue |
| Legacy Shaders/Particles/VertexLit Blended | URP/Particles/Lit | Two-sided alpha blending, textured emission and queue |
| Mobile/Particles/VertexLit Blended | URP/Particles/Lit | Two-sided alpha blending, textured emission and a custom queue |

If an earlier Lit replacement made a Legacy Diffuse material opaque, open **Upgrade earlier material replacements** and choose **Use Simple Lit surface settings on Web**. The bridge checks whether the new shader can keep your property and keyword mappings. An override that would turn off the cutout opens for manual review.

The [candidate tarball](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.6/com.fieldwork.web-shader-bridge-0.3.0-preview.6-3b2f864ed452.tgz) has SHA-256 `c9d38e0fe82e7860c94433115d6e3a4a3b296b532e10b9d41ea423b50e9d4ec0`. All 99 files match the package tree. The [evidence archive](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.6/Evidence.zip) includes named Editor results, browser and Windows receipts, and detailed compiler rows.

## Completed on this tarball

Unity 6000.0.65f1 with URP 17.0.4 passed 117/117 package Edit Mode tests, including 13 focused cases for renderer feature shader references, draw context, duplicate UsePass names and authored fallbacks. Chrome and Firefox matched all four independently configured URP references with zero pixels above a four-level RGB difference. Both Windows players retained their original shaders after the Web builds.

In the surface player the opaque control differed at 3188 pixels and changing the cutoff changed 809 pixels. The Web copy kept queues 3000 and 2468 and the corresponding depth-write states. In the particle player changing opacity or emission changed 4204 pixels. The two particle queues were 3000 and 3109.

A fresh Built-in project with no URP or Addressables dependency imported Color Cards, passed 73/73 package Edit Mode tests and rendered the sample in Chrome using WebGL 2.

A fresh Unity 6000.0.65f1 project installed the documented development Git URL at commit `d5da1fee0bd237bdefb1fcdedd848afc280a72dc` and imported Color Cards. All 99 package files at that commit matched the tarball.

Unity 6000.3.17f1 / URP 17.3.0 also ran the two VertexLit particle replacements on this final tarball. Both browsers matched the URP references, and its Windows player kept both original shaders and queues.

The same 117 named package Edit Mode cases also passed in Unity 6000.3.17f1 with URP 17.3.0.

The project window upgrade and manual-review checks also passed in the freshly installed URP project.

The Built-in sample then completed an incremental Web rebuild and a Windows build. Its Direct3D 11 player confirmed the original materials.

The Unity project window opened through the Tools menu and listed both older rules. Preview kept the saved rule and plan bytes intact. The same handler as the upgrade button applied the safe fade mapping, while the cutout's conflicting keyword stayed in manual review.

A fresh project also ran the 15 original stock shaders and a URP control before installing the candidate. The five working originals and the control kept their RGB readback checksums. The audit flagged the ten shaders that drew nothing. That project then built and ran the reviewed fade and cutout replacements in both browsers and checked the original Windows materials.

All 1,060 Built-in and URP compiler results matched their expected decisions across the six original corpus, keyword and community tables. The archive contains the six raw TSVs and one combined row-by-row table.

## Scope

The [tagged preview.4 release](../../../Releases~/0.3.0-preview.4/Verification.md) ran the complete build matrix. The [earlier VertexLit-only candidate](../VertexLit/README.md) also ran in Unity 6000.3.17f1 with URP 17.3.0. Those runs used different tarballs. The final combined checks above list the workflows exercised on this tarball.

The particle reference compares RGB in URP. Effects that depend on output alpha, Mobile fog or original per-vertex lighting still need a scene test. Legacy Transparent/Specular needs a separately reviewed fallback.

Run `Verification~/legacy-surfaces.py` with an empty project and the prepared Standard surface fixture. Run `Verification~/vertexlit.py` for the particle comparisons.
