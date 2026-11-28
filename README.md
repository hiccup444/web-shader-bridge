# Web Shader Bridge

Find and fix materials that won't render in a Unity WebGL 2 build. Works with Built-in and URP. Desktop builds keep the original shaders.

## Quick start

1. In Unity's Package Manager, choose **+ > Install package from git URL** and paste this URL.

   ```text
   https://github.com/hiccup444/web-shader-bridge.git?path=/Packages/com.fieldwork.web-shader-bridge#v0.3.0-preview.12
   ```

2. Install **Web Build Support** for your Editor. In **File > Build Profiles**, switch to **Web** and add your scenes.
3. Open **Tools > Web Shader Bridge** and click **Prepare for Web**. Review any suggested replacements. Choose **Build and Run Web** to check the result in your browser.

To try one material, right-click it in the Project window and choose **Web Shader Bridge > Preview for WebGL 2**.

![Reviewing the Color Cards sample in Unity](Releases~/0.3.0-preview.11/Dashboard.jpg)

[Project guide](Packages/com.fieldwork.web-shader-bridge/Documentation~/index.md) | [Tested versions](Packages/com.fieldwork.web-shader-bridge/Documentation~/Compatibility.md) | [Downloads](https://github.com/hiccup444/web-shader-bridge/releases) | [MIT license](LICENSE)

If you uninstall after importing Color Cards, remove the sample's `Editor` folder first. You can keep its scene, materials, and shaders.
