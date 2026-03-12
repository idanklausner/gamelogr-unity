using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GameLogr.Editor.Core
{
    /// <summary>
    /// Tracks file changes in the Unity project via AssetPostprocessor callbacks.
    /// Captures file content hashes and, for text-based files, sends content snapshots
    /// so the backend can compute semantic diffs.
    /// </summary>
    public class FileChangeTracker : AssetPostprocessor
    {
        private static readonly Dictionary<string, double> LastProcessedTime = new Dictionary<string, double>();
        private static double _lastPruneTime;
        private const double DebounceSeconds = 1.0;

        // Cache previous file content hashes for diff detection
        private static readonly Dictionary<string, string> ContentHashCache = new Dictionary<string, string>();

        // Cache previous file content for diff oldContent (bounded by MaxContentBytes)
        private static readonly Dictionary<string, string> ContentCache = new Dictionary<string, string>();

        // Max file size to include content in payload (50KB)
        private const int MaxContentBytes = 50 * 1024;

        // Text file extensions we capture content for
        private static readonly HashSet<string> TextFileExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cs", ".json", ".asmdef", ".uxml", ".uss", ".txt", ".xml",
            ".yaml", ".yml", ".cfg", ".shader", ".cginc", ".hlsl",
            ".compute", ".raytrace", ".md", ".asmref"
        };

        // Unity YAML file extensions
        private static readonly HashSet<string> UnityYamlExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".unity", ".prefab", ".asset", ".mat", ".controller",
            ".anim", ".overrideController", ".mask", ".lighting"
        };

        /// <summary>
        /// Clear all in-memory caches. Called during full disconnect/reset
        /// to prevent stale data from bleeding across connections.
        /// </summary>
        public static void ClearCaches()
        {
            LastProcessedTime.Clear();
            ContentHashCache.Clear();
            ContentCache.Clear();
        }

        /// <summary>
        /// Scans Assets/ for all tracked file types and populates ContentCache
        /// and ContentHashCache with current file contents/hashes. This ensures
        /// the first edit of an existing file produces a proper diff (oldContent)
        /// instead of treating it as a new file.
        /// Called once during plugin initialization.
        /// </summary>
        public static void PopulateBaselineCache()
        {
            if (!PluginConfig.CollectFileContents) return;
            if (ContentCache.Count > 0) return; // Already populated (domain reload)

            var assetsPath = Application.dataPath;
            var allExtensions = new HashSet<string>(TextFileExtensions, StringComparer.OrdinalIgnoreCase);
            foreach (var ext in UnityYamlExtensions) allExtensions.Add(ext);

            foreach (var ext in allExtensions)
            {
                string[] files;
                try { files = Directory.GetFiles(assetsPath, "*" + ext, SearchOption.AllDirectories); }
                catch { continue; }

                foreach (var fullPath in files)
                {
                    try
                    {
                        var fileInfo = new FileInfo(fullPath);
                        if (fileInfo.Length > MaxContentBytes) continue;

                        var relativePath = "Assets" + fullPath.Substring(assetsPath.Length).Replace('\\', '/');
                        if (ContentCache.ContainsKey(relativePath)) continue;

                        ContentCache[relativePath] = File.ReadAllText(fullPath, Encoding.UTF8);
                        ContentHashCache[relativePath] = ComputeFileHash(fullPath);
                    }
                    catch { /* skip locked/inaccessible files */ }
                }
            }
        }

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            if (!PluginConfig.IsConnected || !PluginConfig.TrackingEnabled) return;

            // After domain reload, caches are empty. Populate baseline so we can
            // detect that reimported files haven't actually changed (prevents duplicates).
            if (ContentHashCache.Count == 0)
            {
                PopulateBaselineCache();
            }

            // Prune stale debounce entries periodically
            var now = EditorApplication.timeSinceStartup;
            if (now - _lastPruneTime > 30.0)
            {
                _lastPruneTime = now;
                var stale = new List<string>();
                foreach (var kv in LastProcessedTime)
                    if (now - kv.Value > 10.0) stale.Add(kv.Key);
                foreach (var key in stale)
                    LastProcessedTime.Remove(key);
            }

            var tracker = EventTracker.Instance;

            foreach (var path in importedAssets)
            {
                if (ShouldIgnore(path)) continue;
                if (LastProcessedTime.TryGetValue(path, out var lastTime) && (now - lastTime) < DebounceSeconds)
                    continue;

                // Skip if file hash unchanged (handles post-domain-reload reimport duplicates)
                if (ContentHashCache.TryGetValue(path, out var cachedHash))
                {
                    try
                    {
                        var fullPath = Path.GetFullPath(path);
                        if (File.Exists(fullPath))
                        {
                            var currentHash = ComputeFileHash(fullPath);
                            if (cachedHash == currentHash) continue;
                        }
                    }
                    catch { /* fall through to normal processing */ }
                }

                LastProcessedTime[path] = now;

                var type = IsNewAsset(path) ? "file_created" : "file_modified";
                if (path.EndsWith(".prefab"))
                    type = "prefab_changed";
                else if (path.EndsWith(".unity"))
                    type = "scene_saved";

                var payload = BuildDiffPayload(path, type == "file_created");
                tracker.RecordEvent(type, path, payload);
            }

            // Clean up caches for deleted assets (but don't record events)
            foreach (var path in deletedAssets)
            {
                ContentHashCache.Remove(path);
                ContentCache.Remove(path);
            }

            for (int i = 0; i < movedAssets.Length; i++)
            {
                if (ShouldIgnore(movedAssets[i])) continue;
                tracker.RecordEvent("file_modified", movedAssets[i], new Dictionary<string, object>
                {
                    { "movedFrom", movedFromAssetPaths[i] },
                    { "action", "moved" }
                });
            }
        }

        /// <summary>
        /// Builds a payload dictionary with file content/hash info for diff analysis.
        /// For text files within size limits, includes the actual content.
        /// For all files, includes a SHA-256 hash.
        /// </summary>
        private static Dictionary<string, object> BuildDiffPayload(string path, bool isNew)
        {
            var payload = new Dictionary<string, object>
            {
                { "assetType", Path.GetExtension(path) }
            };

            var ext = Path.GetExtension(path);
            var isTextFile = TextFileExtensions.Contains(ext) || UnityYamlExtensions.Contains(ext);

            try
            {
                var fullPath = Path.GetFullPath(path);
                if (!File.Exists(fullPath)) return payload;

                var fileInfo = new FileInfo(fullPath);
                payload["sizeBytes"] = fileInfo.Length;

                // Compute content hash
                var newHash = ComputeFileHash(fullPath);
                payload["newHash"] = newHash;

                // Check if content actually changed
                if (!isNew && ContentHashCache.TryGetValue(path, out var oldHash))
                {
                    payload["oldHash"] = oldHash;

                    if (oldHash == newHash)
                    {
                        // Hash unchanged, skip content
                        ContentHashCache[path] = newHash;
                        return payload;
                    }
                }

                // Update hash cache
                ContentHashCache[path] = newHash;

                // Include file content for text files within size limits
                // Respects the CollectFileContents privacy setting
                if (isTextFile && fileInfo.Length <= MaxContentBytes && PluginConfig.CollectFileContents)
                {
                    var content = File.ReadAllText(fullPath, Encoding.UTF8);
                    payload["newContent"] = content;

                    // Provide previous content for diff computation
                    if (!isNew && ContentCache.TryGetValue(path, out var oldContent))
                    {
                        payload["oldContent"] = oldContent;
                    }

                    // Update content cache for next change
                    ContentCache[path] = content;

                    if (UnityYamlExtensions.Contains(ext))
                    {
                        payload["analyzerHint"] = "unity_yaml";
                    }
                    else if (ext.Equals(".cs", StringComparison.OrdinalIgnoreCase))
                    {
                        payload["analyzerHint"] = "csharp";
                    }
                    else
                    {
                        payload["analyzerHint"] = "text";
                    }
                }
            }
            catch (Exception ex)
            {
                // Don't block tracking on diff errors
                Debug.LogWarning($"[GameLogr] Failed to read file for diff: {path} - {ex.Message}");
            }

            return payload;
        }

        private static string ComputeFileHash(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(filePath))
            {
                var hash = sha.ComputeHash(stream);
                var sb = new StringBuilder(64);
                foreach (var b in hash)
                    sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        private static bool ShouldIgnore(string path)
        {
            // Skip .meta files — they're tracked with their parent asset
            if (path.EndsWith(".meta")) return true;

            // Skip common generated/temp directories
            if (path.StartsWith("Library/") ||
                path.StartsWith("Temp/") ||
                path.StartsWith("Logs/") ||
                path.StartsWith("obj/"))
                return true;

            return false;
        }

        private static bool IsNewAsset(string path)
        {
            // Heuristic: if the .meta file was also just created, this is a new asset
            return !File.Exists(path + ".meta") ||
                   (File.GetCreationTimeUtc(path) -
                    DateTime.UtcNow).TotalSeconds > -5;
        }
    }
}
