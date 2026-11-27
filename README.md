# Web Shader Bridge

Check Unity materials for WebGL 2 and fix incompatible shaders in the Editor. Supports URP and Built-in. Approved replacements apply to the Web player. Desktop builds keep the original materials.

## Quick start

1. Open **Package Manager** from Unity's **Window** menu. Choose **+ > Install package from git URL** and paste this URL.

   ```text
   https://github.com/hiccup444/web-shader-bridge.git?path=/Packages/com.fieldwork.web-shader-bridge#v0.3.0-preview.7
   ```

2. Install **Web Build Support** for your Editor in Unity Hub. Switch to **Web** in **File > Build Profiles** and add your scenes.
3. Right-click a material and choose **Web Shader Bridge > Preview for WebGL 2**. If it needs a replacement, review the suggested appearance and choose **Use ... on Web**.
4. Open **Tools > Web Shader Bridge** and click **Prepare for Web** to check the project. When it says **Ready to build**, use **Build** or **Build and Run** in Build Profiles.

Migrating transparent materials from Built-in? The preview offers **Simple Lit** for Legacy Diffuse fade and cutout materials and **Particles/Lit** for the Legacy and Mobile VertexLit Blended shaders. If an older rule made a material opaque, choose **Upgrade earlier material replacements**.

[Project guide](Packages/com.fieldwork.web-shader-bridge/Documentation~/index.md) | [Tested versions and limits](Packages/com.fieldwork.web-shader-bridge/Documentation~/Compatibility.md) | [Release downloads](https://github.com/hiccup444/web-shader-bridge/releases/tag/v0.3.0-preview.7) | [MIT license](LICENSE)
