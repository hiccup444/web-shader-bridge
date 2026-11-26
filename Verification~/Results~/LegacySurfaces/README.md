# Legacy material development checks

This candidate offers Web-only replacements for four stock Built-in materials used in URP. Preview a material in the Project window, review its suggested shader and choose **Use ... on Web**.

| Original shader | Suggested Web shader | Settings checked |
| --- | --- | --- |
| Legacy Shaders/Transparent/Diffuse | URP/Simple Lit | Alpha blending, depth writes off, texture tiling, offset and tint |
| Legacy Shaders/Transparent/Cutout/Diffuse | URP/Simple Lit | Alpha cutoff, depth writes on, texture tiling, offset and a custom render queue |
| Legacy Shaders/Particles/VertexLit Blended | URP/Particles/Lit | Two-sided alpha blending, textured emission and queue |
| Mobile/Particles/VertexLit Blended | URP/Particles/Lit | Two-sided alpha blending, textured emission and a custom queue |

If an earlier Lit replacement made a Legacy Diffuse material opaque, open **Upgrade earlier material replacements** and choose **Use Simple Lit surface settings on Web**. The bridge checks whether the new shader can keep your property and keyword mappings. An override that would turn off the cutout opens for manual review.

The [candidate tarball](com.fieldwork.web-shader-bridge-0.3.0-preview.6-3b2f864ed452.tgz) has SHA-256 `c9d38e0fe82e7860c94433115d6e3a4a3b296b532e10b9d41ea423b50e9d4ec0`. All 99 files match the package tree. The [evidence archive](Evidence.zip) includes named Editor results, browser and Windows receipts, and detailed compiler rows.

## Completed on this tarball

Unity 6000.0.65f1 with URP 17.0.4 passed 117/117 package Edit Mode tests. Chrome and Firefox matched all four independently configured URP references with zero pixels above a four-level RGB difference. Both Windows players retained their original shaders after the Web builds.

In the surface player the opaque control differed at 3188 pixels and changing the cutoff changed 809 pixels. The Web copy kept queues 3000 and 2468 and the corresponding depth-write states. In the particle player changing opacity or emission changed 4204 pixels. The two particle queues were 3000 and 3109.

A fresh Unity 6000.0.65f1 project installed the documented development Git URL at commit `d5da1fee0bd237bdefb1fcdedd848afc280a72dc` and imported Color Cards. All 99 package files at that commit matched the tarball.

The Unity project window opened through the Tools menu and listed both older rules. Preview kept the saved rule and plan bytes intact. The same handler as the upgrade button applied the safe fade mapping, while the cutout's conflicting keyword stayed in manual review.

716 of 1,060 compiler cases completed on this exact candidate. The archive contains each completed table and identifies the suites still pending.

## Scope

The [tagged preview.4 release](../../../Releases~/0.3.0-preview.4/Verification.md) ran the complete build matrix. The [earlier VertexLit-only candidate](../VertexLit/README.md) also ran in Unity 6000.3.17f1 with URP 17.3.0. Those runs used different tarballs. The final combined checks above list the workflows exercised on this tarball.

The particle reference compares RGB in URP. Effects that depend on output alpha, Mobile fog or original per-vertex lighting still need a scene test. Legacy Transparent/Specular needs a separately reviewed fallback.

Run `Verification~/legacy-surfaces.py` with an empty project and the prepared Standard surface fixture. Run `Verification~/vertexlit.py` for the particle comparisons.
