using System;
using System.Collections;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    [Serializable]
    public class FieldCase
    {
        public string label;
        public GameObject subject;
        public Material material;
        public Material reference;
        public bool generated;
        public bool transmission;
    }

    public sealed class PracticalGallery : MonoBehaviour
    {
        public FieldCase[] cases;
        public Renderer ground;
        public Texture2D spriteTexture;
        Color32[] pixels;
        Mesh uiMesh;

        IEnumerator Start()
        {
            Time.timeScale = 0;
            var camera = Camera.main;
            camera.depthTextureMode |= DepthTextureMode.Depth;
            yield return new WaitForSecondsRealtime(2);
            bool ok = true;
            int index = 0;
            foreach (var c in cases)
            {
                foreach (var other in cases) other.subject.SetActive(false);
                camera.orthographic = !c.transmission;
                camera.fieldOfView = 37;
                SetGround(new Color(.12f, .16f, .22f));
                yield return Capture();
                var empty = pixels;
                c.subject.SetActive(true);
                Bind(c, c.reference);
                yield return Capture();
                var expected = pixels;
                Bind(c, c.material);
                yield return Capture();
                int visible = ComplexGallery.Differences(empty, pixels);
                int changed = ComplexGallery.Differences(expected, pixels);
                int pink = 0;
                foreach (var p in pixels)
                    if (p.r > 230 && p.b > 230 && p.g < 30) pink++;
                bool identity = c.generated ? c.material.shader.name.StartsWith("Hidden/Fieldwork/Web/") :
                    c.material.shader == c.reference.shader;
                bool pass = visible > pixels.Length / 100 && changed < pixels.Length / 1000 && pink < pixels.Length / 500 && identity;
                if (Application.absoluteURL.Contains("capture")) SaveFrame(index, pixels);
                if (c.subject.GetComponentInChildren<CanvasRenderer>())
                {
                    var toned = pixels;
                    c.material.SetFloat("_ToneIntensity", 0);
                    yield return Capture();
                    int toneChange = ComplexGallery.Differences(toned, pixels);
                    Debug.Log("UI_TONE changed=" + toneChange + "/" + pixels.Length);
                    pass &= toneChange > pixels.Length / 20;
                    c.material.SetFloat("_ToneIntensity", 1);
                }
                if (c.transmission)
                {
                    var before = pixels;
                    SetGround(new Color(.82f, .18f, .09f));
                    yield return Capture();
                    int transmitted = 0;
                    for (int p = 0; p < pixels.Length; p++)
                        if (Different(empty[p], before[p]) && Different(pixels[p], before[p])) transmitted++;
                    Debug.Log("WATER " + c.label + " background-dependent pixels=" + transmitted + "/" + pixels.Length);
                    pass &= transmitted > pixels.Length / 200;
                }
                Debug.Log("FIELD " + c.label + " visible=" + visible + " delta=" + changed + " pink=" + pink +
                    " pixels=" + pixels.Length + " shader=" + c.material.shader.name + " result=" + (pass ? "pass" : "fail"));
                ok &= pass;
                index++;
            }
            Debug.Log("FIELD_SUITE " + (ok ? "PASS" : "FAIL") + " " + SystemInfo.graphicsDeviceType);
        }

        static bool Different(Color32 a, Color32 b) =>
            Math.Abs(a.r - b.r) > 3 || Math.Abs(a.g - b.g) > 3 || Math.Abs(a.b - b.b) > 3;

        void SetGround(Color color)
        {
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            ground.SetPropertyBlock(block);
        }

        IEnumerator Capture()
        {
            var frame = new WaitForEndOfFrame();
            for (int i = 0; i < 4; i++) { yield return null; yield return frame; }
            pixels = ComplexGallery.Pixels();
        }

        void Bind(FieldCase c, Material material)
        {
            var terrain = c.subject.GetComponent<Terrain>();
            if (terrain) { terrain.materialTemplate = material; terrain.Flush(); return; }
            var canvas = c.subject.GetComponentInChildren<CanvasRenderer>();
            if (canvas)
            {
                if (!uiMesh)
                {
                    uiMesh = new Mesh();
                    uiMesh.vertices = new[] { new Vector3(-90, -90), new Vector3(-90, 90), new Vector3(90, 90), new Vector3(90, -90) };
                    uiMesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
                    var mask = new Vector4(0, 0, 1, 1);
                    uiMesh.SetUVs(1, new[] { mask, mask, mask, mask });
                    uiMesh.colors32 = new Color32[] { Color.white, Color.white, Color.white, Color.white };
                    uiMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                }
                canvas.materialCount = 1;
                material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ToneIntensity", 1);
                canvas.SetMaterial(material, 0);
                canvas.SetTexture(spriteTexture);
                canvas.SetMesh(uiMesh);
                return;
            }
            c.subject.GetComponent<Renderer>().sharedMaterial = material;
            var system = c.subject.GetComponent<ParticleSystem>();
            if (system)
            {
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                system.Play();
                var particle = new ParticleSystem.EmitParams { position = Vector3.zero, startLifetime = 100, startSize = 1.8f, startColor = Color.white };
                system.Emit(particle, 1);
                system.Simulate(.03f, true, false, false);
                system.Pause();
                Debug.Log("PARTICLES " + system.particleCount + " bounds=" + system.GetComponent<Renderer>().bounds);
            }
        }

        static void SaveFrame(int index, Color32[] image)
        {
            int width = (int)Math.Sqrt(image.Length);
            var saved = new Texture2D(width, width, TextureFormat.RGBA32, false);
            saved.SetPixels32(image);
            saved.Apply();
            string png = Convert.ToBase64String(saved.EncodeToPNG());
            const int chunk = 4096;
            for (int offset = 0; offset < png.Length; offset += chunk)
                Debug.Log("FIELD_FRAME " + index + " " + offset + " " + png.Length + " " +
                    png.Substring(offset, Math.Min(chunk, png.Length - offset)));
            Destroy(saved);
        }
    }
}
