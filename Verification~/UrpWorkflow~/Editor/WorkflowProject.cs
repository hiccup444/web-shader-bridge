using System;
using System.IO;
using System.Linq;
using UnityEditor;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEngine;

namespace Fieldwork.WebShaderBridge.Verification
{
    public static class WorkflowProject
    {
        public static void Prepare()
        {
            ReviewProject.Configure();
            const string package = "com.unity.shadergraph";
            var info = PackageInfo.GetAllRegisteredPackages().Single(p => p.name == package);
            var samples = UnityEditor.PackageManager.UI.Sample.FindByPackage(package, info.version)
                .Where(s => s.displayName == "Feature Examples" || s.displayName == "Production Ready Shaders").ToArray();
            if (samples.Length != 2) throw new Exception("Expected both Shader Graph sample packs.");
            foreach (var sample in samples)
                if (!sample.Import()) throw new Exception("Could not import " + sample.displayName);
            File.WriteAllText("shadergraph-path.txt", info.resolvedPath);
            Debug.Log("WORKFLOW_PROJECT PASS " + info.version);
        }
    }
}
