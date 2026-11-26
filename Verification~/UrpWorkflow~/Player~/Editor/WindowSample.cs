using System;
using System.IO;
using System.Linq;
using Fieldwork.WebShaderBridge.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class WindowSample
    {
        [MenuItem("Tools/Web Shader Bridge Verification/Prepare window sample")]
        public static void Prepare()
        {
            const string path = "Assets/CourtyardGlass.shader";
            if (File.Exists(path)) throw new InvalidOperationException("Use a fresh verification project.");
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(WebBuild).Assembly);
            var sample = UnityEditor.PackageManager.UI.Sample.FindByPackage(package.name, package.version).Single();
            if (!sample.isImported && !sample.Import()) throw new IOException("Color Cards could not be imported.");
            Directory.CreateDirectory("Assets/Resources");
            File.WriteAllText(path, "Shader \"Studio/Glass Refraction\" { Properties { [MainColor] _Tint (\"Tint\",Color)=(0.3,0.75,0.95,1) } " +
                "SubShader { GrabPass { } Pass { CGPROGRAM\n#pragma vertex vert_img\n#pragma fragment F\n#include \"UnityCG.cginc\"\n" +
                "fixed4 F(v2f_img i) : SV_Target { return 1; }\nENDCG\n} } Fallback Off }");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            AssetDatabase.CreateAsset(new Material(shader), "Assets/Resources/Courtyard Glass.mat");
            string scene = AssetDatabase.FindAssets("ColorCards t:Scene").Select(AssetDatabase.GUIDToAssetPath).Single();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scene, true) };
            EditorSceneManager.OpenScene(scene);
            AssetDatabase.SaveAssets();
        }
    }
}
