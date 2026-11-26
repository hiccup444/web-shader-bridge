using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public class ParticleComparison : MonoBehaviour
    {
        public Camera view;
        public ParticleSystem particles;
        public Transform background;
        public Material[] source, reference;
        public string[] labels;
        public bool captureNative, builtIn, compareVertexLit;

        IEnumerator Start()
        {
            if (Application.platform == RuntimePlatform.WindowsPlayer)
            {
                if (compareVertexLit)
                {
                    bool kept = source.Length == 6 && source[0].shader.name == "Legacy Shaders/Particles/VertexLit Blended" &&
                        source[0].renderQueue == 3000 && source[2].shader.name == "Mobile/Particles/VertexLit Blended" &&
                        source[2].rawRenderQueue == 3109 && source[0].GetColor("_EmisColor").r > .8f && source[2].GetColor("_EmisColor").b > .8f;
                    Debug.Log("VERTEXLIT_ORIGINALS " + (kept ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
                    Application.Quit(kept ? 0 : 1);
                    yield break;
                }
                string[] modes = { "Opaque", "Cutout", "Fade", "Premultiplied", "Additive", "Subtractive", "Multiply" };
                bool original = source.Length == 22 && labels.Length == source.Length;
                for (int i = 0; i < source.Length; i++)
                {
                    string[] words = labels[i].Split(' ');
                    string expected = words[0] == "Lit" ? "Particles/Standard Surface" : "Particles/Standard Unlit";
                    int mode = Array.IndexOf(modes, words[1]);
                    var material = source[i];
                    bool ok = material && material.shader && material.shader.name == expected && mode >= 0 && material.GetFloat("_Mode") == mode;
                    Debug.Log("PARTICLE_ORIGINAL " + labels[i] + " shader=" + (material && material.shader ? material.shader.name : "missing") + " pass=" + ok);
                    original &= ok;
                }
                Debug.Log("PARTICLE_ORIGINALS " + (original ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
                Application.Quit(original ? 0 : 1);
                yield break;
            }
            var target = new RenderTexture(112, 112, 24, RenderTextureFormat.ARGB32);
            view.targetTexture = target;
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            void Spawn(float x, float y, float size, Color color)
            {
                var emit = new ParticleSystem.EmitParams { position = new Vector3(x, y, 0), startSize = size,
                    startLifetime = 45, startColor = color, velocity = Vector3.zero };
                particles.Emit(emit, 1);
            }
            Spawn(-.22f, -.05f, 1.5f, new Color(.9f, .6f, .8f, .75f));
            Spawn(.3f, .18f, 1.18f, new Color(.38f, .85f, .65f, .7f));
            particles.Simulate(.2f, false, false);
            particles.Pause();
            renderer.enabled = false;
            for (int frame = 0; frame < 5; frame++) yield return new WaitForEndOfFrame();
            var empty = Read(target);
            renderer.enabled = true;
            if (captureNative)
            {
                var captured = compareVertexLit ? new List<Color32[]>() : null;
                SaveFrame(0, empty);
                for (int i = 0; i < labels.Length; i++)
                {
                    var material = builtIn ? source[i] : reference[i];
                    renderer.sharedMaterial = material;
                    for (int frame = 0; frame < 4; frame++) yield return new WaitForEndOfFrame();
                    var pixels = Read(target);
                    captured?.Add(pixels);
                    SaveFrame(i + 1, pixels);
                    int visible = pixels.Where((pixel, n) => Difference(pixel, empty[n]) > 8).Count();
                    Debug.Log("PARTICLE_NATIVE_FRAME " + (i + 1) + " " + labels[i] + " visible=" + visible + " shader=" + material.shader.name);
                }
                if (compareVertexLit)
                {
                    int Count(Color32[] a, Color32[] b, int threshold) => a.Where((p, i) => Difference(p, b[i]) > threshold).Count();
                    int legacy = Count(captured[0], captured[1], 4), mobile = Count(captured[2], captured[3], 4);
                    int visible = Mathf.Min(Count(captured[1], empty, 8), Count(captured[3], empty, 8));
                    int opaque = Count(captured[1], captured[4], 4), emission = Count(captured[1], captured[5], 4);
                    bool passed = legacy <= 16 && mobile <= 16 && visible > 100 && opaque > 100 && emission > 100 &&
                        source.All(m => m.shader.name == "Universal Render Pipeline/Particles/Lit") &&
                        UnityEngine.Rendering.RenderPipelineManager.currentPipeline?.GetType().FullName == "UnityEngine.Rendering.Universal.UniversalRenderPipeline";
                    Debug.Log("VERTEXLIT_PAIRS " + (passed ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType +
                        " legacy=" + legacy + " mobile=" + mobile + " visible=" + visible + " opaque=" + opaque + " emission=" + emission);
                }
                else Debug.Log("PARTICLE_CAPTURE PASS " + SystemInfo.graphicsDeviceType);
                yield break;
            }
            var frames = new Dictionary<string, Color32[]>();
            bool success = true;
            for (int i = 0; i < reference.Length; i++)
            {
                renderer.sharedMaterial = reference[i];
                for (int frame = 0; frame < 4; frame++) yield return new WaitForEndOfFrame();
                var expected = Read(target);
                frames.Add(labels[i], expected);
                renderer.sharedMaterial = source[i];
                for (int frame = 0; frame < 4; frame++) yield return new WaitForEndOfFrame();
                var actual = Read(target);
                int visible = expected.Where((p, n) => Difference(p, empty[n]) > 8).Count();
                int changed = actual.Where((p, n) => Difference(p, expected[n]) > 4).Count();
                bool ok = visible > 100 && changed <= 16;
                Debug.Log("PARTICLE_CASE " + labels[i] + " different=" + changed + " visible=" + visible + " shader=" + source[i].shader.name + " pass=" + ok);
                success &= ok;
            }
            bool Compare(string label, Color32[] a, Color32[] b, bool different)
            {
                int pixels = a.Where((p, n) => Difference(p, b[n]) > 4).Count();
                bool ok = different ? pixels > 100 : pixels <= 16;
                Debug.Log("PARTICLE_CONTROL " + label + " changed=" + pixels + " pass=" + ok);
                return ok;
            }
            foreach (var option in new[] { "flipbook", "soft particles", "camera fade", "subtractive tint", "emission", "distortion" })
                success &= Compare(option, frames["Unlit Fade"], frames["Unlit Fade " + option], true);
            success &= Compare("stored emission off", frames["Unlit Fade"], frames["Unlit Fade stored emission off"], false);
            success &= Compare("stock particle UVs", frames["Lit Fade"], frames["Lit Fade custom queue and UV"], false);
            foreach (string mode in new[] { "Cutout", "Fade", "Premultiplied", "Additive", "Subtractive", "Multiply" })
                success &= Compare(mode + " against opaque", frames["Unlit Opaque"], frames["Unlit " + mode], true);
            success &= Compare("reverse subtract against additive", frames["Unlit Subtractive"], frames["Unlit Additive"], true);
            background.position += Vector3.forward * 1.5f;
            renderer.sharedMaterial = reference[Array.IndexOf(labels, "Unlit Fade")];
            for (int frame = 0; frame < 4; frame++) yield return new WaitForEndOfFrame();
            var far = Read(target);
            renderer.sharedMaterial = reference[Array.IndexOf(labels, "Unlit Fade soft particles")];
            for (int frame = 0; frame < 4; frame++) yield return new WaitForEndOfFrame();
            success &= Compare("soft beyond fade range", far, Read(target), false);
            Debug.Log("PARTICLE_PAIRS " + (success ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
            view.targetTexture = null;
            Destroy(target);
        }

        static void SaveFrame(int index, Color32[] pixels)
        {
            int side = (int)Math.Sqrt(pixels.Length);
            var image = new Texture2D(side, side, TextureFormat.RGB24, false);
            image.SetPixels32(pixels);
            image.Apply();
            string png = Convert.ToBase64String(image.EncodeToPNG());
            for (int offset = 0; offset < png.Length; offset += 4096)
                Debug.Log("FIELD_FRAME " + index + " " + offset + " " + png.Length + " " + png.Substring(offset, Math.Min(4096, png.Length - offset)));
            Destroy(image);
        }

        static int Difference(Color32 a, Color32 b) => Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));

        static Color32[] Read(RenderTexture target)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            var pixels = image.GetPixels32();
            RenderTexture.active = previous;
            Destroy(image);
            return pixels;
        }
    }
}
