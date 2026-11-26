# Web Shader Bridge

Review materials for a WebGL 2 player in Unity 6.0 LTS. The package compiles material keyword sets with Unity's GLES3 compiler and records the substitutions you approve. Built-in and URP projects use the same package.

## Install

Open Package Manager from Unity's **Window** menu. Choose **+ > Install package from git URL**, paste the URL below, and click **Install**.

```text
https://github.com/hiccup444/web-shader-bridge.git?path=/Packages/com.fieldwork.web-shader-bridge#v0.2.4
```

To upgrade a project that used the old repository-root URL, replace the URL for `com.fieldwork.web-shader-bridge` in `Packages/manifest.json` with the one above.

To install from a file, download the [0.2.4 tarball](https://github.com/hiccup444/web-shader-bridge/raw/refs/heads/main/Releases~/0.2.4/com.fieldwork.web-shader-bridge-0.2.4.tgz) and choose **Install package from tarball** in the same menu.

## Try one shader

With Web active, right-click a shader, Shader Graph or material in the Project window and choose **Web Shader Bridge > Preview for WebGL 2**. A material uses its enabled keywords. A shader uses its default variant. For a blit or renderer feature, select **Draw by pass index** and enter the pass it draws.

If the shader needs a source edit, the preview shows the change. **Save Web shader copy** writes a separate shader under Assets and verifies the imported copy. Its includes still refer to the original files. Choose **Preview project** to review and approve substitutions for a build.

If a shader compiles but looks wrong in the browser, expand **Fallback options** in its preview. A material override lets you keep the rest of that shader's materials on their original path.

## Build for WebGL 2

1. In Unity Hub, install **Web Build Support** for your Editor version.
2. In **File > Build Profiles**, switch to **Web**. Use the default WebGL 2 graphics API or select OpenGLES3. Add your scenes to the profile.
3. Open **Tools > Web Shader Bridge** and click **Scan**. Each material lists its shader and the asset roots that bring it into the build. Loose project prefabs appear for review. An issue in a loose prefab becomes a build error when a scene, Resources asset or registered root uses it.
4. Click **Preview**. Review the pass edits and material mappings. Expand an unresolved shader to see its materials. **Shader rule** opens a reusable mapping. **Material rule** opens an override for that asset. Choose the fallback under **Rules and dynamic assets**, then preview again.
5. Click **Apply** when the preview has no unresolved build errors. Commit `ProjectSettings/WebShaderBridge.asset` if you changed rules and `Assets/WebShaderBridge` with its metadata if Apply created a plan.
6. Use **Build** or **Build and Run** in the Web profile. A stale approval stops the build and points back to the preview. The latest text report is in `Library/WebShaderBridge/audit.txt`.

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

For URP, each enabled Web quality level needs a configured renderer with a drawable color pass. The Universal Renderer accepts forward passes, the 2D Renderer accepts `Universal2D`, and both accept untagged or `SRPDefaultUnlit` passes. The audit follows scene camera renderer selections and culling masks. Enabled Full Screen Pass and Render Objects features use their selected pass index. Resources, Preloaded Assets and Dynamic Roots include a material in the audit. A renderer that actually draws that material adds a color-pass check. For shaders referenced directly by active custom features, the bridge preserves the variants Unity supplies to the build, even when a material using the shader has a replacement. Add runtime-only shader feature combinations to a preloaded Shader Variant Collection. If a script enables a feature or changes its material at runtime, preview that material with **Draw by pass index** and test it in the player.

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

Add `com.fieldwork.web-shader-bridge` to the project's `testables` array in `Packages/manifest.json`. Install Unity Test Framework, switch to Web, and run **Fieldwork.WebShaderBridge.Editor.Tests** in Edit Mode. For release testing from a repository checkout, see the [verification fixtures](Verification~/README.md).

See the [0.2.4 verification report](Releases~/0.2.4/Verification.md) and [compatibility notes](Packages/com.fieldwork.web-shader-bridge/Documentation~/Compatibility.md).
