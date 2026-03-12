using System;
using System.Threading.Tasks;
using UnityEngine;

namespace GameLogr.Editor.Core
{
    public static class ConnectionManager
    {
        /// <summary>
        /// True when the server reports a minimum version newer than the current plugin version.
        /// </summary>
        public static bool UpdateAvailable { get; private set; }

        /// <summary>
        /// The minimum plugin version required by the server, if an update is available.
        /// </summary>
        public static string MinimumVersion { get; private set; }

        /// <summary>
        /// Validate the current connection against the server.
        /// Returns a result indicating whether the connection is valid.
        /// On hard auth failures (401) or project deletion (410), performs a full reset.
        /// On transient failures (network errors), does NOT disconnect.
        /// </summary>
        public static async Task<ValidationResult> ValidateConnection()
        {
            if (!PluginConfig.IsConnected)
                return new ValidationResult { Valid = false, Reason = "Not connected" };

            var client = new ApiClient();
            var response = await client.Heartbeat();

            if (response.IsAuthError)
            {
                Debug.LogWarning("[GameLogr] API key is invalid. Disconnecting...");
                PerformFullReset();
                return new ValidationResult { Valid = false, Reason = "API key is invalid or revoked" };
            }

            if (response.IsProjectDeleted)
            {
                Debug.LogWarning("[GameLogr] Dashboard project has been deleted. Disconnecting...");
                PerformFullReset();
                return new ValidationResult { Valid = false, Reason = "Project was deleted from the dashboard" };
            }

            if (!response.Success)
            {
                // Network error or server error — don't disconnect, might be transient
                Debug.LogWarning($"[GameLogr] Heartbeat failed (may be transient): {response.Error}");
                return new ValidationResult { Valid = false, Reason = "Server unreachable", Transient = true };
            }

            // Connection is valid — update cached project name if it changed
            if (response.Data != null && !string.IsNullOrEmpty(response.Data.projectName))
            {
                PluginConfig.ProjectName = response.Data.projectName;
            }

            // Check if plugin version is below the server's minimum requirement
            if (response.Data != null && !string.IsNullOrEmpty(response.Data.minimumPluginVersion))
            {
                if (CompareSemver(PluginVersion.Current, response.Data.minimumPluginVersion) < 0)
                {
                    UpdateAvailable = true;
                    MinimumVersion = response.Data.minimumPluginVersion;
                    Debug.LogWarning($"[GameLogr] Plugin update required. Current: {PluginVersion.Current}, Minimum: {response.Data.minimumPluginVersion}");
                }
                else
                {
                    UpdateAvailable = false;
                    MinimumVersion = null;
                }
            }

            return new ValidationResult { Valid = true };
        }

        /// <summary>
        /// Connect to a project using a link code from the dashboard.
        /// If there's an existing stale connection, resets it first.
        /// </summary>
        public static async Task<bool> ConnectWithLinkCode(string code)
        {
            try
            {
                // If there's an existing connection, clean up first
                if (PluginConfig.IsConnected)
                {
                    Debug.Log("[GameLogr] Cleaning up existing connection before re-linking...");
                    PerformFullReset();
                }

                var client = new ApiClient();
                ApiClient.ExchangeResult result;
                try
                {
                    result = await client.ExchangeLinkCode(code);
                }
                catch (Exception ex) when (ex.Message != null && ex.Message.Contains("project mismatch"))
                {
                    Debug.LogError("[GameLogr] Connection failed: This dashboard project is already linked to a different Unity project.");
                    return false;
                }

                if (result == null)
                {
                    Debug.LogError("[GameLogr] Failed to exchange link code. Check that the code is correct and not expired.");
                    return false;
                }

                PluginConfig.ApiKey = result.ApiKey;
                PluginConfig.ProjectId = result.ProjectId;
                PluginConfig.ProjectName = result.ProjectName;

                Debug.Log($"[GameLogr] Connected to project: {result.ProjectName}");

                // Start tracking now that we're connected
                FileChangeTracker.PopulateBaselineCache();
                EventTracker.Instance.StartTracking();
                SyncManager.Instance.StartSync();

                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[GameLogr] Connection failed: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Disconnect from the current project and clean up all local state.
        /// </summary>
        public static void Disconnect()
        {
            PerformFullReset();
            Debug.Log("[GameLogr] Disconnected and all local data cleared.");
        }

        /// <summary>
        /// Called by SyncManager when a push gets a 401 or 410.
        /// Triggers full reset so the user is prompted to reconnect.
        /// </summary>
        public static void OnAuthFailure()
        {
            Debug.LogError("[GameLogr] Authentication failed during sync. " +
                "Your API key may have been revoked or the project deleted. Disconnecting...");
            PerformFullReset();
        }

        /// <summary>
        /// Full local data cleanup: stop services, clear all credentials and settings,
        /// delete local events file, clear in-memory caches, delete local screenshots.
        /// After this, the plugin is in a completely fresh state.
        /// </summary>
        private static void PerformFullReset()
        {
            // 1. Stop active services
            EventTracker.Instance.StopTracking();
            SyncManager.Instance.StopSync();

            // 2. Delete local event store (events.json) and clear in-memory events
            EventTracker.Instance.DeleteLocalStore();

            // 3. Clear FileChangeTracker's in-memory content/hash caches
            FileChangeTracker.ClearCaches();

            // 4. Delete local screenshots
            ScreenshotManager.Instance.DeleteAllLocalScreenshots();

            // 5. Clear all EditorPrefs settings (must be last so services can
            //    still read config during their shutdown)
            PluginConfig.Disconnect();
        }

        /// <summary>
        /// Simple semver comparison: returns negative if a &lt; b, 0 if equal, positive if a &gt; b.
        /// Only handles numeric major.minor.patch versions.
        /// </summary>
        private static int CompareSemver(string a, string b)
        {
            var partsA = ParseVersion(a);
            var partsB = ParseVersion(b);

            for (int i = 0; i < 3; i++)
            {
                if (partsA[i] != partsB[i])
                    return partsA[i].CompareTo(partsB[i]);
            }
            return 0;
        }

        private static int[] ParseVersion(string version)
        {
            var result = new int[] { 0, 0, 0 };
            if (string.IsNullOrEmpty(version)) return result;

            var parts = version.Split('.');
            for (int i = 0; i < parts.Length && i < 3; i++)
            {
                int.TryParse(parts[i], out result[i]);
            }
            return result;
        }

        public class ValidationResult
        {
            public bool Valid;
            public string Reason;
            /// <summary>
            /// True if the failure is transient (network error, server down).
            /// Plugin should continue in offline mode, not disconnect.
            /// </summary>
            public bool Transient;
        }
    }
}
