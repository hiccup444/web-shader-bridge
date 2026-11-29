# 0.3.0-preview.12 (unpublished)

These results cover the unpublished build that preceded 0.3.0. [Stable release results](../0.3.0/Verification.md)

| Unity 6000.0.65f1 | Completed |
| --- | --- |
| Built-in | 92 Edit Mode tests, Color Cards in Chrome and Firefox, interrupted and repeated Web builds, original shaders on Windows |
| URP 17.0.4 | 142 Edit Mode tests |

With strict variant matching, the converted shader and a fallback with a renamed keyword both rendered green before the toggle and red after it. Preview.11 rendered magenta after the toggle. Chrome used the GeForce RTX 4060 Ti through ANGLE Direct3D 11. Firefox also passed.

Revert restored the original plan after the last material approval. Reverting a later set of approvals kept earlier changes. If the plan changed during review, clicking **Approve** preserved that edit. All 10 Editor tests for these cases passed.

The URP player and Windows checks, full compiler corpus, remaining integration suites and tagged Git install were incomplete for this candidate.

Package SHA-256 `c14a7459923bc611bb416d2d3f9d7d5d9156a9dda2164d44916c63aac9397e46`
