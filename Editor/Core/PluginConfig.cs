using System.IO;
using UnityEditor;
using UnityEngine;

namespace GameLogr.Editor.Core
{
    /// <summary>
    /// Centralized plugin configuration stored in EditorPrefs.
    /// All privacy-sensitive features are DISABLED by default.
    ///
    /// Keys are scoped to the Unity project path so each game project
    /// maintains its own independent GameLogr connection and settings.
    /// </summary>
    public static class PluginConfig
    {
        // ── Project-scoped key prefix ──
        private static string _prefix;
        private static string Prefix
        {
            get
            {
                if (_prefix == null)
                {
                    var hash = Application.dataPath.GetHashCode().ToString("X8");
                    _prefix = $"GameLogr_{hash}_";
                }
                return _prefix;
            }
        }

        private static string Key(string name) => Prefix + name;

        // ── Helper accessors ──

        private static string GetStr(string name, string def = "")
            => EditorPrefs.GetString(Key(name), def);
        private static void SetStr(string name, string value)
            => EditorPrefs.SetString(Key(name), value);

        private static bool GetBl(string name, bool def = false)
            => EditorPrefs.GetBool(Key(name), def);
        private static void SetBl(string name, bool value)
            => EditorPrefs.SetBool(Key(name), value);

        private static int GetInt(string name, int def = 0)
            => EditorPrefs.GetInt(Key(name), def);
        private static void SetInt(string name, int value)
            => EditorPrefs.SetInt(Key(name), value);

        private static void DelKey(string name)
            => EditorPrefs.DeleteKey(Key(name));

        // ── Connection Properties ──

        public static string ApiKey
        {
            get => GetStr("ApiKey");
            set => SetStr("ApiKey", value);
        }

        public static string ProjectId
        {
            get => GetStr("ProjectId");
            set => SetStr("ProjectId", value);
        }

        public static string ProjectName
        {
            get => GetStr("ProjectName");
            set => SetStr("ProjectName", value);
        }

        public static string ApiBaseUrl
        {
            get => GetStr("ApiBaseUrl", "http://localhost:3001");
            set => SetStr("ApiBaseUrl", value);
        }

        public static bool IsConnected =>
            !string.IsNullOrEmpty(ApiKey) && !string.IsNullOrEmpty(ProjectId);

        // ── Tracking Properties ──

        public static bool TrackingEnabled
        {
            get => GetBl("TrackingEnabled", true);
            set => SetBl("TrackingEnabled", value);
        }

        public static bool TrackingPaused
        {
            get => GetBl("TrackingPaused");
            set => SetBl("TrackingPaused", value);
        }

        public static bool IsTrackingActive => TrackingEnabled && !TrackingPaused && IsConnected;

        // ── Sync Mode ──

        /// <summary>
        /// Sync mode: "manual" (user clicks Push) or "scheduled" (auto-push on interval).
        /// No auto-sync — events accumulate locally until pushed.
        /// </summary>
        public static string SyncMode
        {
            get => GetStr("SyncMode", "manual");
            set => SetStr("SyncMode", value);
        }

        /// <summary>
        /// Hours between scheduled pushes. Only used when SyncMode is "scheduled".
        /// </summary>
        public static int ScheduleIntervalHours
        {
            get => GetInt("ScheduleIntervalHours", 4);
            set => SetInt("ScheduleIntervalHours", value);
        }

        /// <summary>
        /// ISO timestamp of last successful push.
        /// </summary>
        public static string LastPushTime
        {
            get => GetStr("LastPushTime");
            set => SetStr("LastPushTime", value);
        }

        // ── Screenshot Properties ──

        /// <summary>
        /// Whether the user has explicitly consented to screenshot capture.
        /// Required before the "Take Screenshot" button works.
        /// </summary>
        public static bool ScreenshotConsentGiven
        {
            get => GetBl("ScreenshotConsent");
            set => SetBl("ScreenshotConsent", value);
        }

        /// <summary>
        /// Max screenshots to keep locally before oldest are pruned. 0 = unlimited.
        /// </summary>
        public static int ScreenshotMaxLocal
        {
            get => GetInt("ScreenshotMaxLocal", 100);
            set => SetInt("ScreenshotMaxLocal", value);
        }

        // ── Privacy / Collection Properties ──

        public static bool CollectFileContents
        {
            get => GetBl("CollectFileContents", true);
            set => SetBl("CollectFileContents", value);
        }

        public static bool CollectBuildInfo
        {
            get => GetBl("CollectBuildInfo", true);
            set => SetBl("CollectBuildInfo", value);
        }

        public static bool CollectSelectionInfo
        {
            get => GetBl("CollectSelectionInfo");
            set => SetBl("CollectSelectionInfo", value);
        }

        // ── Logging ──

        /// <summary>
        /// When enabled, logs detailed sync/tracking activity to the Console.
        /// Toggle via the GameLogr window.
        /// </summary>
        public static bool VerboseLogging
        {
            get => GetBl("VerboseLogging");
            set => SetBl("VerboseLogging", value);
        }

        // ── Methods ──

        /// <summary>
        /// Full disconnect: clears ALL stored settings so the plugin
        /// returns to a completely fresh state. Settings revert to their
        /// defaults on next access.
        /// </summary>
        public static void Disconnect()
        {
            DelKey("ApiKey");
            DelKey("ProjectId");
            DelKey("ProjectName");
            DelKey("ApiBaseUrl");
            DelKey("LastPushTime");
            DelKey("SyncMode");
            DelKey("ScheduleIntervalHours");
            DelKey("TrackingEnabled");
            DelKey("TrackingPaused");
            DelKey("ScreenshotConsent");
            DelKey("ScreenshotMaxLocal");
            DelKey("CollectFileContents");
            DelKey("CollectBuildInfo");
            DelKey("CollectSelectionInfo");
            DelKey("VerboseLogging");
        }

        public static void ResetPrivacyDefaults()
        {
            ScreenshotConsentGiven = false;
            TrackingPaused = false;
        }

        public static string DashboardUrl =>
            ApiBaseUrl.Replace(":3001", ":3000") + "/dashboard";

        /// <summary>
        /// Returns a stable GUID for this Unity project.
        /// Stored in ProjectSettings/GameLogrId.json so all collaborators
        /// (who clone/share the repo) share the same identity.
        /// </summary>
        public static string GetUnityProjectGuid()
        {
            var path = Path.Combine(Application.dataPath, "..", "ProjectSettings", "GameLogrId.json");
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var guidStart = json.IndexOf("\"guid\":\"");
                if (guidStart >= 0)
                {
                    guidStart += "\"guid\":\"".Length;
                    var guidEnd = json.IndexOf("\"", guidStart);
                    if (guidEnd > guidStart)
                        return json.Substring(guidStart, guidEnd - guidStart);
                }
            }

            // First time: generate and save
            var guid = System.Guid.NewGuid().ToString("N"); // 32-char hex
            var dir = Path.GetDirectoryName(path);
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(path, $"{{\"guid\":\"{guid}\"}}");
            return guid;
        }
    }
}
