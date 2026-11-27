# Web Shader Bridge

Find and fix materials that won't render in a Unity WebGL 2 build. Works with Built-in and URP. Desktop builds keep the original shaders.

## Quick start

1. In Unity's Package Manager, choose **+ > Install package from git URL** and paste this URL.

   ```text
   https://github.com/hiccup444/web-shader-bridge.git?path=/Packages/com.fieldwork.web-shader-bridge#v0.3.0-preview.10
   ```

2. Install **Web Build Support** for your Editor. In **File > Build Profiles**, switch to **Web** and add your scenes.
3. Open **Tools > Web Shader Bridge** and click **Fix all safe changes**. Review any suggested replacements. When the window says **Ready to build**, build from your Web profile.

To try one material, right-click it in the Project window and choose **Web Shader Bridge > Preview for WebGL 2**.

[Project guide](Packages/com.fieldwork.web-shader-bridge/Documentation~/index.md) | [Tested versions](Packages/com.fieldwork.web-shader-bridge/Documentation~/Compatibility.md) | [Downloads](https://github.com/hiccup444/web-shader-bridge/releases) | [MIT license](LICENSE)
