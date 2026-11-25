using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static partial class ComplexFixture
    {
        public static void PrepareAvatars()
        {
            if (Urp || Directory.Exists(Folder)) throw new InvalidOperationException("Use a fresh Built-in project for this fixture.");
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            albedo = Texture("Weave");
            normal = Texture("Normals", true);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.position = Vector3.back * 4;
            camera.orthographic = true;
            camera.orthographicSize = 1.4f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.025f, .03f, .04f);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            sun.transform.rotation = Quaternion.Euler(30, -28, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.gray;
            var gallery = new GameObject("Avatar shaders").AddComponent<ComplexGallery>();
            var mesh = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            mesh.transform.localScale = Vector3.one * 2;
            gallery.subject = mesh.GetComponent<Renderer>();
            foreach (string version in new[] { "9.3", "10.0" })
            {
                string path = "Assets/Upstream/Poiyomi/" + version + "/Toon/Poiyomi Toon.shader";
                var original = At(path);
                var reference = Derived(path, "ReferencePoiyomi" + version.Replace(".", ""),
                    s => Regex.Replace(s, @"(?m)^([ \t]*#pragma target )5\.0\b", "${1}3.5")
                        .Replace("mask = asuint(_UdonClusterMask.Load(int3(atlasTexel, 0)));", "mask = uint4(0,0,0,0);"));
                Material baseReference = null;
                foreach (bool emission in new[] { false, true })
                {
                    string suffix = version + (emission ? " emission" : " base");
                    var expected = Make("Reference " + suffix, reference);
                    var actual = Make("Poiyomi " + suffix, original);
                    foreach (var material in new[] { actual, expected })
                    {
                        material.SetColor("_Color", new Color(.3f, .6f, .8f, 1));
                        if (emission)
                        {
                            material.EnableKeyword("_EMISSION");
                            material.SetFloat("_EnableEmission", 1);
                            material.SetFloat("_EmissionStrength", 1.2f);
                            material.SetColor("_EmissionColor", new Color(.9f, .13f, .03f, 1));
                        }
                        EditorUtility.SetDirty(material);
                    }
                    Pair("Poiyomi " + suffix, expected, actual, "@generated");
                    if (!emission) baseReference = expected;
                    if (emission && version == "10.0")
                    {
                        gallery.featureReference = expected;
                        gallery.controls = new[] { baseReference };
                    }
                }
            }
            gallery.reference = originals.ToArray();
            gallery.test = subjects.ToArray();
            gallery.cases = cases.ToArray();
            gallery.shaderNames = names.ToArray();
            gallery.desktopShaders = subjects.Select(m => m.shader.name).ToArray();
            gallery.subject.sharedMaterial = subjects[0];
            if (!EditorSceneManager.SaveScene(scene, Scene)) throw new IOException(Scene);
            SetWebScene(Scene);
            AssetDatabase.SaveAssets();
        }

        public static void VerifyAvatars()
        {
            var audit = Audit.Run(new[] { Scene }, true, false);
            const string global = "_UdonClusterMask";
            var source = At("Assets/Upstream/Poiyomi/10.0/Toon/Poiyomi Toon.shader");
            var rules = BridgeSettings.instance.optionalTextures;
            if (!rules.Any(r => r.shader == source && r.texture == global))
            {
                if (!audit.integerOptions.Contains((source, global))) throw new InvalidOperationException("Missing Poiyomi integer sampler diagnostic.\n" + audit.Text);
                rules.Add(new OptionalTextureRule { shader = source, texture = global });
                BridgeSettings.instance.SaveRules();
                audit = Audit.Run(new[] { Scene }, true, false);
            }
            File.WriteAllText("avatar-audit.txt", audit.Text);
            WebBuild.Check(audit);
            if (audit.recipe.entries.Count != 4) throw new InvalidOperationException("Expected four avatar materials.\n" + audit.Text);
            if (audit.recipe.entries.Count(e => e.optionalTextures != null && e.optionalTextures.SequenceEqual(new[] { global })) != 2)
                throw new InvalidOperationException("Expected an optional texture rule on both Poiyomi 10 materials.");
            WebBuild.Apply(audit);
        }
    }
}
