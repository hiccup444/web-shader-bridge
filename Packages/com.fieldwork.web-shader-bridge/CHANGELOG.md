# Changelog

## Unreleased

- updating docs

## 0.3.2

- Fixed a forward-pass keyword on a fallback material causing the audit to reject a valid shadow pass.
- Materials used only by `EditorOnly` scene objects or their children no longer require a Web fallback, even when they share an asset file with a player material.
- Clarified how to create a runtime material from a prepared material or an explicitly assigned Web shader.

## 0.3.1

- Fixed a Web build passing when a Shader Variant Collection enabled a keyword that the original shader couldn't run. The audit checks each recorded pass and keyword combination, including shaders used only by a collection. A failed check shows the collection, shader, pass and keywords.

## 0.3.0

- The dashboard shows when the Web profile has no scenes. Each material's review card explains why it needs a fix.
- Web replacements now keep registered runtime keyword variants. If a fallback doesn't support a registered pass or keyword combination, the audit identifies it.
- **Revert last preparation** now undoes the material replacements you approved, even when every change needed approval.

## 0.3.0-preview.11

- **Prepare for Web** shows the proposed edits before saving. The dashboard groups materials that use the same shader so you can review their replacements together.
- Editing a material, scene or build setting disables **Build and Run Web** until you prepare the project again. Rendering warnings and failed checks appear beside the button.
- Particle previews identify the vertex streams needed for stock URP flipbooks and normal maps.

## 0.3.0-preview.10

- Added a button to apply safe fixes, an option to revert them and a Web setup checklist. You can compare a replacement with the original material in Scene view.
- Added scene lighting checks, a problem report you can save to a file, and import and export for fallback rules.

## 0.3.0-preview.9

- Shortened the setup guide, compatibility notes and test instructions.

## 0.3.0-preview.8

- Added package links and a Windows troubleshooting note for long Editor paths.
- Tested particle alpha, fog and vertex lighting in WebGL 2. Updated the Mobile fog warning.

## 0.3.0-preview.7

- Added URP replacements for Legacy Diffuse fade and cutout materials and both VertexLit Blended particle shaders.
- Fixed a shader audit compile error on Unity 6.5.
- Linked both known Forward+ browser issues from Rendering settings.
- Added the MIT license.
