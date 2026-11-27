# Web Shader Bridge 0.3.0-preview.7

Legacy Diffuse fade and cutout materials now have a Simple Lit replacement on Web. The Legacy and Mobile VertexLit Blended particle materials have a Particles/Lit replacement. The material preview offers an upgrade for compatible older rules and flags overrides that would disable a cutout. The Forward+ and additional light shadows finding links to both reported Unity issues.

The repository and the UPM package include the [MIT license](../../LICENSE). The package manifest names hiccup444 as its author.

Install the [UPM tarball](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.7/com.fieldwork.web-shader-bridge-0.3.0-preview.7.tgz) or use the tagged Git URL in the [quick start](../../README.md). The tarball has SHA-256 `62d92e159f669bed074d129922e1afe6fe4997c67f0995516a67cd78caef8375`. All 102 files match package tree `bb8f17655163101e06b41a5e4c4137944fb47e59`. The [verification archive](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.7/Verification.zip) contains the named results and individual browser comparisons.

The release download includes `git-install.json` with the resolved Git commit, the installed file checks, the license, the author and the Color Cards sample import from a fresh Unity project.

## Standard materials in URP

| Unity Editor | URP | Edit Mode | Chrome / Firefox, WebGL 2 | Windows after Web |
| --- | --- | ---: | --- | --- |
| 6000.0.65f1 | 17.0.4 | 19/19 | 8/8 in each browser | Original shaders, Direct3D11 |
| 6000.3.17f1 | 17.3.0 | 19/19 | Editor checks only | Editor checks only |
| 6000.4.12f1 | 17.4.0 | 19/19 | 8/8 in each browser | Original shaders, Direct3D12 |
| 6000.5.11f1 | 17.5.0 | 19/19 | 8/8 in each browser | Original shaders, Direct3D12 |
| 6000.6.11f1 | 17.6.0 | 19/19 | 8/8 in each browser | Original shaders, Direct3D12 |

Each Edit Mode run exercised the stock Lit inspector through the package's normal material builder. The 19 cases cover distinct shader identities in the compiler cache, Standard surface state, gloss maps, custom queues, detail UVs, old rules, Legacy Diffuse, VertexLit particles and the two issue links. Each tested URP version shipped `Shaders/Lit.shader` and declared `UnityEditor.Rendering.Universal.ShaderGUI.LitShader`.

The player tests compared eight Standard replacements with stock URP references. The controls varied gloss, alpha cutoff, fade and highlights. Windows used the original shaders, and the source material hashes matched before and after both builds.

Unity 6.5 rejected an earlier package at compile time because the audit used `Object.GetInstanceID()`. The cache now uses the shader object, pass, renderer, draw options and keywords. The cache test uses two distinct shaders with the same name and different queues.

On Windows, a long Editor installation path also left Unity 6.5's bundled SRP Core package missing a converter source file. Installing the Editor at a shorter path restored the file. Unity 6.4's Windows player selected Direct3D 12, which exposed an older verifier that only recognized a Direct3D 11 success message. The verifier now records the API the player used.

## Earlier coverage

The [preview.6 material report](../../Verification~/Results~/LegacySurfaces/README.md) records the browser and Windows comparisons for the four merged legacy replacements. The [preview.4 report](../0.3.0-preview.4/Verification.md) records the full Built-in and URP compiler, Addressables, Shader Graph and build recovery matrix. Those broader suites ran on the tarballs named in their reports. Legacy Transparent/Specular still needs a custom fallback.

## Downloads

Historical tarballs and evidence archives are attached to their matching GitHub Releases. All 21 migrated assets across 11 versions matched their earlier Git blobs by size and SHA-256. The evidence archive includes the download URLs and checksums.
