using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public class ParticleSceneProbe : MonoBehaviour
    {
        public Camera view;
        public ParticleSystem emitter;
        public Light point;
        public Material[] materials;
        public string[] labels;
        public bool urp;

        static Mesh Grid(int divisions)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color32>();
            var uv = new List<Vector2>();
            var indices = new List<int>();
            for (int y = 0; y <= divisions; y++)
            for (int x = 0; x <= divisions; x++)
            {
                var pos = new Vector2(x, y) / divisions;
                uv.Add(pos);
                vertices.Add(new Vector3(2 * pos.x - 1, 2 * pos.y - 1, 0));
                normals.Add(Vector3.back);
                colors.Add(Color.white);
                if (x == divisions || y == divisions) continue;
                int a = vertices.Count - 1, b = a + divisions + 1;
                indices.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            return mesh;
        }

        IEnumerator Start()
        {
            yield return new WaitForEndOfFrame();
            string pipeline = RenderPipelineManager.currentPipeline?.GetType().Name ?? "BuiltIn";
            if (pipeline != (urp ? "UniversalRenderPipeline" : "BuiltIn") ||
                SystemInfo.graphicsDeviceType != GraphicsDeviceType.OpenGLES3)
                throw new InvalidOperationException("Unexpected renderer: " + pipeline + " " + SystemInfo.graphicsDeviceType);

            var target = new RenderTexture(64, 64, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(64, 64, TextureFormat.RGBA32, false, true);
            view.targetTexture = target;
            var draw = emitter.GetComponent<ParticleSystemRenderer>();
            var coarse = Grid(1);
            var dense = Grid(16);
            draw.mesh = coarse;
            emitter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            emitter.Play();
            emitter.Emit(new ParticleSystem.EmitParams { position = Vector3.zero, startSize = 1,
                startLifetime = 300, startColor = Color.white, velocity = Vector3.zero }, 1);
            emitter.Simulate(.05f, false, false, false);
            emitter.Pause();
            if (emitter.particleCount != 1) throw new InvalidOperationException("Expected one live mesh particle.");
            int capture = 0;
            IEnumerator Frame(string label)
            {
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                var previous = RenderTexture.active;
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
                pixels.Apply();
                RenderTexture.active = previous;
                Color32 center = pixels.GetPixel(32, 32);
                Debug.Log("PARTICLE_SCENE " + capture + " " + label + " " +
                    center.r + " " + center.g + " " + center.b + " " + center.a);
                if (Application.absoluteURL.Contains("capture=1"))
                {
                    string png = Convert.ToBase64String(pixels.EncodeToPNG());
                    for (int off = 0; off < png.Length; off += 4096)
                        Debug.Log("FIELD_FRAME " + capture + " " + off + " " + png.Length + " " +
                            png.Substring(off, Math.Min(4096, png.Length - off)));
                }
                capture++;
            }

            draw.enabled = false;
            yield return Frame("clear");
            draw.enabled = true;
            for (int i = 0; i < materials.Length; i++)
            {
                var mat = new Material(materials[i]);
                string expected = urp ? "Universal Render Pipeline/Particles/Lit" :
                    (labels[i] == "legacy" ? "Legacy Shaders" : "Mobile") + "/Particles/VertexLit Blended";
                if (mat.shader.name != expected) throw new InvalidOperationException(labels[i] + " uses " + mat.shader.name);
                draw.sharedMaterial = mat;
                draw.mesh = coarse;
                point.enabled = false;
                RenderSettings.fog = false;
                view.transform.position = new Vector3(0, 0, -2);
                yield return Frame(labels[i] + ".clearAir");
                RenderSettings.fog = true;
                yield return Frame(labels[i] + ".nearFog");
                view.transform.position = new Vector3(0, 0, -9);
                yield return Frame(labels[i] + ".farFog");

                RenderSettings.fog = false;
                view.transform.position = new Vector3(0, 0, -2);
                mat.SetColor(urp ? "_EmissionColor" : "_EmisColor", Color.black);
                yield return Frame(labels[i] + ".unlit");
                point.enabled = true;
                yield return Frame(labels[i] + ".coarse");
                draw.mesh = dense;
                yield return Frame(labels[i] + ".dense");
                Destroy(mat);
            }
            Debug.Log("PARTICLE_CAPTURE PASS " + SystemInfo.graphicsDeviceType + " " + pipeline + " frames=" + capture);
            view.targetTexture = null;
            Destroy(target);
            Destroy(pixels);
            Destroy(coarse);
            Destroy(dense);
        }
    }
}
