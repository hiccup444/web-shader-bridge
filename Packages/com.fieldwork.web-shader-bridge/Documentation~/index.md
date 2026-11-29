# Project guide

## Try one material

Right-click a material, shader or Shader Graph in the Project window and choose **Web Shader Bridge > Preview for WebGL 2**. Under Draw as, pick what uses the material. A decal projector, for instance, draws a different pass than a mesh.

The preview shows which properties a replacement keeps. To see both materials side by side on your own mesh, select the scene object that uses the material and click Compare in Scene view. For camera effects or particles with custom vertex streams, I'd try the actual scene in a browser.

The button names the shader you're accepting, for example "Use URP/Lit on Web". When the preview offers a shader edit, Save Web shader copy exports it to a separate file.

## Prepare a project

You'll need Web Build Support installed for your version of Unity. In File > Build Profiles, switch to Web and add the scenes you want in the player.

1. Open Tools > Web Shader Bridge and click **Prepare for Web**. The window shows the proposed shader edits and any camera textures it needs to enable. Choose Apply changes when you're ready.
2. Look under Review changes to appearance for materials that need a decision. Expand a shader to compare the materials that use it. You can approve one material or the group shown on the current page.
3. Click Build and Run Web to open your scene in a browser. Run preparation again after changing a material, scene or build setting.

Revert last preparation restores the previous material plan and Web quality settings, including replacements you approved individually. If you've edited those files since then, the window flags the conflict and keeps your edits.

### Advanced options

Use Scan to check the original shaders. Canceling leaves your saved plan alone. When you want to try a fix, run Preview and look it over before clicking Apply. Run Apply again after removing a rule to clean up its generated assets. A change to a shader input or keyword can bring a material back for review.

The scan and preview log is at `Library/WebShaderBridge/audit.txt`. Report a problem saves the findings, Editor version, build profile and scene paths in one text file. Give it a look before attaching it to an issue.

## URP settings

In **Rendering settings**, choose the quality level your web build uses. Changes go into copies of the pipeline and renderer assets under `Assets/WebShaderBridge/Quality` so your desktop settings stay intact. Unity 6.0 uses the Web platform's quality levels. In Unity 6.3, a Web profile with its own quality list gets a copy of the level you change.

### Missing scene color or depth

For Scene Color, enable Opaque Texture. For Scene Depth, enable Depth Texture. Check the camera that draws the effect. If Render Objects reads scene color too early, move its event to Before Rendering Transparents or later. If a renderer feature supplies the texture itself, confirm it as the provider once you've checked that it runs before the pass.

The project scan checks camera overrides and the pass selected by Full Screen Pass or Render Objects. It recognizes camera texture reads in Shader Graph and Unity's URP particle shaders. For handwritten water, refraction or depth-fade shaders, check the texture settings on the pipeline and camera, then try the effect in the player. For a missing subgraph or a failed Custom Function, Open Shader Graph takes you to the graph.

### Lighting and decals

- Forward+ with additional light shadows can make lit objects disappear or freeze the player in some versions of Chrome on Windows. Switch to Forward to keep the shadows, or turn off additional light shadows to keep Forward+. [UUM-79248](https://issuetracker.unity.com/issues/22047), [UUM-111609](https://issuetracker.unity.com/issues/13594)
- URP skips DBuffer decals on WebGL 2. Switch the affected quality level to Screen Space decals, then check how they blend with the surface.
- For scenes that use realtime GI, bake the indirect lighting. Check directional lightmaps in the browser. To switch to a non-directional bake, change Directional Mode and regenerate the lighting. [Unity Web graphics](https://docs.unity3d.com/6000.0/Documentation/Manual/webgl-graphics.html)

HDR, MSAA and bloom are under Optional speedups. I'd start there if the scene looks right but runs slowly.

## Built-in materials in URP

These replacements apply to the web build. If you're moving the whole project to URP, Unity's Render Pipeline Converter can update the source materials for every platform. To revisit a rule you already use, choose Upgrade earlier material replacements.

Standard and Standard (Specular setup) map to **URP/Lit**. A transparent material keeps its surface mode, and the mapping carries over highlights, gloss map, cutoff and render queue. Detail maps that use UV1 need a custom fallback.

For Legacy Transparent/Diffuse and Transparent/Cutout/Diffuse, URP/Simple Lit keeps the fade or cutoff along with the tint and texture layout. Legacy Transparent/Specular needs a custom fallback.

### Particle materials

Particles/Standard Surface and Particles/Standard Unlit each have a matching URP particle shader. Check the flipbook, emission and blend mode in motion. Soft particles need the depth texture, and distortion needs the opaque texture. Check UV tiling and Multiply camera fades in the player.

For Legacy or Mobile Particles/VertexLit Blended, the suggestion is URP/Particles/Lit. It keeps two-sided blending and textured emission, but URP lights each pixel. A small point light can look different as the particles pass it. Check fog in your scene, and check the output alpha if you composite the effect.

## Fallback rules

Set Shader and Fallback for a shared rule. A rule with Material and Fallback takes priority for that one material. Use "Always Use On Web" when the original compiles but looks wrong in the browser. If Unity picks a fallback declared in the shader itself, "Try the original passes" tests the shader's own passes.

Properties and keywords with matching names carry over. For example, to move a texture from `_MainTex` to `_BaseMap`, enter those names under From and To. The rule copies tiling and offset too. Keyword overrides support Copy, Enable and Disable. A cutout usually needs both its cutoff property and `_ALPHATEST_ON`.

Under Advanced options > Shareable fallback rules you'll find starter mappings for UnityChan Toon Shader 2 tessellation, TextMesh Pro Distance Field and Toony Colors Pro 2 Hybrid outlines. Install both shaders before previewing a rule. To share your own, choose Export shared rules, then Open pack in the other project. Existing rules there take precedence.

Preview can suggest an edit to the renderer list, shader target or URP tag. If it offers a WebGL-only copy for a vertex-output limit, test that copy on the lowest-spec GPU you support. For VRC Light Volumes, "Use unclustered Web lighting" selects the library's alternative light loop. Before replacing an integer texture read with zero, check that the effect works without that value.

## Build coverage

The build checks the scenes passed to `BuildPipeline.BuildPlayer`. It skips materials used solely by `EditorOnly` objects and their children. A shared material still counts wherever a player object or another build root uses it. Scanning in the Editor also checks project prefabs.

The scan includes player Resources, preloaded assets, always-included shaders, shader variant collections and references to materials or shaders on Web pipelines and renderer features. Meshes and sprites need a color pass for the active renderer. If a material in Resources is used only by a renderer feature or a decal projector, the scan checks the pass that draws it.

### Assets loaded by scripts

Add a representative material to **Dynamic Roots** so the scan can inspect it. Your loading system still needs to include the asset in the build. For separately built Addressables groups, catalogs or AssetBundles, supply compatible materials in that content and test loading it by address in the web player.

When gameplay enables a shader keyword, add that pass and keyword combination to a preloaded Shader Variant Collection. The scan checks every recorded combination, even when the material starts with the keyword off. A collection can be the shader's only reference. In that case, look in Compiler details for camera texture reads and confirm the texture is ready when the pass draws. Direct shader references keep their original variants.

### Creating a material at runtime

To make a copy of a prepared material, assign it to a serialized `Material preparedMaterial` field. In `Awake` or later, call `new Material(preparedMaterial)`. The copy inherits the replacement shader, properties and keywords. This works because the bridge updates the shared materials in the saved plan once, before the first scene's `Awake`, and keeps them loaded. Unity doesn't guarantee the order of `BeforeSceneLoad` callbacks.

Registering a material leaves `Shader.Find` unchanged. Calling `Shader.Find("Desktop/Shader")` still returns the original shader if Unity included it, or `null` if it was stripped. If you choose shaders in code, assign a compatible shader to a serialized `Shader webShader` field, then call `new Material(webShader)` in the web player and set its properties.

Use the replacement's names for later changes from scripts or animation. For instance, if the replacement uses `_BaseMap` for `_MainTex`, write to `_BaseMap`. Map renamed keywords in the fallback rule too, then use their replacement names at runtime.

## Windows reports a missing SRP Core source file

Unity 6000.5.11f1 can install without `ReadonlyMaterialConverter.MaterialReferenceChanger.cs` when its full path reaches 260 characters. Reinstall the Editor and Web Build Support under a short path such as `C:\Unity`, then open the project with that Editor.

## Switch profiles or remove the package

The project has one active Web material plan. Prepare again after switching Web profiles with different scenes or quality settings.

Before you uninstall the package, clean up the assets it generated.

1. Use Revert last preparation if you want the previous Web settings back. For older quality changes, restore the assignments from version control or select the original pipelines in Quality settings and the affected Build Profile.
2. Remove the generated material plan. Once the project no longer references the Web pipeline copies, you can remove those too. Keep `ProjectSettings/WebShaderBridge.asset` if you plan to reinstall.
3. If you imported Color Cards, remove the sample's `Editor` folder before uninstalling the package. You can keep its scene, materials and shaders.

## Upgrade an older install

For a Git install, replace the package URL in `Packages/manifest.json` with the one in the quick start. Run Prepare for Web again after Unity loads the update. [Git install URL](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.2/README.md#quick-start)

## Batch mode

Commit `ProjectSettings/WebShaderBridge.asset` and `Assets/WebShaderBridge` so teammates and build machines use the same rules and plan. Your normal Web build uses that plan. To check it without building a player, run the following command.

```text
Unity -batchmode -quit -projectPath <project> -buildTarget WebGL -executeMethod Fieldwork.WebShaderBridge.Editor.WebBuild.Verify -logFile <log>
```

## Color Cards

Import Color Cards from the Samples tab. Open `ColorCards.unity`, add it to the Web profile and choose **Tools > Web Shader Bridge Samples > Configure Color Cards**. Run Prepare for Web and approve the fallback material. In the browser you should see all three cards. Green keeps its original shader, blue uses an edited copy and red uses the fallback you approved.

## Tests

Install Unity Test Framework, add `com.fieldwork.web-shader-bridge` to `testables` in `Packages/manifest.json` and switch to Web. In Edit Mode, run `Fieldwork.WebShaderBridge.Editor.Tests`. [Build and browser tests](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.2/Verification~/README.md)
