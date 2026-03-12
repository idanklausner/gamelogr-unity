using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GameLogr.Editor.Core
{
    /// <summary>
    /// Manual-only screenshot capture. User clicks "Take Screenshot" in the plugin
    /// window during Play Mode. The screenshot is captured, uploaded to the server,
    /// and then a screenshot_captured event is recorded with the server-side
    /// screenshot ID — guaranteeing the event and screenshot are always linked.
    /// </summary>
    public class ScreenshotManager
    {
        private static ScreenshotManager _instance;
        public static ScreenshotManager Instance => _instance ??= new ScreenshotManager();

        private readonly List<PendingCapture> _awaitingFile = new List<PendingCapture>();

        private struct PendingCapture
        {
            public string Filename;
            public string FullPath;
            public DateTime CaptureTime;
            public int FramesWaited;
        }

        public static string ScreenshotDirectory =>
            Path.Combine(Application.temporaryCachePath, "GameLogr", "Screenshots");

        /// <summary>
        /// Take a manual screenshot. Captures the Game View, uploads to server,
        /// then records the event with the server screenshot ID.
        /// </summary>
        public void CaptureManual()
        {
            if (!PluginConfig.ScreenshotConsentGiven)
            {
                Debug.LogWarning("[GameLogr] Screenshot consent not given.");
                return;
            }

            if (!EditorApplication.isPlaying)
            {
                Debug.LogWarning("[GameLogr] Screenshots can only be taken during Play Mode.");
                return;
            }

            try
            {
                var dir = ScreenshotDirectory;
                Directory.CreateDirectory(dir);
                PruneOldScreenshots(dir);

                var timestamp = DateTime.UtcNow;
                var filename = $"gamelogr_{timestamp:yyyyMMdd_HHmmss}_manual.png";
                var fullPath = Path.Combine(dir, filename);

                ScreenCapture.CaptureScreenshot(fullPath);

                // Queue for upload — file won't exist yet (written at end of frame)
                _awaitingFile.Add(new PendingCapture
                {
                    Filename = filename,
                    FullPath = fullPath,
                    CaptureTime = timestamp,
                    FramesWaited = 0,
                });

                EditorApplication.update -= OnUpdate;
                EditorApplication.update += OnUpdate;

                Debug.Log($"[GameLogr] Screenshot captured: {filename} — uploading...");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameLogr] Screenshot failed: {ex.Message}");
            }
        }

        private void OnUpdate()
        {
            if (_awaitingFile.Count == 0)
            {
                EditorApplication.update -= OnUpdate;
                return;
            }

            for (int i = _awaitingFile.Count - 1; i >= 0; i--)
            {
                var pending = _awaitingFile[i];
                pending.FramesWaited++;
                _awaitingFile[i] = pending;

                if (pending.FramesWaited > 300)
                {
                    Debug.LogWarning($"[GameLogr] Screenshot file never appeared: {pending.Filename}");
                    _awaitingFile.RemoveAt(i);
                    continue;
                }

                if (!File.Exists(pending.FullPath)) continue;

                try
                {
                    var bytes = File.ReadAllBytes(pending.FullPath);
                    if (bytes.Length < 100) continue; // File still being written

                    _awaitingFile.RemoveAt(i);
                    UploadAndRecordEvent(pending.Filename, pending.CaptureTime, bytes);
                }
                catch (IOException)
                {
                    // File still locked by Unity — try next frame
                }
            }
        }

        /// <summary>
        /// Uploads screenshot to server, then records the event with the
        /// server-returned screenshot ID. This ensures the event always
        /// references a real, accessible screenshot.
        /// </summary>
        private async void UploadAndRecordEvent(string filename, DateTime captureTime, byte[] bytes)
        {
            try
            {
                if (!PluginConfig.IsConnected)
                {
                    Debug.LogWarning("[GameLogr] Not connected — screenshot saved locally only.");
                    return;
                }

                var base64 = Convert.ToBase64String(bytes);

                var tex = new Texture2D(2, 2);
                tex.LoadImage(bytes);
                var width = tex.width;
                var height = tex.height;
                UnityEngine.Object.DestroyImmediate(tex);

                var client = new ApiClient();
                var result = await client.UploadScreenshot(
                    filename, "manual", captureTime.ToString("o"),
                    width, height, base64);

                if (result != null)
                {
                    Debug.Log($"[GameLogr] Screenshot uploaded: {filename} (id: {result.id})");

                    // Record event AFTER upload, with the server screenshot ID
                    if (PluginConfig.IsTrackingActive)
                    {
                        EventTracker.Instance.RecordEvent("screenshot_captured", null,
                            new Dictionary<string, object>
                            {
                                { "mode", "manual" },
                                { "filename", filename },
                                { "screenshotId", result.id },
                                { "storageKey", result.storageKey },
                            });
                    }
                }
                else
                {
                    Debug.LogWarning($"[GameLogr] Screenshot upload failed: {filename}");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameLogr] Screenshot upload error: {ex.Message}");
            }
        }

        private void PruneOldScreenshots(string dir)
        {
            var max = PluginConfig.ScreenshotMaxLocal;
            if (max <= 0) return;

            try
            {
                var files = new DirectoryInfo(dir)
                    .GetFiles("gamelogr_*.png")
                    .OrderByDescending(f => f.CreationTimeUtc)
                    .ToArray();

                for (int i = max; i < files.Length; i++)
                    files[i].Delete();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameLogr] Screenshot pruning failed: {ex.Message}");
            }
        }

        public int GetLocalScreenshotCount()
        {
            try
            {
                var dir = ScreenshotDirectory;
                if (!Directory.Exists(dir)) return 0;
                return Directory.GetFiles(dir, "gamelogr_*.png").Length;
            }
            catch { return 0; }
        }

        public void DeleteAllLocalScreenshots()
        {
            try
            {
                var dir = ScreenshotDirectory;
                if (Directory.Exists(dir))
                {
                    foreach (var file in Directory.GetFiles(dir, "gamelogr_*.png"))
                        File.Delete(file);
                    Debug.Log("[GameLogr] All local screenshots deleted.");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameLogr] Failed to delete screenshots: {ex.Message}");
            }
        }
    }
}
