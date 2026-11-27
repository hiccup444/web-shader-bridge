# Release fixture

Use disposable projects. These helpers set build scenes and graphics settings, create test assets, and write players under `Players`.

Check out the release tag and run the commands from this repository's `Verification~` directory. The runners install the package tarball and copy the test fixtures from the checkout. Pass a separate empty project directory for each pipeline.

```text
python sample.py --editor <Unity.exe> --package <release.tgz> --project <empty-project> --pipeline builtin --actions import prepare tests extras missing compiler interrupt web repeat windows windows-player
```

Use `--pipeline urp` for URP 17.0.4. The runner imports the tarball, checks the sample source hashes after each step, and rejects failed or incomplete Edit Mode reports. Run the browser and pixel checks against `Players/Web` as described below.

1. Create empty Unity 6000.0.65f1 projects for Built-in and URP. Install URP 17.0.4 in the URP project. Add the release tarball, the Physics module for the sample quads and Unity Test Framework 1.6.0. Add the package to the manifest's `testables` array.
2. Copy this folder's `Editor` directory and `PlayerProbe.cs` to `Assets/Verification`.
3. Start Unity in separate batch invocations for `ReleaseProbe.Import`, `ReleaseProbe.Prepare` and `ReleaseProbe.Build`. Prefix each method with `Fieldwork.WebShaderBridge.Verification.`. Use `-batchmode -quit -buildTarget WebGL -projectPath <project> -executeMethod <method> -logFile <log>`. Import and Prepare run on separate editor starts so the sample assembly can compile.
4. Run the package's Edit Mode tests. Open the Web player through HTTP. The runtime probe logs the graphics API, shared material identity result and shader names. With Node 22 and Chrome, `node smoke.mjs <project>` in `Browser~` serves the player on loopback and captures `browser.png`. Set `CHROME_PATH` for a different executable. Run `python pixels.py <project>` with Pillow to check the three color regions.
5. Run `ExtraChecks.Run` for registered prefabs, shared material variants, stale approvals, repeated Apply and guarded compute. Run `CompilerFailureProbe.Run` for a real compiler failure and a shader that keeps one working keyword variant. `ReleaseProbe.CheckFailure` requests a build with a missing fallback and checks the rejection.
6. To interrupt a build, create an empty `Library/interrupt-web-build` file. Run `ReleaseProbe.Build`. When `Library/interrupt-web-build.ready` appears, terminate that test editor. Remove both marker files and run the same build again.
7. Run `ReleaseProbe.Build` with `-buildTarget Win64` and launch `Players/Windows/Cards.exe`. Its probe checks the source shader names and exits. Compare hashes of the imported sample before and after the build sequence.

For the Addressables check, install Addressables 2.7.6 in a third sample project. Copy `Addressables~/AddressableProbe.cs` into the verification Editor assembly and `Addressables~/CatalogPlayerProbe.cs` into `Assets/Verification`. Add Editor assembly references to `Unity.Addressables`, `Unity.Addressables.Editor` and `Unity.ResourceManager`. Run `ReleaseProbe.Import`, `ReleaseProbe.Prepare`, `AddressableProbe.Run` and `ReleaseProbe.Build`. The content build checks that catalog-only materials stay outside the player audit and keep their source bytes. Run `node Browser~/smoke.mjs <project> ADDRESSABLE_WEB` to load the built catalog by address and check a rendered pixel.

With HDRP installed in another project, run `UnsupportedProbe.Run` to check the diagnostic for its pipeline asset.

## Compiler evidence

Use `RealShaders~/verify.py` with `--suite gallery --actions corpus stress` for Built-in and URP. Use `--suite community --actions community` in two separate projects for the community cases. Keep each project's compiler reports, action logs, fixture identity and installed tarball.

```text
python assemble-compiler-evidence.py --package <release.tgz> --builtin-gallery <built-in-gallery-project> --urp-gallery <urp-gallery-project> --builtin-community <built-in-community-project> --urp-community <urp-community-project> --output <Verification.zip>
```

Run `python test_compiler_evidence.py` to check historical ZIP recovery and incomplete report handling.

The ZIP keeps all six original TSVs and the pinned community case lists. The complete `compiler-cases.tsv` keeps the original columns, includes every raw report field and identifies each row's source. `compiler/manifest.json` records the archive SHA-256, editor, pipeline, expected and observed counts, distinct row counts and Unity exit status. The assembler exits with code 1 for an incomplete or mismatched report and keeps the observed rows in the ZIP. Missing or unreadable inputs exit with code 2 before replacing the destination.

Use `--receipts <directory>` to include runner receipts named after the fixture project directories. Use `--base <existing.zip>` to retain other verification evidence while adding the compiler reports. The assembler saves a prior summary in the old seven-column format as `historical/cutoff/compiler-cases.tsv`.

## Reproduce the 0.2.2 shader issues

From this checkout, run the same 13 fixtures once with the 0.2.2 tarball and once with 0.2.4. Give each run an empty project. Unity writes the individual results to `tests.xml` and returns a failure for the reproduced regressions.

~~~text
python review-regressions.py --editor <Unity.exe> --package <release.tgz> --project <empty-project>
~~~

## Conditional renderer tests

Run the native comparison in a fresh project with Unity 6000.0.65f1 and Chrome installed.

```text
python Conditional~/verify.py --editor <Unity.exe> --package <release.tgz> --project <empty-project> --output <result-directory>
```

The first build has no bridge installed. The conditional, geometry and tessellation shaders draw red for the primary pass and green for the declared fallback. A duplicate-name donor also draws each explicit pass separately and draws an ordinary mesh with additive blending. The second Editor run installs the tarball and compares the audit with the recorded pixels. A mismatch exits with an error and leaves the per-shader results in `conditional-native.json`.

Run the URP feature player to verify that replacing a material keeps the original shader's default and tinted variants available to an active custom feature. The browser reads a pixel from each variant.

~~~text
python Feature~/verify.py --editor <Unity.exe> --package <release.tgz> --project <empty-project>
~~~

## Standard materials and Web Build Profiles

Use a fresh project directory for each command. The material fixture builds eight Built-in Standard replacements and independently configured URP/Lit references. Chrome and Firefox compare their pixels under the same light. A following Windows player checks the original shaders. The fixture also compares the source material files before and after both builds.

```text
python standard-surfaces.py --editor <Unity-6.0.exe> --package <release.tgz> --project <empty-material-project> --suite materials
python standard-surfaces.py --editor <Unity-6.0.exe> --package <release.tgz> --project <empty-profile-project> --suite profile
python standard-surfaces.py --editor <Unity-6.3.exe> --editor-version 6000.3.17f1 --package <release.tgz> --project <another-empty-project> --suite profile
```

The profile fixture checks shared Web quality on 6.0. On 6.3 it also builds through the active profile, reads its default level in Chrome, and exercises an empty override, a non-default level and a read-only profile.

For an Editor-only check of the stock URP inspectors, run the targeted material tests. The runner reads the URP and Test Framework versions bundled with that Editor and verifies the installed tarball. It writes a named result for each case to the test project's material-results.json.

On a shared workstation, run the two material fixtures one at a time. Both accept `--workers 1` to reduce Unity job and import workers and `--timeout <seconds>` for a longer run.
After the mapping tests pass, add `--from-mapping` to the material player command and use the same project directory. Unity can reuse its imported assets.

Use `--workers 1` on a shared workstation. It limits Unity import workers and the Bee build jobs for that run. Add `--timeout 10800` to allow up to three hours for each step.

```text
python standard-mapping.py --editor <Unity.exe> --editor-version <exact-version> --package <release.tgz> --project <empty-project>
```

## Pack a release tarball

From the repository root, archive the committed package directory. Use the version from its `package.json` in the filename.

```text
git archive --format=tar.gz --prefix=package/ --output=com.fieldwork.web-shader-bridge-0.2.4.tgz v0.2.4:Packages/com.fieldwork.web-shader-bridge
```

Attach the tested tarball and its evidence archive to the matching GitHub Release. Compare the uploaded size and SHA-256 with the local files. Keep the verification report in Git and link its downloads to that release tag.

## Standard particle materials

Choose a short empty project path on Windows, such as `C:\qa\particles`. The fixture prepares its own URP project. It installs the supplied tarball, builds a Web player and checks each replacement against a stock URP material in Chrome and Firefox. The original shader comparison uses the same input materials and builds two independent players without the bridge installed.

```text
python particles.py --editor <Unity.exe> --package <release.tgz> --project <particle-project>
python particle-originals.py --editor <Unity.exe> --inputs <particle-project> --project <empty-directory>
python particles.py --editor <Unity.exe> --package <release.tgz> --color-space Linear --project <empty-linear-project>
```

To check the Project window command in an existing fixture project on the Web target, execute `Fieldwork.WebShaderBridge.Verification.ParticleMenu.Check`. It opens the real asset menu on four selections and checks that previews leave the saved approvals intact.

The first run writes `particles.json` and `particle-states.tsv`. The original shader run writes `native-particles.tsv` and the rendered images for each input.

## Legacy particle shaders

To measure the two VertexLit Blended shaders, run the same particle scene in two empty Unity 6000.0.65f1 projects.

```text
python particle-scenes.py --editor <Unity.exe> --pipeline builtin --project <empty-builtin-directory>
python particle-scenes.py --editor <Unity.exe> --pipeline urp --package <release.tgz> --project <empty-urp-directory>
```

The Built-in player uses the original materials. The URP player uses the suggested replacements and an independently configured Particles/Lit material. Both run in Chrome and Firefox. Each project writes its center-pixel RGBA measurements to `particle-scenes.json` and its Chrome frames to `frame-*.png`.

Use a particle comparison project as input. Download the Built-in shaders zip for Unity 6000.0.65f1 and give the runner a short empty directory. [Unity shader source archive](https://download.unity3d.com/download_unity/a18e2220bd50/builtin_shaders-6000.0.65f1.zip)

```text
python legacy-particles.py --editor <Unity.exe> --inputs <particle-project> --package <release.tgz> --builtin-sources <unity-shaders.zip> --project <empty-directory>
```

The fixture draws 14 Legacy and Mobile shaders in a native URP Web player, runs the bridge audit and rebuilds the admitted materials. Both players check the active pipeline and a stock URP reference. `legacy-results.json` records the source, audit decision and pixel difference for each default material setup.

## Material window and Shader Graph

Run the stock Shader Graph cases against a release tarball in an empty project. Use a short project path on Windows.

```text
python decals.py --editor <Unity.exe> --package <release.tgz> --project <empty-directory>
python UrpWorkflow~/verify.py --editor <Unity.exe> --package <release.tgz> --project <empty-project>
```

The fixture imports Feature Examples and Production Ready Shaders from Shader Graph 17.0.4. It records one result per graph with shared dependencies missing, then repeats the scan with the dependencies installed. It checks a real GLES Custom Function error, a depth texture repair, and isolated pipeline and renderer settings for a Web quality level. Results are in `graph-missing-shared.tsv`, `graph-samples.tsv` and `workflow.json`.

The decal fixture builds the stock projector before installing the bridge, then compares the same green decal in Chrome and Firefox. It also checks a shared shader with one broken material variant, DBuffer quality isolation and a moving depth target in both URP rendering modes. The Shader Graph fixture tests the water sample across two cameras and records each feature pass and timing case in `graph-draws.tsv`.

To check the window itself, use a separate empty URP project on Web. Copy `UrpWorkflow~/Player~` into `Assets/WindowPair` and choose **Tools > Web Shader Bridge Verification > Prepare window sample**. Open **Tools > Web Shader Bridge**, click **Prepare for Web**, review the URP/Lit suggestion for Courtyard Glass and accept it. Run `Fieldwork.WebShaderBridge.Verification.MaterialPairBuild.Web` as an Editor execute method. The Web player compares that material with a stock URP/Lit reference. Run the browser probes with the `MATERIAL_PAIR` marker. The `MaterialPairBuild.Windows` method builds a Windows player that checks the original shader name.
