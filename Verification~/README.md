# Verification

These are the tests used for package releases. To run them on Windows, check out the package tag and open a terminal in `Verification~`. Install the matching Unity Editor with Web Build Support. Use empty test projects because the scripts change build settings and one test stops the Editor during a build. Browser tests use Node 22, Chrome or Firefox, and Python with Pillow for screenshots.

## Color Cards

```text
python sample.py --editor <Unity.exe> --package <release.tgz> --project <empty-project> --pipeline builtin --actions import prepare tests extras missing compiler interrupt web repeat windows windows-player
```

For URP 17.0.4, run the same command in a second empty project with `--pipeline urp`. To check the three cards in both browsers, run these commands after the Web build.

```text
node Browser~/smoke.mjs <project> COLOR_CARDS
node Browser~/firefox.mjs <project> COLOR_CARDS
python Browser~/pixels.py <project>
```

Run `python RuntimeVariants~/verify.py --editor <Unity.exe> --package <release.tgz> --project <empty-project>` to check preloaded keywords in Chrome and Firefox. Use `--pipeline urp` for URP 17.0.4. The player draws both keyword states for an original material, a shader loaded by name, a converted shader and a runtime copy of a fallback material. The fallback uses a forward-only keyword and a keywordless shadow pass. The build uses strict variant matching.

For Addressables, install 2.7.6 in another sample project. Copy `Addressables~/AddressableProbe.cs` into the verification Editor assembly and `CatalogPlayerProbe.cs` into `Assets/Verification`. Add Editor references to `Unity.Addressables`, `Unity.Addressables.Editor` and `Unity.ResourceManager`. Run `ReleaseProbe.Import`, `ReleaseProbe.Prepare`, `AddressableProbe.Run` and `ReleaseProbe.Build` in order. Use `node Browser~/smoke.mjs <project> ADDRESSABLE_WEB` to check the catalog draw. For HDRP, run `UnsupportedProbe.Run` in a project with HDRP installed. These methods are in `Fieldwork.WebShaderBridge.Verification`.

## Compiler results

In each pipeline run the gallery's `corpus stress` actions and the community project's `community` action. [Shader fixture setup](RealShaders~/README.md)

```text
python assemble-compiler-evidence.py --package <release.tgz> --builtin-gallery <built-in-gallery-project> --urp-gallery <urp-gallery-project> --builtin-community <built-in-community-project> --urp-community <urp-community-project> --output <Verification.zip>
```

The archive contains the six raw tables and all individual results in `compiler-cases.tsv`. The assembler exits with code 1 for mismatched or incomplete results, or 2 for unreadable inputs. Use `--base <existing.zip>` to keep earlier evidence. Run `python test_compiler_evidence.py` to check archive recovery.

## Reproduce the 0.2.2 shader issues

Run the same 13 cases with the 0.2.2 and 0.2.4 tarballs in separate projects. The individual outcomes are in `tests.xml`.

```text
python review-regressions.py --editor <Unity.exe> --package <release.tgz> --project <empty-project>
```

## Conditional renderer tests

Compare the audit with a native Web player, then test the original shader variants used by a URP renderer feature. Give each command an empty project.

```text
python Conditional~/verify.py --editor <Unity.exe> --package <release.tgz> --project <empty-project> --output <result-directory>
```

```text
python Feature~/verify.py --editor <Unity.exe> --package <release.tgz> --project <empty-project>
```

## Standard materials and Web Build Profiles

```text
python standard-surfaces.py --editor <Unity-6.0.exe> --package <release.tgz> --project <empty-material-project> --suite materials
python standard-surfaces.py --editor <Unity-6.0.exe> --package <release.tgz> --project <empty-profile-project> --suite profile
python standard-surfaces.py --editor <Unity-6.3.exe> --editor-version 6000.3.17f1 --package <release.tgz> --project <another-empty-project> --suite profile
```

The material test compares eight replacements with stock URP/Lit in Chrome and Firefox, then checks Windows uses the originals. The profile test checks the chosen Web quality and pipeline. Run the material mapping tests on their own with this command.

```text
python standard-mapping.py --editor <Unity.exe> --editor-version <exact-version> --package <release.tgz> --project <empty-project>
```

Use `--from-mapping` with the material player test to reuse a completed mapping project. Both runners support `--workers` and `--timeout`.

## Pack a release tarball

From the repository root, use the tag for the version you want to package.

```text
git archive --format=tar.gz --prefix=package/ --output=<release.tgz> <tag>:Packages/com.fieldwork.web-shader-bridge
```

Each release report lists the SHA-256 of the tested tarball.

## Standard particle materials

```text
python particles.py --editor <Unity.exe> --package <release.tgz> --project <particle-project>
python particle-originals.py --editor <Unity.exe> --inputs <particle-project> --project <empty-directory>
python particles.py --editor <Unity.exe> --package <release.tgz> --color-space Linear --project <empty-linear-project>
```

`particles.py` compares the replacements with stock URP materials. `particle-originals.py` builds the original Built-in and URP scenes without the bridge. To test the Project window context menu, run `Fieldwork.WebShaderBridge.Verification.ParticleMenu.Check` on the Web target in the prepared project.

## Legacy particle shaders

Run these two scenes to compare VertexLit Blended alpha, Mobile fog and vertex lighting in Chrome and Firefox. Each project writes `particle-scenes.json` and the Chrome RGBA frames.

```text
python particle-scenes.py --editor <Unity.exe> --pipeline builtin --project <empty-builtin-directory>
python particle-scenes.py --editor <Unity.exe> --pipeline urp --package <release.tgz> --project <empty-urp-directory>
```

To check the 14 stock Legacy and Mobile shaders in native URP, use the prepared particle project and the [6000.0.65f1 Built-in shader archive](https://download.unity3d.com/download_unity/a18e2220bd50/builtin_shaders-6000.0.65f1.zip).

```text
python legacy-particles.py --editor <Unity.exe> --inputs <particle-project> --package <release.tgz> --builtin-sources <unity-shaders.zip> --project <empty-directory>
```

## Material window and Shader Graph

```text
python decals.py --editor <Unity.exe> --package <release.tgz> --project <empty-directory>
python UrpWorkflow~/verify.py --editor <Unity.exe> --package <release.tgz> --project <empty-project>
```

The decal test checks the stock projector, shared materials and camera depth. The graph test runs Feature Examples and Production Ready Shaders from Shader Graph 17.0.4, including missing subgraphs and a broken Custom Function.

For the manual window test, copy `UrpWorkflow~/Player~` to `Assets/WindowPair` in an empty URP Web project. Choose **Tools > Web Shader Bridge Verification > Prepare window sample**. Open the bridge, click **Prepare for Web** and accept the URP/Lit replacement for Courtyard Glass. Build with `Fieldwork.WebShaderBridge.Verification.MaterialPairBuild.Web` and run the browser probe with `MATERIAL_PAIR`. Use `MaterialPairBuild.Windows` to check the original shader.
