# Web Shader Bridge

Prepare materials for WebGL 2 in Unity 6.0 LTS. Open **Tools > Web Shader Bridge** and click **Prepare for Web**. The window shows which materials are ready and which need a decision.

This development branch adds Web replacements for stock Legacy Diffuse fade and cutout materials and the Legacy and Mobile VertexLit particle shaders. The [candidate checks](Verification~/Results~/LegacySurfaces/README.md) list the tested workflows. For the tagged release, use the [preview.4 installation guide](https://github.com/hiccup444/web-shader-bridge/tree/v0.3.0-preview.4).

## Install

Open Package Manager from Unity's **Window** menu. Choose **+ > Install package from git URL**, paste the URL below, and click **Install**.

```text
https://github.com/hiccup444/web-shader-bridge.git?path=/Packages/com.fieldwork.web-shader-bridge#legacy-surface-review
```

To upgrade a project that used the old repository-root URL, replace the URL for `com.fieldwork.web-shader-bridge` in `Packages/manifest.json` with the one above.

For a local install, choose **Install package from tarball** and select the [development tarball](Verification~/Results~/LegacySurfaces/com.fieldwork.web-shader-bridge-0.3.0-preview.6-3b2f864ed452.tgz). The [0.2.4 release](https://github.com/hiccup444/web-shader-bridge/tree/v0.2.4) remains available.

## Try one material

In the Project window, right-click a material and choose **Web Shader Bridge > Preview for WebGL 2**. If it already works, keep using it. If the preview suggests a replacement, open it to check transparency, lighting and the properties it will copy. Choose **Use ... on Web** to accept it.

The same menu works on shaders and Shader Graphs. **Draw as** lets you preview a mesh, sprite, particle, URP projector or renderer feature. Known particle shaders and stock URP decals open in their corresponding mode. If the preview proposes a source edit, **Save Web shader copy** saves it as a separate asset. Choose **Preview project** to check how the asset is used in the build.

## Prepare a project

1. Install **Web Build Support** in Unity Hub. In **File > Build Profiles**, switch to **Web** and add your scenes.
2. Open **Tools > Web Shader Bridge** and click **Prepare for Web**. The window checks the materials used in the build. It saves verified copies automatically when the only edit lets the original shader compile for Web.
3. If a material needs attention, click its name to find it in the project. Open the suggested replacement to see which material properties it will carry across. Choose **Use ... on Web** if the proposed appearance works for your project. Target reductions and other changes to a shader's behavior appear under **Review changes to appearance**.
4. When the window shows **Ready to build**, open **Build Profiles** and use **Build** or **Build and Run**. Test transitions, lighting and transparency in your player.

**Rendering settings** lists unsupported effects and known browser problems above optional speedups. For DBuffer decals, choose **Use Screen Space decals** on the Web quality that needs them. With Forward+ and additional light shadows on the same renderer and pipeline, affected Windows Chrome versions can freeze or draw lit objects incorrectly. Choose **Use Forward** to keep shadows, or **Turn off additional light shadows** to keep Forward+. Missing camera textures that block a draw appear under **Required for this build**. HDR, MSAA and bloom appear under **Optional speedups**. [Unity issue UUM-79248](https://issuetracker.unity.com/issues/22047) and [Unity issue UUM-111609](https://issuetracker.unity3d.com/issues/urp-slash-lit-and-urp-slash-simple-lit-and-shaders-based-on-these-do-not-render-in-webgl-player).

Pick the Web quality level on the finding and confirm the change. The bridge copies the pipeline and any renderer it edits to `Assets/WebShaderBridge/Quality`. On Unity 6.0, profiles inherit the Web platform's quality levels. On Unity 6.3, a profile with its own quality list gets a private level in the same slot. Its default follows the copy when you repair the default level. Other profiles and desktop keep their assignments. Shared volume profiles open in the Inspector for review. [See the Rendering settings tab](Releases~/0.3.0-preview.2/Rendering.png).

For a Shader Graph, the report checks Unity's graph importer and the camera textures used by the compiled draw. A missing subgraph, a failing Custom Function, Scene Color or Scene Depth can each need a different fix. **Open Shader Graph** opens the asset. Confirm a custom texture provider only for a draw where your camera, renderer feature or script supplies it. A single-asset preview assumes the default Web camera. The project check also reads scene camera overrides. For Full Screen Pass and Render Objects, the project check follows the pass assigned to each renderer and the cameras using it. If Render Objects reads Scene Color too early, move its event to **Before Rendering Transparents** or later. An active Screen Space decal or ambient occlusion feature can supply depth to a later transparent material.

A URP project with old Built-in materials can open Unity's Render Pipeline Converter from a material card. Unity's converter edits source materials across platforms. The suggested Web replacements apply in the Web player.

For **Legacy Shaders/Transparent/Diffuse** and **Legacy Shaders/Transparent/Cutout/Diffuse**, choose the suggested **URP/Simple Lit** replacement. It keeps the source tint and texture layout and uses fading or a hard cutoff as appropriate. If an older replacement made the material opaque, open **Upgrade earlier material replacements** and review the proposed surface settings. An incompatible custom mapping stays available for manual editing.

For Built-in Standard and Standard (Specular setup), the URP/Lit preview shows how the Web material will handle opacity, highlights and smoothness. It carries over Opaque, Cutout, Fade and Transparent modes, gloss maps, alpha cutoff and custom render queues. A detail map using UV1 needs a custom fallback to keep its coordinates. If you previously accepted a Standard replacement, use **Use Standard surface settings on Web** to upgrade that material. The upgrade recalculates surface state from the Standard material and keeps other property mappings and explicit keyword overrides.

![Unity material review showing the proposed URP/Lit properties for Courtyard Glass](Releases~/0.3.0-preview.1/Material-review.png)

For Built-in **Particles/Standard Unlit** and **Particles/Standard Surface**, review the matching URP particle shader. The replacement carries over the blend mode, flipbook blending, emission toggle and custom render queue. For soft edges, enable the camera depth texture on the affected Web quality. For distortion, enable the opaque texture. Choose **Use particle settings on Web** to update an earlier replacement. If your effect relies on material UV tiling or a Multiply camera fade, review it in the player before keeping the replacement. For the stock Legacy and Mobile **VertexLit Blended** shaders, the first particle suggestion keeps alpha blending, two-sided rendering and textured emission. Review compositing and lighting in your player. The [particle comparison results](Releases~/0.3.0-preview.4/Verification.md) list which older particle shaders can keep their originals.

**Advanced options** contains Scan, Preview, Apply, dynamic roots and reusable rules. **Compiler details** contains the full report. Commit `ProjectSettings/WebShaderBridge.asset` and the generated assets under `Assets/WebShaderBridge` after accepting project changes. The last project report is in `Library/WebShaderBridge/audit.txt`.

If a stock Legacy Diffuse material loses its fade or cutout, or an older VertexLit particle turns opaque, a development branch adds Web replacements for those four shaders. Its report includes the candidate install and what was tested. [Legacy material development checks](https://github.com/hiccup444/web-shader-bridge/blob/legacy-surface-review/Verification~/Results~/LegacySurfaces/README.md).

## Fallback rules

Set **Shader** and **Fallback** for a project-wide mapping. For a single asset, set **Material** and **Fallback**. A material rule takes priority. The default uses the original when it compiles. Enable **Always Use On Web** when a browser test shows that a compiling shader needs a visual fallback. Duplicate rules for the same selector require a decision.

Matching properties carry over. To handle different names, choose a source property under **From** and a compatible destination under **To**, for example `_MainTex` to `_BaseMap`. Texture rules copy the texture, tiling and offset. The replacement also carries the material's render queue, tag overrides, pass enable state and instancing setting.

Under **Keywords**, choose **Copy** to translate a source keyword to a destination keyword. Choose **Enable** or **Disable** to set a destination feature explicitly. For example, a cutout fallback may need both a cutoff property mapping and the `_ALPHATEST_ON` keyword enabled. Preview shows the resulting state. Shared keyword names carry over automatically.

The converter can adjust renderer lists, lower a shader target to 3.5, and correct the older `UniversalRenderPipeline` tag to `UniversalPipeline`. It checks the selected subshader, including eligible explicit passes and straightforward Built-in surface programs. It preserves include paths, linked passes, Built-in GrabPass commands and supported feature requirements such as texture arrays. Each candidate goes through the Web compiler before Apply.

If Unity can use the shader's own `Fallback`, Preview names it. Choose **Try the original passes** to see whether the higher-quality effect can also run on Web. A registered fallback mapping lets you choose a different shader when the authored passes are unavailable.

If Unity's Windows vertex importer rejects a converted shader for using too many outputs, Preview can offer **Try a WebGL-only copy**. The saved rule compiles that copy for GLES3. Check it on your lowest-spec target device because available vertex outputs vary. The original stays available for desktop builds.

A shader that samples an unbound integer texture can compile and still draw black. Preview reports the active sampler. For VRC Light Volumes, **Use unclustered Web lighting** selects the library's own light loop. For a project-specific optional 2D integer texture, the preview can offer to replace its `Load` calls with zero. Choose that option only when the Web version can discard that texture's values, including values bound by scripts.

When geometry or tessellation makes a subshader unavailable on WebGL 2, the audit checks the shader's declared raster fallback. Geometry, tessellation, GPU buffers and compute-driven effects can need a different implementation. Choose a raster fallback or supply the effect in project code. For a compute dispatch, implement and test the CPU or raster path before registering the compute asset under **Guarded Compute**. Shader Graph assets run through the compiler in their imported form. A graph that uses Scene Color or Scene Depth can also need camera textures from URP.

## Build coverage

| Source | Coverage |
| --- | --- |
| Player scenes | Scans active profile scenes and their dependencies. The build hook checks the scene list passed to `BuildPipeline.BuildPlayer`. |
| Project settings | Scans Player Settings preloaded assets and their dependencies, project shaders and variant collections listed in Graphics, and serialized materials reached through the Web quality pipelines, renderer features and player-available pipeline global settings. The report names the setting that brings each material into the build. |
| Prefabs, material variants and subassets | Uses Unity's dependency graph. Shared materials use one plan entry. Scene-independent project prefabs appear in the interactive audit. |
| Resources | Scans player Resources in Assets and packages. Dynamically loaded copies of the same shared material use the player substitution. |
| Dynamic Roots | Register a concrete material, prefab or other asset to include its serialized dependencies in the audit. Registration of a working asset alone does not ship that asset. Use your normal loading path. |
| Addressables and AssetBundles | Detects an installed Addressables package. Separate content builds, catalogs, bundles and content updates need their own Web-compatible materials. Put Web materials in the Web groups and test loading the built content. Registering a player asset cannot rewrite a remote bundle. |
| Runtime shader selection | Serialized Shader fields and shader variant collections retain the original shader variants they reference. Register representative materials for string-based loads, procedural materials and script-driven keyword changes. A script writing a property block must use a property name the Web shader reads. |
| Pipeline and hardware | Requires one supported pipeline across Web quality levels. Migrate HDRP and custom pipelines to URP or Built-in. The compiler report identifies the shader, subshader, pass and material keywords when Unity exposes them. It skips editor-only and deferred-only passes for the forward Web player. |

The bridge loads approved original and replacement material assets before the first scene's Awake and updates the shared player instances. This keeps serialized and Resources references consistent. The table holds those materials and their dependencies for the player lifetime. Use project-specific loading for large streamed libraries. Code that reads materials in another BeforeSceneLoad callback has no defined initialization order relative to the bridge.

For a URP mesh or sprite, each enabled Web quality level needs a configured renderer with a drawable color pass. For a Decal Projector, the audit checks its Screen Space projector pass and normal blend on the cameras that can see its layer. Use a decal material on the projector and a surface material on an ordinary mesh. The Universal Renderer accepts forward passes, the 2D Renderer accepts `Universal2D`, and both accept untagged or `SRPDefaultUnlit` passes. The audit follows scene camera renderer selections and culling masks. Enabled Full Screen Pass and Render Objects features use their selected pass index. Resources, Preloaded Assets and Dynamic Roots include a material in the audit. A renderer that actually draws that material adds a color-pass check. For shaders referenced directly by active custom features, the bridge preserves the variants Unity supplies to the build, even when a material using the shader has a replacement. Add runtime-only shader feature combinations to a preloaded Shader Variant Collection. If a script enables a feature or changes its material at runtime, preview that material with **Draw by pass index** and test it in the player.

Windows imports an empty table and uses the original shaders. Canceling an audit discards its preview. Apply atomically replaces one generated plan. Applying after a rule or root is removed drops obsolete entries and their imported subassets. Shader inputs, active keywords and mapping changes can require another approval. Edits to matching material values update the replacement on import. After upgrading from 0.1, preview and apply the existing mappings once.

If Preview reports a high fragment texture count, test the material on the target GPU. For a shader family with a Lite version, choose that shader as the Web fallback and map the material's color and main texture. Preview shows the resulting property mappings before Apply.

## Batch mode

Commit the reviewed plan and rules. Call your project's usual build method with `-batchmode -quit -buildTarget WebGL`. The package runs during the player build. For a validation-only job, run this command.

```text
Unity -batchmode -quit -projectPath <project> -buildTarget WebGL -executeMethod Fieldwork.WebShaderBridge.Editor.WebBuild.Verify -logFile <log>
```

`WebBuild.Scan` reports original shader failures. `WebBuild.Preview` verifies possible resolutions. Both write the audit report and return a failure through Unity when build roots remain unresolved. Use Verify to require an up-to-date approval. A custom build with a different material set needs a matching profile or registered roots.

## Color Cards

Import **Color Cards** from the package's Samples tab. Open the imported `ColorCards.unity` scene, add it to your Web profile, then choose **Tools > Web Shader Bridge Samples > Configure Color Cards** to register its fallback rule. Preview and Apply before building.

The left card is green and keeps its original shader. The blue center card uses a converted shader with a local include and a material keyword. The red right card uses a fallback and maps `_Ink` to `_Color`. The sample's desktop originals target D3D11 and Metal.

## Tests

Add `com.fieldwork.web-shader-bridge` to the project's `testables` array in `Packages/manifest.json`. Install Unity Test Framework, switch to Web, and run **Fieldwork.WebShaderBridge.Editor.Tests** in Edit Mode. Unity installs the C# package from `Packages/com.fieldwork.web-shader-bridge`. The repository's Python and Node scripts run the release builds and browser checks. See the [verification fixtures](Verification~/README.md).

See the [preview 4 verification report](Releases~/0.3.0-preview.4/Verification.md), [preview 3 verification report](Releases~/0.3.0-preview.3/Verification.md), [preview 2 verification report](Releases~/0.3.0-preview.2/Verification.md), [0.2.4 verification report](Releases~/0.2.4/Verification.md) and [compatibility notes](Packages/com.fieldwork.web-shader-bridge/Documentation~/Compatibility.md).
