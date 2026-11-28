# Project guide

## Try one material

Right-click a material, shader or Shader Graph in the Project window and choose **Web Shader Bridge > Preview for WebGL 2**. Use **Draw as** if a particle, projector or renderer feature draws it. Preview shows which properties carry over and what might look different. Choose **Compare in Scene view** to see both materials on the same mesh under the same lighting. Select a scene mesh using the material to preview its geometry. Camera effects, particle streams and the browser GPU still need a player test. Choose **Use ... on Web** to accept a replacement, or **Save Web shader copy** to export a verified edit.

## Prepare a project

1. Install **Web Build Support** for your Editor. Switch to **Web** in **File > Build Profiles** and add your scenes.
2. Open **Tools > Web Shader Bridge** and click **Prepare for Web**. It checks the materials used by the build. Review the proposed plan and camera texture edits, then choose **Apply changes**. A pipeline with a confirmed custom texture provider needs manual review. **Revert last preparation** restores the previous plan and Web quality settings. It keeps later edits to those files and reports a conflict. Expand the shader under **Review changes to appearance** to compare and approve materials. Group approval covers the materials on the displayed page. Revert includes the approvals that finished the preparation.
3. Choose **Build and Run Web**. If you edit materials, scenes or build settings, prepare the project again.

Under **Advanced options**, use **Report a problem** to save a text file with the Editor version, build profile, scene paths and audit findings. Review it before attaching it to an issue.

Commit `ProjectSettings/WebShaderBridge.asset` and `Assets/WebShaderBridge`. **Scan** and **Preview** write the audit log to `Library/WebShaderBridge/audit.txt`. Under **Advanced options**, **Scan** checks originals, **Preview** tests fixes and **Apply** saves the reviewed plan. Canceling a scan leaves the saved plan intact. Apply again after removing a rule to drop its generated assets. Changes to shader inputs or keywords may need another approval. After upgrading from a preview, prepare again if a replaced shader has entries in a Shader Variant Collection.

## URP settings

Choose the Web quality level on the finding before applying a settings change. The bridge copies affected pipeline and renderer assets to `Assets/WebShaderBridge/Quality`. Unity 6.0 uses the Web platform's quality levels. On 6.3, a profile with its own quality list gets a private copy of the affected level.

| Finding | What to do |
| --- | --- |
| Missing Scene Color or Scene Depth | Enable the required camera texture. Check the camera and renderer feature used for this draw. Confirm a custom provider only if it supplies the texture before the pass runs. |
| Render Objects reads Scene Color too early | Set the event to **Before Rendering Transparents** or later. |
| DBuffer decal | Choose **Use Screen Space decals** on the affected Web quality level. |
| Forward+ with additional light shadows | On affected Windows Chrome versions, lit objects can disappear or the player can freeze. Choose **Use Forward** or **Turn off additional light shadows**. [UUM-79248](https://issuetracker.unity.com/issues/22047), [UUM-111609](https://issuetracker.unity.com/issues/13594) |
| Scene lighting | Bake indirect lighting for realtime GI. Check directional lightmaps in a WebGL 2 player. For a non-directional bake, change Directional Mode and regenerate lighting. [Unity Web graphics](https://docs.unity3d.com/6000.0/Documentation/Manual/webgl-graphics.html) |
| HDR, MSAA or bloom | Check these under **Optional speedups** if the player runs slowly. |

Automatic camera texture checks cover Shader Graph and stock URP particle shaders. For handwritten water, refraction and depth-fade shaders, check Opaque Texture or Depth Texture on the Web pipeline and camera. Test the effect in its actual render pass.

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

Under **Advanced options**, open **Shareable fallback rules** to browse starter mappings for UnityChan Toon Shader 2 tessellation, TextMesh Pro Distance Field and Toony Colors Pro 2 Hybrid outlines. Install the source and replacement shaders first. TCP2 checks the installed importer assets and property types. Review the outline or geometry change on a material before applying it.

**Export shared rules** saves a JSON pack. In another project, use **Open pack** and add the rules you want. Existing shared rules and material overrides take precedence.

Set **Shader** and **Fallback** for a shared rule, or **Material** and **Fallback** for an override. The material rule takes priority. Enable **Always Use On Web** if the original compiles but renders incorrectly. To test a shader's primary passes when Unity selects its authored fallback, choose **Try the original passes**.

Matching properties and keywords carry over. Under **From** and **To**, map names that differ, such as `_MainTex` and `_BaseMap`. Texture mappings include tiling and offset. Use **Copy**, **Enable** or **Disable** for keyword overrides. Check both the cutoff property and `_ALPHATEST_ON` for cutout materials.

A candidate can change a renderer list, a shader target or an old URP tag. If Preview offers **Try a WebGL-only copy** for a vertex-output limit, test it on the lowest-spec GPU you support. For VRC Light Volumes, **Use unclustered Web lighting** selects the library's alternative light loop. Accept an edit that replaces integer texture reads with zero only if the effect can discard those values.

## Build coverage

| Source | What gets checked |
| --- | --- |
| Scenes and prefabs | Build Profile scenes and their dependencies, including shared materials and variants. The build hook uses the scenes passed to `BuildPipeline.BuildPlayer`. The interactive scan also checks project prefabs. |
| Project settings | Preloaded assets, always-included shaders, shader variant collections, and materials or shaders referenced by Web pipelines and renderer features. |
| Resources and Dynamic Roots | Player Resources are scanned automatically. Register a material, prefab or other asset under **Dynamic Roots** for project-specific loads. Use your normal loading path to ship it. |
| Renderer features | Meshes and sprites need a color pass for the active renderer. Decals and indexed feature draws use their own passes. A material in Resources can be used only by an explicit pass. |
| Runtime shaders | Direct shader references retain their original build variants. Register representative materials for string-based loads and script-created materials. Register runtime pass and keyword combinations in a preloaded Shader Variant Collection. Preparation includes them on generated Web shaders. For a fallback with different keywords, map them in the rule and use the replacement names when toggling them at runtime. |
| Addressables and AssetBundles | Separately built groups, catalogs and bundles need their own Web materials. Test loading the built content by address. |

Substitutions update shared material instances before the first scene's `Awake`. The player holds those assets for its lifetime. Property remaps copy values at startup. If gameplay later writes a property such as `_MainTex`, the replacement must support that name or the script must write its mapped property, such as `_BaseMap`. Test animated properties in the player. Scripts in another `BeforeSceneLoad` callback have no guaranteed order relative to the bridge.

## Windows reports a missing SRP Core source file

Unity 6000.5.11f1 can install without `ReadonlyMaterialConverter.MaterialReferenceChanger.cs` when its full path reaches 260 characters. Reinstall the Editor and Web Build Support under a short path such as `C:\Unity`, then open the project with that Editor.

## Switch profiles or remove the package

The project has one active Web material plan. Prepare again after switching Web profiles with different scenes or quality settings.

Before removing the package, revert the last preparation if you want the previous Web settings back. For earlier quality repairs, restore the Web quality assignments from version control or choose their original pipelines in Quality settings and the affected Build Profile. Remove the generated material plan. Remove Web pipeline copies once their assignments and other project references have been cleared. Keep the rules file if you plan to reinstall.

## Upgrade an older install

If your Git dependency points to the repository root, replace its URL in `Packages/manifest.json` with the one in the [quick start](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.0/README.md#quick-start).

## Batch mode

Commit the reviewed rules and plan, then run your normal Web build. To check the plan without building a player, use this command.

```text
Unity -batchmode -quit -projectPath <project> -buildTarget WebGL -executeMethod Fieldwork.WebShaderBridge.Editor.WebBuild.Verify -logFile <log>
```

## Color Cards

Import **Color Cards** from the **Samples** tab. Open `ColorCards.unity`, add it to the Web profile and choose **Tools > Web Shader Bridge Samples > Configure Color Cards**. Choose **Prepare for Web**, then approve the fallback material. The green card uses the original shader, blue uses a converted shader and red uses a fallback.

## Tests

Install Unity Test Framework, add `com.fieldwork.web-shader-bridge` to `testables` in `Packages/manifest.json` and switch to Web. In Edit Mode, run **Fieldwork.WebShaderBridge.Editor.Tests**. [Build and browser tests](https://github.com/hiccup444/web-shader-bridge/blob/v0.3.0/Verification~/README.md)
