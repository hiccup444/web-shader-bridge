using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

public class StockSurfaceView : MonoBehaviour
{
    public Camera view;
    public MeshRenderer mesh;
    public Material[] materials;
    public string stage;
    public bool compareOpacity;

    IEnumerator Start()
    {
        if (compareOpacity && Application.platform == RuntimePlatform.WindowsPlayer)
        {
            bool kept = materials[0].shader.name == "Legacy Shaders/Transparent/Diffuse" &&
                materials[2].shader.name == "Legacy Shaders/Transparent/Cutout/Diffuse" && materials[2].rawRenderQueue == 2468;
            Debug.Log("LEGACY_SURFACE_ORIGINALS " + (kept ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType);
            Application.Quit(kept ? 0 : 1);
            yield break;
        }
        var captures = new System.Collections.Generic.List<Color32[]>();
        var target = new RenderTexture(96, 96, 24, RenderTextureFormat.ARGB32);
        var pixels = new Texture2D(96, 96, TextureFormat.RGB24, false);
        view.targetTexture = target;
        mesh.enabled = false;
        Color32[] Read()
        {
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, 96, 96), 0, 0);
            pixels.Apply();
            RenderTexture.active = previous;
            return pixels.GetPixels32();
        }
        for (int frame = 0; frame < 5; frame++) yield return new WaitForEndOfFrame();
        var background = Read();
        mesh.enabled = true;
        bool ready = RenderPipelineManager.currentPipeline?.GetType().Name == "UniversalRenderPipeline";
        foreach (var material in materials)
        {
            mesh.sharedMaterial = material;
            for (int frame = 0; frame < 3; frame++) yield return new WaitForEndOfFrame();
            var image = Read();
            if (compareOpacity) captures.Add(image);
            int visible = image.Where((p, i) => Mathf.Max(Mathf.Abs(p.r - background[i].r), Mathf.Abs(p.g - background[i].g), Mathf.Abs(p.b - background[i].b)) > 8).Count();
            int error = image.Count(p => p.r > 220 && p.g < 45 && p.b > 220);
            uint hash = 2166136261;
            foreach (var pixel in image) unchecked { hash = (hash ^ pixel.r) * 16777619; hash = (hash ^ pixel.g) * 16777619; hash = (hash ^ pixel.b) * 16777619; }
            Debug.Log("STOCK_ROW " + material.name + "|" + material.shader.name + "|" + visible + "|" + error + "|" + hash.ToString("x8"));
            if (material.name == "URP control") ready &= visible > 300 && error == 0;
        }
        if (compareOpacity)
        {
            int Changed(Color32[] a, Color32[] b) => a.Where((p, i) => Mathf.Max(Mathf.Abs(p.r - b[i].r), Mathf.Abs(p.g - b[i].g), Mathf.Abs(p.b - b[i].b)) > 4).Count();
            int fade = Changed(captures[0], captures[1]), cutout = Changed(captures[2], captures[3]);
            int opaque = Changed(captures[1], captures[4]), threshold = Changed(captures[3], captures[5]);
            int visible = Mathf.Min(Changed(captures[1], background), Changed(captures[3], background));
            ready &= fade <= 16 && cutout <= 16 && opaque > 100 && threshold > 100 && visible > 100 &&
                materials.All(m => m.shader.name == "Universal Render Pipeline/Simple Lit");
            Debug.Log("LEGACY_OPACITY " + (ready ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType +
                " fade=" + fade + " cutout=" + cutout + " opaque=" + opaque + " threshold=" + threshold + " visible=" + visible);
            yield break;
        }
        Debug.Log("STOCK_SURFACES " + (ready ? "PASS " : "FAIL ") + SystemInfo.graphicsDeviceType + " " + stage + " " + materials.Length);
    }
}
