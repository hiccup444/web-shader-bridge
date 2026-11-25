using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public sealed class InstancingProbe : MonoBehaviour
    {
        public Material original;
        public Material converted;
        public Mesh mesh;
        Material active;
        Camera view;
        MaterialPropertyBlock properties;
        readonly Matrix4x4[] transforms = new Matrix4x4[2];

        IEnumerator Start()
        {
            view = Camera.main;
            properties = new MaterialPropertyBlock();
            properties.SetVectorArray("i_BaseColor", new[] { new Vector4(1, .02f, .02f, 1), new Vector4(.02f, .08f, 1, 1) });
            transforms[0] = Matrix4x4.TRS(Vector3.left * .43f, Quaternion.identity, Vector3.one * .8f);
            transforms[1] = Matrix4x4.TRS(Vector3.right * .43f, Quaternion.identity, Vector3.one * .8f);
            active = original;
            yield return new WaitForSecondsRealtime(2);
            yield return new WaitForEndOfFrame();
            var reference = ComplexGallery.Pixels();
            active = converted;
            for (int i = 0; i < 4; i++) { yield return null; yield return new WaitForEndOfFrame(); }
            var sample = ComplexGallery.Pixels();
            int side = (int)Mathf.Sqrt(sample.Length), red = 0, blue = 0;
            for (int i = 0; i < sample.Length; i++)
            {
                var p = sample[i];
                if (i % side < side / 2 && p.r > 40 && p.r > p.b * 2) red++;
                if (i % side > side / 2 && p.b > 40 && p.b > p.r * 2) blue++;
            }
            int difference = ComplexGallery.Differences(reference, sample);
            bool ok = SystemInfo.supportsInstancing && converted.enableInstancing && converted.shader.name.StartsWith("Hidden/Fieldwork/Web/") &&
                difference < sample.Length / 1000 && red > sample.Length / 50 && blue > sample.Length / 50;
            Debug.Log("INSTANCES red=" + red + " blue=" + blue + " delta=" + difference + "/" + sample.Length + " instancing=" + SystemInfo.supportsInstancing);
            Debug.Log("INSTANCE_SUITE " + (ok ? "PASS" : "FAIL") + " " + SystemInfo.graphicsDeviceType);
        }

        void Update()
        {
            if (!active || !SystemInfo.supportsInstancing) return;
            var parameters = new RenderParams(active)
            {
                camera = view,
                matProps = properties,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                lightProbeUsage = LightProbeUsage.Off
            };
            Graphics.RenderMeshInstanced(parameters, mesh, 0, transforms);
        }
    }
}
