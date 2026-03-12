using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameLogr.Editor.Core
{
    [InitializeOnLoad]
    public static class SceneTracker
    {
        static SceneTracker()
        {
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorSceneManager.sceneSaved += OnSceneSaved;
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (!PluginConfig.IsConnected) return;

            EventTracker.Instance.RecordEvent("scene_opened", scene.path, new Dictionary<string, object>
            {
                { "sceneName", scene.name },
                { "openMode", mode.ToString() }
            });
        }

        private static void OnSceneSaved(Scene scene)
        {
            if (!PluginConfig.IsConnected) return;

            EventTracker.Instance.RecordEvent("scene_saved", scene.path, new Dictionary<string, object>
            {
                { "sceneName", scene.name }
            });
        }
    }
}
