using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed partial class BridgeWindow
    {
        bool stale;
        string pipelineLabel;
        Scene[] dirtyBuildScenes = Array.Empty<Scene>();
        string[] buildScenes = Array.Empty<string>();
        BuildProfile preparedProfile;
        long[] settingTimes;
        static readonly string[] SettingsFiles = {
            "ProjectSettings/GraphicsSettings.asset", "ProjectSettings/QualitySettings.asset",
            "ProjectSettings/ProjectSettings.asset", "ProjectSettings/WebShaderBridge.asset", Recipe.PathName
        };

        internal static Scene[] DirtyBuildScenes() => Inventory.Scenes().Select(SceneManager.GetSceneByPath)
            .Where(scene => scene.IsValid() && scene.isLoaded && scene.isDirty).ToArray();

        void OnProjectChange()
        {
            ReadPipeline();
            Repaint();
        }

        void ReadPipeline()
        {
            buildScenes = Inventory.Scenes();
            dirtyBuildScenes = DirtyBuildScenes();
            pipelineLabel = string.Join(", ", Inventory.WebPipelines().Select(p => !p ? "Built-in" :
                p.GetType().Name == "UniversalRenderPipelineAsset" ? "Universal (URP)" :
                p.GetType().Name == "HDRenderPipelineAsset" ? "High Definition (HDRP)" : p.name).Distinct());
        }

        internal bool ReadyToBuild => buildScenes.Length != 0 && MaterialsPrepared;

        internal bool MaterialsPrepared => review != null && applied && !stale && review.errors.Count == 0 && pending.Count == 0 &&
            EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL;

        void CaptureInputs()
        {
            preparedProfile = BuildProfile.GetActiveBuildProfile();
            settingTimes = SettingsFiles.Select(f => File.GetLastWriteTimeUtc(f).Ticks).ToArray();
            ReadPipeline();
        }

        internal void MarkPrepared()
        {
            CaptureInputs();
            applied = true;
            stale = false;
        }

        void InvalidatePreparation()
        {
            if (review == null || stale) return;
            stale = true;
            applied = false;
            message = null;
            Repaint();
        }

        void SceneEdited(Scene scene)
        {
            if (review != null && !stale && Inventory.Scenes().Contains(scene.path)) InvalidatePreparation();
        }

        UndoPropertyModification[] Edited(UndoPropertyModification[] changes)
        {
            if (review != null && !stale && changes.Any(c => c.currentValue.target && EditorUtility.IsPersistent(c.currentValue.target))) InvalidatePreparation();
            return changes;
        }

        void OnInspectorUpdate()
        {
            if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL)
            {
                var scenes = Inventory.Scenes();
                if (!scenes.SequenceEqual(buildScenes)) InvalidatePreparation();
                buildScenes = scenes;
                dirtyBuildScenes = scenes.Select(SceneManager.GetSceneByPath)
                    .Where(scene => scene.IsValid() && scene.isLoaded && scene.isDirty).ToArray();
            }
            if (review != null && !stale && (dirtyBuildScenes.Length != 0 || preparedProfile != BuildProfile.GetActiveBuildProfile() ||
                SettingsFiles.Where((f, i) => File.GetLastWriteTimeUtc(f).Ticks != settingTimes[i]).Any()))
                InvalidatePreparation();
        }
    }

    internal sealed class PreparationAssetChanges : AssetPostprocessor
    {
        internal static event Action Changed;
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] previous)
        {
            if (Changed == null) return;
            if (imported.Concat(deleted).Concat(moved).Concat(previous).Any(p => p != Recipe.PathName && !AssetDatabase.IsValidFolder(p)))
                Changed.Invoke();
        }
    }
}
