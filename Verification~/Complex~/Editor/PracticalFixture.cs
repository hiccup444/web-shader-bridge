using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static partial class ComplexFixture
    {
        const string FieldScene = Folder + "/Field.unity";
        const string Stock = "Packages/com.unity.render-pipelines.universal/Shaders/";

        public static void PrepareField()
        {
            ConfigurePipeline();
            if (Directory.Exists(Folder)) throw new InvalidOperationException("PrepareField requires a fresh fixture project.");
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            albedo = Texture("Weave"); normal = Texture("Normals", true); mask = Texture("Mask");
            if (Urp)
            {
                var pipeline = GraphicsSettings.defaultRenderPipeline;
                foreach (string property in new[] { "supportsCameraDepthTexture", "supportsCameraOpaqueTexture" })
                    pipeline.GetType().GetProperty(property).SetValue(pipeline, true);
                EditorUtility.SetDirty(pipeline);
            }
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Field camera").AddComponent<Camera>();
            cam.tag = "MainCamera"; cam.orthographic = true; cam.orthographicSize = 1.4f;
            cam.transform.position = new Vector3(0, 2.4f, -4); cam.transform.LookAt(Vector3.zero);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.04f, .05f, .06f);
            cam.depthTextureMode = DepthTextureMode.Depth;
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.1f;
            light.transform.rotation = Quaternion.Euler(58, -25, 0);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.gray;
            var gallery = new GameObject("Field gallery").AddComponent<PracticalGallery>();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Opaque backdrop"; ground.transform.position = Vector3.down; ground.transform.localScale = new Vector3(25, .15f, 25);
            gallery.ground = ground.GetComponent<Renderer>();
            gallery.ground.sharedMaterial = Make("Backdrop", Urp ? At(Stock + "Lit.shader") : Shader.Find("Standard"));
            gallery.spriteTexture = albedo;
            var tests = new List<FieldCase>();
            void Add(string label, GameObject go, Material material, Material reference = null, bool generated = false, bool transmission = false)
            {
                go.name = label; go.SetActive(false);
                tests.Add(new FieldCase
                {
                    label = label,
                    subject = go,
                    material = material,
                    reference = reference ? reference : material,
                    generated = generated,
                    transmission = transmission
                });
            }

            if (!Urp)
            {
                const string tri = "Assets/Upstream/Triplanar/StandardTriplanar.shader";
                var reference = Make("Rock-original", At(tri), "_NORMALMAP", "_OCCLUSIONMAP");
                var shader = Derived(tri, "Rock-desktop", s => s.Replace("#pragma target 3.0", "#pragma target 4.5\n        #pragma only_renderers d3d11 metal"));
                var test = Make("Rock-converted", shader, "_NORMALMAP", "_OCCLUSIONMAP");
                var rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                rock.transform.localScale = Vector3.one * 1.9f;
                Add("Triplanar surface conversion", rock, test, reference, true);
            }

            var grassTerrain = new TerrainData { heightmapResolution = 33, size = new Vector3(3.4f, .45f, 3.4f) };
            var layer = new TerrainLayer { diffuseTexture = albedo, normalMapTexture = normal, tileSize = new Vector2(.8f, .8f) };
            AssetDatabase.CreateAsset(layer, Folder + "/Weave.terrainlayer");
            grassTerrain.terrainLayers = new[] { layer };
            float[,] heights = new float[33, 33];
            for (int y = 0; y < 33; y++)
                for (int x = 0; x < 33; x++) heights[y, x] = .35f + .3f * Mathf.Sin(x * .2f) * Mathf.Cos(y * .18f);
            grassTerrain.SetHeights(0, 0, heights);
            AssetDatabase.CreateAsset(grassTerrain, Folder + "/Ground.asset");
            var terrain = Terrain.CreateTerrainGameObject(grassTerrain);
            terrain.transform.position = new Vector3(-1.7f, -.15f, -1.7f);
            var terrainMat = Make("Terrain", Urp ? At(Stock + "Terrain/TerrainLit.shader") : Shader.Find("Nature/Terrain/Standard"));
            Add("Terrain layer", terrain, terrainMat);

            var particles = new GameObject("Particles");
            var system = particles.AddComponent<ParticleSystem>();
            var main = system.main; main.playOnAwake = false; main.startSpeed = 0; main.gravityModifier = 0; main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var shape = system.shape; shape.enabled = false;
            var emission = system.emission; emission.enabled = false;
            var particleMat = Make("Billboard", Urp ? At(Stock + "Particles/ParticlesUnlit.shader") : Shader.Find("Particles/Standard Unlit"));
            Add("Particle billboard", particles, particleMat);

            var art = new GameObject("Sprite").AddComponent<SpriteRenderer>();
            string png = Folder + "/Sprite.png";
            File.Copy(Folder + "/Weave.png", png);
            AssetDatabase.ImportAsset(png);
            var spriteImport = (TextureImporter)AssetImporter.GetAtPath(png);
            spriteImport.textureType = TextureImporterType.Sprite; spriteImport.spriteImportMode = SpriteImportMode.Single;
            spriteImport.spritePixelsPerUnit = 32; spriteImport.SaveAndReimport();
            art.sprite = AssetDatabase.LoadAllAssetsAtPath(png).OfType<Sprite>().Single();
            art.transform.rotation = cam.transform.rotation;
            Add("Cutout sprite", art.gameObject, Make("Sprite", Urp ? At(Stock + "2D/Sprite-Unlit-Default.shader") : Shader.Find("Sprites/Default")));

            var ui = new GameObject("UI", typeof(RectTransform), typeof(Canvas));
            var canvas = ui.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = cam;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
            ui.transform.localScale = Vector3.one * .01f; ui.transform.rotation = cam.transform.rotation;
            var child = new GameObject("Graphic", typeof(RectTransform), typeof(CanvasRenderer));
            child.transform.SetParent(ui.transform, false);
            child.GetComponent<RectTransform>().sizeDelta = new Vector2(180, 180);
            Add("UIEffect canvas", ui, Make("UIEffect", At("Packages/com.coffee.ui-effect/Shaders/UIEffect.shader"), "TONE_SEPIA"));

            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.transform.localScale = Vector3.one * .42f;
            var waterMat = Make("Water", At(Urp ? "Assets/Upstream/WaterURP/Water.shadergraph" : "Assets/Upstream/WaterBuiltIn/Stylized Water.shader"));
            foreach (string prop in new[] { "_Wave1Amplitude", "_Wave2Amplitude", "_FoamContribution", "_ReflectionContribution", "_Use_Waves" })
                if (waterMat.HasProperty(prop)) waterMat.SetFloat(prop, 0);
            if (waterMat.HasProperty("_WaveNormalMap")) waterMat.SetTexture("_WaveNormalMap", normal);
            if (waterMat.HasProperty("_SparklesNormalMap")) waterMat.SetTexture("_SparklesNormalMap", normal);
            foreach (string prop in new[] { "_EdgeFoamColor", "_SSSColor", "_SparkleColor", "_SunSpecularColor" })
                if (waterMat.HasProperty(prop)) waterMat.SetColor(prop, Color.black);
            if (waterMat.HasProperty("_DepthDensity")) waterMat.SetFloat("_DepthDensity", .15f);
            if (waterMat.HasProperty("_Foam_Color")) waterMat.SetColor("_Foam_Color", Color.clear);
            if (waterMat.HasProperty("_Shallow_Water_Color")) waterMat.SetColor("_Shallow_Water_Color", new Color(.08f, .5f, .55f, .25f));
            if (waterMat.HasProperty("_Deep_Water_Color")) waterMat.SetColor("_Deep_Water_Color", new Color(.03f, .2f, .38f, .45f));
            if (waterMat.HasProperty("_Refraction_Strenght")) waterMat.SetFloat("_Refraction_Strenght", .06f);
            EditorUtility.SetDirty(waterMat);
            if (Urp) Add("Refractive water graph",water,waterMat,transmission:true);
            else
            {
                string path=AssetDatabase.GetAssetPath(waterMat.shader);
                var gated=Derived(path,"DesktopWater",s=>s.Replace("#pragma vertex vert","#pragma only_renderers d3d11 metal\n            #pragma vertex vert"));
                var web=SaveAs(new Material(waterMat){shader=gated},"Water-converted");
                Add("GrabPass water conversion",water,web,waterMat,true,true);
            }
            gallery.cases = tests.ToArray();
            if (!EditorSceneManager.SaveScene(scene, FieldScene)) throw new IOException(FieldScene);
            SetWebScene(FieldScene);
            AssetDatabase.SaveAssets();
        }

        public static void VerifyField()
        {
            var audit = ReviewPrimaryPasses(FieldScene, false);
            File.WriteAllText("field-audit.txt", audit.Text);
            WebBuild.Check(audit);
            if (Urp)
            {
                var water = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Water.mat");
                int original = water.rawRenderQueue;
                try
                {
                    water.renderQueue = (int)RenderQueue.Geometry;
                    var early = Audit.Run(new[] { FieldScene }, true, false);
                    if (!early.errors.Any(e => e.Contains("Water.mat") && e.Contains("before the standard scene color copy")))
                        throw new Exception("An opaque queue override failed to flag the water draw.\n" + early.Text);
                    Debug.Log("WATER_QUEUE PASS transparent shader default and opaque material override");
                }
                finally { water.renderQueue = original; }
            }
            if (audit.recipe.entries.Count != (Urp ? 0 : 2)) throw new Exception("Unexpected field plan.\n" + audit.Text);
            WebBuild.Apply(audit);
        }

        public static void BuildField()
        {
            var build = BuildPipeline.BuildPlayer(new[] { FieldScene }, "Players/Web", BuildTarget.WebGL, BuildOptions.None);
            Debug.Log("FIELD BUILD " + build.summary.result + " errors=" + build.summary.totalErrors);
            if (build.summary.result != BuildResult.Succeeded || build.summary.totalErrors != 0) throw new Exception("Field build failed.");
        }
    }
}
