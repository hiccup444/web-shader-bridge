# Web Shader Bridge 0.2.0

## Release tarball

The release tarball passed one browser run, a fresh Built-in install with `WebBuild.Verify`, and an Editor test for an inherited Keijiro texture and tint. Testing on a fresh URP install and its Web player was incomplete.

## Earlier builds

The earlier gallery runs used Unity 6000.0.65f1 with Built-in and URP 17.0.4, plus Unity 6000.3.17f1 with Built-in and URP 17.3.0. Chrome 158.0.8127.37 and Firefox 160.0.1 ran on Windows.

| Keyword matrix | Kept | Converted | Unresolved |
| --- | ---: | ---: | ---: |
| Built-in | 344 | 0 | 0 |
| URP | 304 | 128 | 0 |

- Fixing the DELTation URP tag restored ten toon presets. UnityChan raster, Roystan's linked shadow pass and the Keijiro triplanar materials matched their references.
- The water, blit, UI, texture-array and sprite tests changed the input between draws to check the effect was visible.
- Poiyomi 9.3 and 10.0 compiled after lowering the shader target. This release didn't compare their rendering with the originals.
- Build checks covered interrupted and repeat Web builds, Windows D3D11, a separate Addressables 2.7.6 catalog and the HDRP 17.0.4 diagnostic.

The test data identifies the tarball for each run.

[Package](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.0/com.fieldwork.web-shader-bridge-0.2.0.tgz) | [Test data](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.2.0/Shader-verification-evidence.zip)

Tarball SHA-256 `f817b157ff087a4772cee8120d0c48bd490fce35b7548d3cbb2c3ace8089d09f`
