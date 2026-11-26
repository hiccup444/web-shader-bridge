# Web Shader Bridge

Prepare Built-in and URP materials for a WebGL 2 player in Unity 6.

1. Switch to **Web** in **File > Build Profiles**.
2. Open **Tools > Web Shader Bridge** and click **Prepare for Web**.
3. Review the materials that need a replacement and any missing camera textures. When the window says **Ready to build**, build from the Web profile.

Right-click a material or Shader Graph and choose **Web Shader Bridge > Preview for WebGL 2** to check one asset. Use **Draw as** to check a surface, a URP decal projector or a renderer feature pass. Import **Color Cards** from the package's **Samples** tab for an example.

Legacy Diffuse fade and cutout materials have a Simple Lit replacement. Legacy and Mobile VertexLit Blended particles use Particles/Lit. Review older rules under **Upgrade earlier material replacements**.

For Built-in Standard particle materials, review the matching URP particle shader to carry the source blend, flipbook and fade settings into the Web build.

See the [project guide](Documentation~/index.md) and [compatibility notes](Documentation~/Compatibility.md).
