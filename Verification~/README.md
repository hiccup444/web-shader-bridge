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

## Conditional renderer tests

Run the native comparison in a fresh project with Unity 6000.0.65f1 and Chrome installed.

```text
python Conditional~/verify.py --editor <Unity.exe> --package <release.tgz> --project <empty-project> --output <result-directory>
```

The first build has no bridge installed. Each shader draws red for its primary pass or green for its declared fallback. The second Editor run installs the tarball and compares the audit with the recorded pixels. A mismatch exits with an error and leaves the per-shader results in `conditional-native.json`.

## Pack a release

From the repository root, archive the committed package directory. Use the version from its `package.json` in the filename.

```text
git archive --format=tar.gz --prefix=package/ --output=com.fieldwork.web-shader-bridge-0.2.3.tgz HEAD:Packages/com.fieldwork.web-shader-bridge
```
