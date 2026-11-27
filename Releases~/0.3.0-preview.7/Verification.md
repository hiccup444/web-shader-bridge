# Preview.7 verification in progress

The same UPM tarball passed 19 material and shader checks in each of three Editors. The table tracks the current candidate. Its SHA-256 is `86bf52a7b46f726c1b35c034c2bcc113279f19790f4c4af34f72dfa270695485`.

| Unity Editor | URP | Edit Mode | WebGL 2 and Windows players |
| --- | --- | --- | --- |
| 6000.0.65f1 | 17.0.4 | 19 passed | Pending |
| 6000.3.17f1 | 17.3.0 | 19 passed | Editor checks only |
| 6000.4.12f1 | 17.4.0 | Pending | Pending |
| 6000.5.11f1 | 17.5.0 | Pending | Pending |
| 6000.6.11f1 | 17.6.0 | 19 passed | Pending |

The passing runs used each Editor's bundled URP Lit inspector to validate converted materials. The cases include Standard transparency and gloss, Legacy Diffuse fade and cutout, and both VertexLit Blended particle shaders. Unity 6.6 wrote all 19 passing NUnit results and reported success. Its Editor stalled during shutdown and was closed after the results were saved.

An earlier tarball passed the material checks and browser comparisons on Unity 6.4. Unity 6.5 rejected that earlier tarball because it called `Object.GetInstanceID()`. The current tarball uses the shader object in its cache key.

The earlier [legacy transparency comparisons](../../Verification~/Results~/LegacySurfaces/README.md) and [full preview.4 regression matrix](../0.3.0-preview.4/Verification.md) identify the package versions they tested.
