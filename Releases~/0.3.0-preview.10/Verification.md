# 0.3.0-preview.10

| Unity | Pipeline | Editor tests | WebGL 2 |
| --- | --- | ---: | --- |
| 6000.0.65f1 | Built-in | 80 passed | Color Cards passed in Chrome |
| 6000.0.65f1 | URP 17.0.4 | 126 passed | Color Cards passed in Chrome |

Both projects installed the release archive, imported the sample and built it in batch mode. The sample assets matched their original hashes after the builds.

The Built-in project also passed a repeat Web build. Its Windows player drew the original materials after switching targets.

The Scene view test sampled the center pixel of a red and a green material. The lighting test read the settings of a closed build scene. Fix all tests covered a partial material plan, repeat runs, conflicting edits, canceled repairs and restoring quality settings.

On Unity 6000.3.17f1 with URP 17.3.0, reverting after an Editor restart restored the active Web Build Profile and project quality settings.

UnityChan Toon Shader 2 tessellation and TextMesh Pro Distance Field replacements compiled for WebGL 2. The checks carried over the toon tint and TMP outline. The Toony Colors Pro 2 check covered a missing installation. Its licensed shaders still need a rendering test.

[Detailed results](https://github.com/hiccup444/web-shader-bridge/releases/download/v0.3.0-preview.10/Verification.zip)
