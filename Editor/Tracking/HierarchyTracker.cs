using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Collections.Generic;
using System.Linq;

namespace GameLogr.Editor.Core
{
    public class HierarchyTracker
    {
        private const int MaxDepth = 2;
        private const int MaxNodes = 500;

        public void Initialize()
        {
            EditorSceneManager.sceneSaved += OnSceneSaved;
        }

        public void Shutdown()
        {
            EditorSceneManager.sceneSaved -= OnSceneSaved;
        }

        private void OnSceneSaved(UnityEngine.SceneManagement.Scene scene)
        {
            var snapshot = CaptureHierarchy(scene);
            if (snapshot != null)
            {
                EventTracker.Instance.RecordEvent("scene_hierarchy_snapshot", scene.path, snapshot);
            }
        }

        private Dictionary<string, object> CaptureHierarchy(UnityEngine.SceneManagement.Scene scene)
        {
            if (!scene.isLoaded) return null;

            var rootObjects = scene.GetRootGameObjects();
            var nodes = new List<Dictionary<string, object>>();
            int nodeCount = 0;

            foreach (var go in rootObjects)
            {
                if (nodeCount >= MaxNodes) break;
                nodes.Add(CaptureNode(go, 0, ref nodeCount));
            }

            return new Dictionary<string, object>
            {
                { "sceneName", scene.name },
                { "scenePath", scene.path },
                { "rootObjectCount", rootObjects.Length },
                { "capturedNodes", nodeCount },
                { "hierarchy", nodes }
            };
        }

        private Dictionary<string, object> CaptureNode(GameObject go, int depth, ref int nodeCount)
        {
            nodeCount++;
            var componentNames = go.GetComponents<Component>()
                .Where(c => c != null)
                .Select(c => c.GetType().Name)
                .ToArray();

            var node = new Dictionary<string, object>
            {
                { "name", go.name },
                { "active", go.activeSelf },
                { "components", componentNames },
                { "childCount", go.transform.childCount }
            };

            if (depth < MaxDepth && go.transform.childCount > 0)
            {
                var children = new List<Dictionary<string, object>>();
                for (int i = 0; i < go.transform.childCount && nodeCount < MaxNodes; i++)
                {
                    children.Add(CaptureNode(go.transform.GetChild(i).gameObject, depth + 1, ref nodeCount));
                }
                node["children"] = children;
            }

            return node;
        }
    }
}
