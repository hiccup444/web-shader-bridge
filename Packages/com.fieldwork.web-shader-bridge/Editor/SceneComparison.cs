using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed class SceneComparison : IDisposable
    {
        Texture2D original, replacement;
        string caption;
        SceneView view;

        internal void Show(Object asset, FallbackRule rule, string code)
        {
            Dispose();
            var source = asset as Material;
            bool temporary = asset is Shader;
            Shader shader = null;
            Material copy = null;
            try
            {
                if (temporary) source = new Material((Shader)asset);
                if (!source || !source.shader) throw new InvalidOperationException("Select a material with a shader.");
                shader = code == null ? null : ShaderUtil.CreateShaderAsset(code, false);
                var target = code == null ? rule?.fallback : shader;
                bool webOnly = code != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.OpenGLES3 &&
                    Regex.IsMatch(code, @"(?m)^\s*#\s*pragma\s+only_renderers\s+gles3[ \t]*(?://[^\r\n]*)?$");
                if (!target || !target.isSupported || webOnly)
                    throw new InvalidOperationException("The Editor cannot preview this Web pass. Use Build and Run to see it in the player.");
                copy = MaterialBuilder.Create(source, target, rule?.properties ?? new List<PropertyMap>(),
                    rule?.keywords, shader, rule?.standardLit == true, rule?.standardParticles == true, rule?.legacyDiffuse == true);
                Mesh mesh = null;
                int submesh = 0;
                var go = Selection.activeGameObject;
                var renderer = go ? go.GetComponent<Renderer>() : null;
                if (renderer)
                {
                    int index = Array.IndexOf(renderer.sharedMaterials, source);
                    if (index >= 0)
                    {
                        mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : go.GetComponent<MeshFilter>()?.sharedMesh;
                        if (mesh) submesh = Mathf.Min(index, mesh.subMeshCount - 1);
                    }
                }
                if (!mesh)
                {
                    bool flat = source.shader.name.IndexOf("particle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        source.shader.name.IndexOf("sprite", StringComparison.OrdinalIgnoreCase) >= 0;
                    mesh = Resources.GetBuiltinResource<Mesh>(flat ? "Quad.fbx" : "New-Sphere.fbx");
                }
                if (!mesh) throw new InvalidOperationException("Select a scene mesh using this material to compare it.");
                original = Render(source, mesh, submesh);
                replacement = Render(copy, mesh, submesh);
                caption = source.name + "  |  " + mesh.name;
                view = SceneView.lastActiveSceneView ? SceneView.lastActiveSceneView : EditorWindow.GetWindow<SceneView>();
                SceneView.duringSceneGui += Draw;
                EditorApplication.update += CheckView;
                Selection.selectionChanged += Dispose;
                view.Focus();
                view.Repaint();
            }
            catch { Dispose(); throw; }
            finally
            {
                if (copy) Object.DestroyImmediate(copy);
                if (shader) Object.DestroyImmediate(shader);
                if (temporary && source) Object.DestroyImmediate(source);
            }
        }

        internal static Texture2D Render(Material material, Mesh mesh, int submesh)
        {
            var preview = new PreviewRenderUtility();
            try
            {
                preview.BeginStaticPreview(new Rect(0, 0, 256, 256));
                var cam = preview.camera;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(.21f, .21f, .21f);
                cam.transform.position = Vector3.back * 4f;
                cam.transform.rotation = Quaternion.identity;
                cam.orthographic = true;
                cam.orthographicSize = 1.12f;
                cam.nearClipPlane = .1f;
                cam.farClipPlane = 10f;
                preview.lights[0].intensity = 1.1f;
                preview.lights[0].transform.rotation = Quaternion.Euler(35, 35, 0);
                preview.lights[1].intensity = .65f;
                preview.lights[1].transform.rotation = Quaternion.Euler(325, 320, 0);
                preview.ambientColor = Color.gray;
                float scale = 1f / Mathf.Max(.0001f, mesh.bounds.extents.magnitude);
                var matrix = Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-mesh.bounds.center);
                preview.DrawMesh(mesh, matrix, material, submesh);
                preview.Render(true);
                return preview.EndStaticPreview();
            }
            finally { preview.Cleanup(); }
        }

        void Draw(SceneView scene)
        {
            if (scene != view) return;
            Handles.BeginGUI();
            float width = Mathf.Min(scene.position.width - 24f, 500f);
            float side = Mathf.Max(16, (width - 20f) / 2f);
            GUILayout.BeginArea(new Rect(10, 10, width, side + 100f), GUI.skin.window);
            GUILayout.Label(caption, EditorStyles.boldLabel);
            GUILayout.BeginHorizontal();
            foreach (var image in new[] { original, replacement })
            {
                GUILayout.BeginVertical(GUILayout.Width(side));
                GUILayout.Label(image == original ? "Original" : "Web replacement");
                GUILayout.Label(image, GUILayout.Width(side), GUILayout.Height(side));
                GUILayout.EndVertical();
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("Editor lighting. Check Web-only passes and camera effects in the player.", EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button("Close comparison")) Dispose();
            GUILayout.EndArea();
            Handles.EndGUI();
        }

        void CheckView() { if (!view) Dispose(); }

        public void Dispose()
        {
            SceneView.duringSceneGui -= Draw;
            EditorApplication.update -= CheckView;
            Selection.selectionChanged -= Dispose;
            if (original) Object.DestroyImmediate(original);
            if (replacement) Object.DestroyImmediate(replacement);
            if (view) view.Repaint();
            view = null;
        }
    }
}
