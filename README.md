# Web Shader Bridge

If a material looks fine in the Unity Editor but disappears in a WebGL 2 build, Web Shader Bridge can show you which shader is causing it. You can try a fix on that material and keep the original for desktop builds. It works with URP and the Built-in Render Pipeline.

## Quick start

1. In Unity's Package Manager, open the + menu, choose Install package from git URL and paste this URL.

   ```text
   https://github.com/hiccup444/web-shader-bridge.git?path=/Packages/com.fieldwork.web-shader-bridge#v0.3.2
   ```

2. In Unity Hub, add Web Build Support to your Editor install. Back in the Editor, switch to Web under File > Build Profiles and add the scenes you want to build.
3. Open Tools > Web Shader Bridge and click **Prepare for Web**. Review the proposed changes. When a replacement might look different, you can compare it with the original in Scene view before accepting it.
4. Click Build and Run Web to try your scene in a browser.

For a single material, right-click it in the Project window and choose Web Shader Bridge > Preview for WebGL 2.

![Reviewing the Color Cards sample in Unity](Releases~/0.3.0-preview.11/Dashboard.jpg)

[Project guide](Packages/com.fieldwork.web-shader-bridge/Documentation~/index.md) | [Tested versions](Packages/com.fieldwork.web-shader-bridge/Documentation~/Compatibility.md) | [Downloads](https://github.com/hiccup444/web-shader-bridge/releases) | [MIT license](LICENSE)
