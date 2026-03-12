using UnityEditor;
using UnityEngine;

namespace GameLogr.Editor.Core
{
    [InitializeOnLoad]
    public static class GameLogrPlugin
    {
        private static bool _initialized;
        private static HierarchyTracker _hierarchyTracker;
        private static CompilationTracker _compilationTracker;
        private static SelectionTracker _selectionTracker;
        private static ProjectStructureTracker _projectStructureTracker;

        static GameLogrPlugin()
        {
            EditorApplication.delayCall += Initialize;
        }

        private static async void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            if (!PluginConfig.IsConnected)
            {
                Debug.Log("[GameLogr] Plugin loaded but not connected. Open Window > GameLogr to connect.");
                return;
            }

            Debug.Log("[GameLogr] Validating connection...");

            var validation = await ConnectionManager.ValidateConnection();

            if (!validation.Valid)
            {
                if (validation.Transient)
                {
                    // Server unreachable but credentials might be fine — start in offline mode
                    Debug.LogWarning($"[GameLogr] Could not reach server ({validation.Reason}). Starting in offline mode — events will be stored locally.");
                    FileChangeTracker.PopulateBaselineCache();
                    EventTracker.Instance.StartTracking();
                    SyncManager.Instance.StartSync();
                    EditorApplication.quitting += OnEditorQuitting;
                }
                else
                {
                    // Hard failure (401 / 410 / project deleted) — already disconnected by ValidateConnection
                    Debug.LogWarning($"[GameLogr] Connection invalid: {validation.Reason}. Open Window > GameLogr to reconnect.");
                }
                return;
            }

            Debug.Log($"[GameLogr] Connected to \"{PluginConfig.ProjectName}\". Initializing tracking...");

            FileChangeTracker.PopulateBaselineCache();
            EventTracker.Instance.StartTracking();
            SyncManager.Instance.StartSync();

            // Initialize Phase 4 trackers
            _hierarchyTracker = new HierarchyTracker();
            _hierarchyTracker.Initialize();

            _compilationTracker = new CompilationTracker();
            _compilationTracker.Initialize();

            _selectionTracker = new SelectionTracker();
            _selectionTracker.Initialize(PluginConfig.CollectSelectionInfo);

            _projectStructureTracker = new ProjectStructureTracker();
            _projectStructureTracker.Initialize();

            EditorApplication.quitting += OnEditorQuitting;
        }

        /// <summary>
        /// Called from the UI when the user toggles selection tracking on/off.
        /// </summary>
        public static void UpdateSelectionTracking(bool enabled)
        {
            _selectionTracker?.SetEnabled(enabled);
        }

        private static void OnEditorQuitting()
        {
            Debug.Log("[GameLogr] Shutting down...");

            // Auto-push remaining events on quit if there are any
            var pending = EventTracker.Instance.PendingEventCount;
            if (pending > 0)
            {
                Debug.Log($"[GameLogr] Pushing {pending} remaining events before quit...");
                // Fire-and-forget; Unity will wait briefly for the editor update cycle
                _ = SyncManager.Instance.PushNow();
            }

            // Shut down Phase 4 trackers
            _hierarchyTracker?.Shutdown();
            _compilationTracker?.Shutdown();
            _selectionTracker?.Shutdown();

            EventTracker.Instance.StopTracking();
            EventTracker.Instance.FlushStore();
            SyncManager.Instance.StopSync();
        }
    }
}
