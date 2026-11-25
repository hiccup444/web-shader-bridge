using System;
using System.Collections;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class ComplexGallery : MonoBehaviour
    {
        public Renderer subject;
        public Material[] reference;
        public Material[] test;
        public string[] cases;
        public string[] shaderNames;
        public string[] resourceNames;
        public string[] desktopShaders;
        public Material stateMaterial;
        public Material[] controls;
        public Material featureReference;
        public bool originalPlayer;

        IEnumerator Start()
        {
            if (resourceNames != null)
                for (int i = 0; i < resourceNames.Length; i++)
                    if (!string.IsNullOrEmpty(resourceNames[i])) test[i] = Resources.Load<Material>(resourceNames[i]);
            if (Application.platform == RuntimePlatform.WindowsPlayer && desktopShaders != null && desktopShaders.Length > 0)
            {
                bool intact = true;
                for (int i = 0; i < test.Length; i++) intact &= test[i] && test[i].shader.name == desktopShaders[i];
                Debug.Log("DESKTOP_ORIGINALS " + (intact ? "PASS" : "FAIL") + " " + SystemInfo.graphicsDeviceType + " materials=" + test.Length);
                Application.Quit(intact ? 0 : 1);
                yield break;
            }
            Time.timeScale = 0;
            var frame = new WaitForEndOfFrame();
            yield return frame;
            yield return new WaitForSecondsRealtime(2);
            bool ok = true;
            if (stateMaterial)
            {
                bool preserved = stateMaterial.GetTag("FixtureGroup", false) == "Leaves" &&
                    stateMaterial.GetTag("RenderType", false) == "TransparentCutout" && stateMaterial.rawRenderQueue == 2475 &&
                    !stateMaterial.GetShaderPassEnabled("ShadowCaster");
                Debug.Log("MATERIAL_STATE " + (preserved ? "PASS" : "FAIL") + " queue=" + stateMaterial.rawRenderQueue +
                    " type=" + stateMaterial.GetTag("RenderType", false) + " shadow=" + stateMaterial.GetShaderPassEnabled("ShadowCaster"));
                ok &= preserved;
            }
            Color32[] previous = null;
            for (int i = 0; i < test.Length; i++)
            {
                subject.sharedMaterial = reference[i];
                if (!reference[i] || !test[i]) { Debug.LogError("Missing material: " + cases[i]); ok = false; continue; }
                Color32[] stable = null;
                int consecutive = 0;
                for (int n = 0; n < 120 && consecutive < 3; n++)
                {
                    yield return null;
                    yield return frame;
                    previous = Pixels();
                    consecutive = stable != null && Differences(stable, previous) < previous.Length / 1000 ? consecutive + 1 : 0;
                    stable = previous;
                }
                if (consecutive < 3) { Debug.LogError("Unstable reference: " + cases[i]); ok = false; }
                subject.sharedMaterial = test[i];
                yield return null;
                yield return frame;
                var image = Pixels();
                int changed = Differences(previous, image);
                if (changed > image.Length / 1000)
                {
                    Debug.Log("REFERENCE " + Describe(reference[i]) + " center=" + previous[previous.Length / 2 + 160]);
                    Debug.Log("SUBJECT " + Describe(test[i]) + " center=" + image[image.Length / 2 + 160]);
                    subject.sharedMaterial = reference[i];
                    yield return null;
                    yield return frame;
                    Debug.Log("REFERENCE REPEAT " + cases[i] + " changed=" + Differences(previous, Pixels()));
                }
                int lit = 0, pink = 0;
                foreach (var c in image)
                {
                    if (Math.Max(c.r, Math.Max(c.g, c.b)) > 35) lit++;
                    if (c.r > 230 && c.b > 230 && c.g < 30) pink++;
                }
                bool identity = shaderNames[i] == "@generated" ? test[i].shader.name.StartsWith("Hidden/Fieldwork/Web/") :
                    test[i].shader.name == shaderNames[i];
                bool match = changed < image.Length / 1000 && lit > image.Length / 35 && pink < image.Length / 500;
                ok &= identity && match;
                Debug.Log("PAIR " + cases[i] + " changed=" + changed + "/" + image.Length + " lit=" + lit + " pink=" + pink +
                    " shader=" + test[i].shader.name + " keywords=" + string.Join(",", test[i].shaderKeywords));
            }
            if (featureReference && controls.Length > 0)
            {
                subject.sharedMaterial = featureReference;
                yield return null;
                yield return frame;
                previous = Pixels();
                foreach (var control in controls)
                {
                    subject.sharedMaterial = control;
                    yield return null;
                    yield return frame;
                    int changed = Differences(previous, Pixels());
                    ok &= changed > previous.Length / 200;
                    Debug.Log("CONTROL " + control.name + " changed=" + changed + "/" + previous.Length);
                }
            }
            var blit = GetComponent<CommunityBlits>();
            if (blit) ok &= blit.Check();
            int columns = Math.Min(test.Length, 3);
            int rows = (test.Length + columns - 1) / columns;
            subject.gameObject.SetActive(false);
            var cam = Camera.main;
            cam.orthographicSize = Math.Max(rows * .88f, columns * .9f / cam.aspect);
            for (int i = 0; i < test.Length; i++)
            {
                var mesh = Instantiate(subject.gameObject);
                mesh.transform.position = new Vector3((i % columns - (columns - 1) * .5f) * 1.75f, ((rows - 1) * .5f - i / columns) * 1.75f, 0);
                mesh.transform.localScale = Vector3.one * 1.55f;
                mesh.GetComponent<Renderer>().sharedMaterial = test[i];
                mesh.SetActive(true);
            }
            Debug.Log("SHADER_GALLERY " + (originalPlayer ? "CONTROL" : ok ? "PASS" : "FAIL") + " " + SystemInfo.graphicsDeviceType);
        }

        static string Describe(Material material)
        {
            string details = material.name + " shader=" + material.shader.name + " queue=" + material.renderQueue;
            foreach (string name in new[] { "_MainTex", "_BaseMap", "_BumpMap", "_NormalMap" })
                if (material.HasProperty(name)) details += " " + name + "=" + material.GetTexture(name)?.name +
                    " scale=" + material.GetTextureScale(name) + " offset=" + material.GetTextureOffset(name);
            return details;
        }

        internal static Color32[] Pixels()
        {
            int size = Mathf.Min(320, Mathf.Min(Screen.height, Screen.width));
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect((Screen.width - size) / 2, (Screen.height - size) / 2, size, size), 0, 0, false);
            var result = texture.GetPixels32();
            Destroy(texture);
            return result;
        }

        internal static int Differences(Color32[] a, Color32[] b)
        {
            int count = 0;
            for (int i = 0; i < a.Length; i++)
                if (Math.Abs(a[i].r - b[i].r) > 3 || Math.Abs(a[i].g - b[i].g) > 3 || Math.Abs(a[i].b - b[i].b) > 3) count++;
            return count;
        }
    }
}
