using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.Linq;

namespace GameLogr.Editor.Core
{
    public class SelectionTracker
    {
        private bool _enabled;
        private double _lastSelectionTime;
        private const double DebounceSeconds = 2.0;
        private const double SummaryIntervalSeconds = 60.0;
        private double _lastSummaryTime;
        private List<Dictionary<string, object>> _recentSelections = new List<Dictionary<string, object>>();

        public void Initialize(bool enabled)
        {
            _enabled = enabled;
            if (_enabled)
            {
                Selection.selectionChanged += OnSelectionChanged;
                EditorApplication.update += OnEditorUpdate;
            }
        }

        public void Shutdown()
        {
            Selection.selectionChanged -= OnSelectionChanged;
            EditorApplication.update -= OnEditorUpdate;
        }

        public void SetEnabled(bool enabled)
        {
            if (_enabled == enabled) return;
            _enabled = enabled;
            if (_enabled)
            {
                Selection.selectionChanged += OnSelectionChanged;
                EditorApplication.update += OnEditorUpdate;
            }
            else
            {
                Selection.selectionChanged -= OnSelectionChanged;
                EditorApplication.update -= OnEditorUpdate;
            }
        }

        private void OnSelectionChanged()
        {
            if (!_enabled) return;

            double now = EditorApplication.timeSinceStartup;
            if (now - _lastSelectionTime < DebounceSeconds) return;
            _lastSelectionTime = now;

            var selected = Selection.activeObject;
            if (selected == null) return;

            var info = new Dictionary<string, object>
            {
                { "objectName", selected.name },
                { "objectType", selected.GetType().Name }
            };

            if (selected is GameObject go)
            {
                info["components"] = go.GetComponents<Component>()
                    .Where(c => c != null)
                    .Select(c => c.GetType().Name)
                    .ToArray();
            }

            var assetPath = AssetDatabase.GetAssetPath(selected);
            if (!string.IsNullOrEmpty(assetPath))
            {
                info["assetPath"] = assetPath;
            }

            _recentSelections.Add(info);
        }

        private void OnEditorUpdate()
        {
            if (!_enabled) return;

            double now = EditorApplication.timeSinceStartup;
            if (now - _lastSummaryTime < SummaryIntervalSeconds) return;
            _lastSummaryTime = now;

            if (_recentSelections.Count == 0) return;

            EventTracker.Instance.RecordEvent("selection_changed", null, new Dictionary<string, object>
            {
                { "selectionCount", _recentSelections.Count },
                { "selections", _recentSelections.Take(10).ToList() }
            });

            _recentSelections.Clear();
        }
    }
}
