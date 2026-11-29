# Project guide

## Try one material

Right-click a material, shader or Shader Graph in the Project window and choose **Web Shader Bridge > Preview for WebGL 2**. If a particle system, projector or renderer feature uses the material, select it under **Draw as**.

Preview shows which properties the replacement keeps. Select a mesh that uses the material, then click **Compare in Scene view** to see both versions on that mesh. Check camera effects and particle vertex streams in a Web build.

Choose **Use ... on Web** to accept a replacement. **Save Web shader copy** exports the edited shader.

## Prepare a project

1. Install **Web Build Support** for your Unity version. Switch to **Web** in **File > Build Profiles** and add your scenes.
2. Open **Tools > Web Shader Bridge** and click **Prepare for Web**. Check the proposed shader and camera texture changes, then choose **Apply changes**.
3. Under **Review changes to appearance**, compare any suggested replacements and approve the ones you want. If several materials share a shader, expand the group. Approving a page covers only the materials shown on that page.
4. Click **Build and Run Web**. Prepare again if you change a material, scene or build setting.

**Revert last preparation** restores the previous material plan and Web quality settings, including changes you approved individually. If you edited those files afterward, the window reports the conflict and keeps your edits.

Under **Advanced options**, **Scan** checks the original shaders, **Preview** tests fixes, and **Apply** saves the changes you reviewed. You can cancel a scan without losing the saved plan. After removing a rule, apply again to remove its generated assets. Changes to shader inputs or keywords can require another approval.

Find the scan and preview log at `Library/WebShaderBridge/audit.txt`. **Advanced options > Report a problem** saves the findings, Editor version, build profile and scene paths in one text file. Review it before attaching it to an issue.

## URP settings

In **Rendering settings**, choose the Web quality level you want to change. The bridge saves copies of the affected pipeline and renderer assets in `Assets/WebShaderBridge/Quality`. Unity 6.0 uses the Web platform's quality levels. On Unity 6.3, a Web profile with its own quality list gets a copy of the level you change.

| Finding | What to do |
| --- | --- |
| Missing Scene Color or Scene Depth | Enable the required camera texture. Check the camera and renderer feature used for this draw. Confirm a custom provider only if it supplies the texture before the pass runs. |
| Render Objects reads Scene Color too early | Set the event to **Before Rendering Transparents** or later. |
| DBuffer decal | Choose **Use Screen Space decals** on the affected Web quality level. |
| Forward+ with additional light shadows | On affected Windows Chrome versions, lit objects can disappear or the player can freeze. Choose **Use Forward** or **Turn off additional light shadows**. [UUM-79248](https://issuetracker.unity.com/issues/22047), [UUM-111609](https://issuetracker.unity.com/issues/13594) |
| Scene lighting | Bake indirect lighting for realtime GI. Check directional lightmaps in a WebGL 2 player. For a non-directional bake, change Directional Mode and regenerate lighting. [Unity Web graphics](https://docs.unity3d.com/6000.0/Documentation/Manual/webgl-graphics.html) |
| HDR, MSAA or bloom | Check these under **Optional speedups** if the player runs slowly. |

The bridge checks camera textures for Shader Graph and Unity's URP particle shaders. For handwritten water, refraction or depth-fade shaders, check **Opaque Texture** or **Depth Texture** on the Web pipeline and camera, then test the pass that draws the effect.

For a missing subgraph or a failed Custom Function, choose **Open Shader Graph** to inspect the graph. The project scan uses scene camera overrides and the pass selected by Full Screen Pass or Render Objects.

## Built-in materials in URP

| Material | Suggested Web replacement | What to check |
| --- | --- | --- |
| Standard or Standard (Specular setup) | URP/Lit | Surface mode, highlights, gloss map, cutoff and queue carry over. Detail maps using UV1 need a custom fallback. |
| Legacy Transparent/Diffuse or Transparent/Cutout/Diffuse | URP/Simple Lit | Keeps the fade or cutoff, tint and texture layout. Legacy Transparent/Specular needs a custom fallback. |
| Particles/Standard Surface or Standard Unlit | Matching URP particle shader | Check flipbooks, emission and blend mode. Soft particles need depth. Distortion needs the opaque texture. Check material UV tiling and Multiply camera fades in the player. |
| Legacy or Mobile Particles/VertexLit Blended | URP/Particles/Lit | Keeps two-sided blending and textured emission. Output alpha and lighting near small point lights change. Check fog in your scene. |

Use **Upgrade earlier material replacements** to review an old rule. For a project-wide migration, Unity's Render Pipeline Converter edits the source materials across platforms.

## Fallback rules

**Advanced options > Shareable fallback rules** includes mappings for UnityChan Toon Shader 2 tessellation, TextMesh Pro Distance Field and Toony Colors Pro 2 Hybrid outlines. Install both shaders and preview the result on a material.

To move rules between projects, choose **Export shared rules**, then **Open pack** in the other project. Existing rules take precedence.

Set **Shader** and **Fallback** for a shared rule, or **Material** and **Fallback** for an override. The material rule takes priority. Enable **Always Use On Web** if the original compiles but renders incorrectly. To test a shader's primary passes when Unity selects its authored fallback, choose **Try the original passes**.

Matching properties and keywords carry over. Under **From** and **To**, map names that differ, such as `_MainTex` and `_BaseMap`. Texture mappings include tiling and offset. Use **Copy**, **Enable** or **Disable** for keyword overrides. Check both the cutoff property and `_ALPHATEST_ON` for cutout materials.

Preview can suggest an edit to a shader's renderer list, target or URP tag. If it offers **Try a WebGL-only copy** for a vertex-output limit, test the result on the lowest-spec GPU you support. For VRC Light Volumes, **Use unclustered Web lighting** selects the library's alternative light loop. Only accept a change that replaces integer texture reads with zero if the effect works without those values.

## Build coverage

| Source | What gets checked |
| --- | --- |
| Scenes and prefabs | The build hook checks the scenes passed to `BuildPipeline.BuildPlayer`. Materials used only by `EditorOnly` scene objects or their children are skipped. Shared materials still count when a player object or another build root uses them. The interactive scan also checks project prefabs. |
| Project settings | Preloaded assets, always-included shaders, shader variant collections, and materials or shaders referenced by Web pipelines and renderer features. |
| Resources and Dynamic Roots | The scan includes player Resources. If your code loads other assets, add them under **Dynamic Roots** and include them in the build through your usual loading system. |
| Renderer features | Meshes and sprites need a color pass for the active renderer. Decals and renderer features can draw a specific pass. If only a renderer feature uses a material in Resources, the audit checks the pass that feature draws. |
| Runtime shaders | A representative material in **Dynamic Roots** lets the audit check what your script uses. Direct shader references keep their original variants. Add runtime pass and keyword combinations to a preloaded Shader Variant Collection. The audit checks them even if a keyword starts off or the collection is the shader's only reference. Map renamed fallback keywords in the rule and use the replacement names at runtime. |
| Addressables and AssetBundles | Separately built groups, catalogs and bundles need their own Web materials. Test loading the built content by address. |

If a collection is the shader's only reference, check **Compiler details** for camera texture reads. Confirm that your camera or renderer feature supplies the texture before the draw.

In a Web player, the bridge updates the shared material instances in the saved plan once, before the first scene's `Awake`. Registering a material leaves `Shader.Find` unchanged. A later `Shader.Find("Desktop/Shader")` returns the original shader if Unity included it, or `null` if it was stripped.

To create a runtime copy, assign the material you prepared for Web to a serialized `Material preparedMaterial` field. Call `new Material(preparedMaterial)` in `Awake` or later. The copy inherits its Web shader, properties and keywords. If your code chooses the shader, assign a compatible shader to a serialized `Shader webShader` field and call `new Material(webShader)` on Web, then set its properties.

The bridge keeps the prepared materials loaded. If a script or animation changes `_MainTex` later, the replacement must support that name or the caller must use the mapped name, such as `_BaseMap`. Unity does not guarantee the order of `BeforeSceneLoad` callbacks.

## Windows reports a missing SRP Core source file

Unity 6000.5.11f1 can install without `ReadonlyMaterialConverter.MaterialReferenceChanger.cs` when its full path reaches 260 characters. Reinstall the Editor and Web Build Support under a short path such as `C:\Unity`, then open the project with that Editor.

## Switch profiles or remove the package

The project has one active Web material plan. Prepare again after switching Web profiles with different scenes or quality settings.

Before uninstalling:

1. Use **Revert last preparation** if you want the previous Web settings back. For older quality changes, restore the assignments from version control or select the original pipelines in Quality settings and the affected Build Profile.
2. Remove the generated material plan. Once the project no longer references the Web pipeline copies, you can remove those too. Keep `ProjectSettings/WebShaderBridge.asset` if you plan to reinstall.
3. If you imported Color Cards, remove the sample's `Editor` folder before uninstalling the package. You can keep its scene, materials and shaders.

## Upgrade an older install

To upgrade a Git install, replace the package URL in `Packages/manifest.json` with the one in the [quick start](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.2/README.md#quick-start), then choose **Prepare for Web** again.

## Batch mode

Commit `ProjectSettings/WebShaderBridge.asset` and `Assets/WebShaderBridge` so teammates and build machines use the same rules and plan. Your normal Web build uses that plan. To check it without building a player, run the following command.

```text
Unity -batchmode -quit -projectPath <project> -buildTarget WebGL -executeMethod Fieldwork.WebShaderBridge.Editor.WebBuild.Verify -logFile <log>
```

## Color Cards

Import **Color Cards** from the **Samples** tab. Open `ColorCards.unity`, add it to the Web profile and choose **Tools > Web Shader Bridge Samples > Configure Color Cards**. Choose **Prepare for Web**, then approve the fallback material. The green card uses the original shader, blue uses a converted shader and red uses a fallback.

## Tests

Install Unity Test Framework, add `com.fieldwork.web-shader-bridge` to `testables` in `Packages/manifest.json` and switch to Web. In Edit Mode, run **Fieldwork.WebShaderBridge.Editor.Tests**. [Build and browser tests](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.2/Verification~/README.md)
