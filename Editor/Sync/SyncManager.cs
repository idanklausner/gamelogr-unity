using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace GameLogr.Editor.Core
{
    public class SyncManager
    {
        private static SyncManager _instance;
        public static SyncManager Instance => _instance ??= new SyncManager();

        private readonly ApiClient _client = new ApiClient();
        private bool _isRunning;
        private bool _isPushing;
        private double _nextScheduledPush;

        private const int ChunkSize = 450;
        private const int MaxDrainSize = 5000;
        private static readonly int[] RetryDelaysMs = { 1000, 3000, 10000 };

        public bool IsPushing => _isPushing;

        public void StartSync()
        {
            if (_isRunning) return;
            _isRunning = true;

            // Only register update loop for scheduled mode
            if (PluginConfig.SyncMode == "scheduled")
            {
                _nextScheduledPush = EditorApplication.timeSinceStartup +
                    PluginConfig.ScheduleIntervalHours * 3600;
                EditorApplication.update += OnEditorUpdate;
            }

            Debug.Log($"[GameLogr] Sync ready (mode: {PluginConfig.SyncMode}).");
        }

        public void StopSync()
        {
            if (!_isRunning) return;
            _isRunning = false;
            EditorApplication.update -= OnEditorUpdate;
            Debug.Log("[GameLogr] Sync stopped.");
        }

        /// <summary>
        /// Called when sync mode changes at runtime. Re-registers/unregisters
        /// the editor update callback as needed.
        /// </summary>
        public void OnSyncModeChanged()
        {
            EditorApplication.update -= OnEditorUpdate;

            if (_isRunning && PluginConfig.SyncMode == "scheduled")
            {
                _nextScheduledPush = EditorApplication.timeSinceStartup +
                    PluginConfig.ScheduleIntervalHours * 3600;
                EditorApplication.update += OnEditorUpdate;
            }
        }

        private void OnEditorUpdate()
        {
            if (PluginConfig.SyncMode != "scheduled") return;
            if (EditorApplication.timeSinceStartup < _nextScheduledPush) return;

            _nextScheduledPush = EditorApplication.timeSinceStartup +
                PluginConfig.ScheduleIntervalHours * 3600;

            _ = PushNow();
        }

        /// <summary>
        /// Compact pending events, chunk into batches of 450, and push to dashboard
        /// with retry logic. Called manually by the user or by the schedule timer.
        /// </summary>
        public async Task<PushResult> PushNow()
        {
            if (_isPushing)
            {
                Debug.Log("[GameLogr] Push already in progress.");
                return new PushResult { Success = false, Message = "Push already in progress" };
            }

            var tracker = EventTracker.Instance;
            var allEvents = tracker.DrainPendingEvents(MaxDrainSize);

            if (allEvents.Count == 0)
            {
                Debug.Log("[GameLogr] Nothing to push.");
                return new PushResult { Success = true, EventCount = 0, Message = "No pending events" };
            }

            _isPushing = true;

            try
            {
                // Compact: collapse same-file events
                var compacted = CompactEvents(allEvents);

                Debug.Log($"[GameLogr] Pushing {compacted.Count} event{(compacted.Count != 1 ? "s" : "")}" +
                    (compacted.Count != allEvents.Count ? $" (compacted from {allEvents.Count})" : "") +
                    "...");

                var sessionId = allEvents[0]?.SessionId ?? "unknown";

                // Generate a unique pushId to aggregate chunked syncs server-side
                var pushId = Guid.NewGuid().ToString("N").Substring(0, 16);

                // Chunk into batches under server's 500-event cap
                var chunks = ChunkList(compacted, ChunkSize);
                int totalAccepted = 0;
                int totalSent = 0;
                var allAcceptedClientIds = new List<string>();

                for (int c = 0; c < chunks.Count; c++)
                {
                    // If we got disconnected mid-push (auth failure from a previous chunk), abort
                    if (!PluginConfig.IsConnected)
                    {
                        return new PushResult { Success = false, Message = "Disconnected due to authentication failure" };
                    }

                    var chunk = chunks[c];

                    if (PluginConfig.VerboseLogging && chunks.Count > 1)
                    {
                        Debug.Log($"[GameLogr] Sending chunk {c + 1}/{chunks.Count} ({chunk.Count} events)...");
                    }

                    var result = await SendWithRetry(chunk, sessionId, pushId, c, chunks.Count);

                    if (result != null && result.accepted != null)
                    {
                        totalAccepted += result.accepted.Length;
                        totalSent += chunk.Count;
                        allAcceptedClientIds.AddRange(result.accepted);
                    }
                    else
                    {
                        // Check if we were disconnected (auth failure triggers full reset)
                        if (!PluginConfig.IsConnected)
                        {
                            return new PushResult { Success = false, Message = "Disconnected due to authentication failure" };
                        }

                        // Chunk failed after all retries — stop sending remaining chunks
                        Debug.LogWarning($"[GameLogr] Chunk {c + 1}/{chunks.Count} failed. Stopping push ({totalSent} events sent so far).");
                        break;
                    }
                }

                // Clear events from local store whenever the server acknowledged them
                // (even if all were duplicates — they're already on the server)
                if (totalSent > 0)
                {
                    var allOriginalClientIds = allEvents
                        .Where(e => e != null && e.ClientId != null)
                        .Select(e => e.ClientId).ToList();
                    tracker.ConfirmSynced(allOriginalClientIds);
                    PluginConfig.LastPushTime = DateTime.UtcNow.ToString("o");
                }

                string msg;
                bool success;
                if (totalAccepted > 0)
                {
                    success = true;
                    msg = $"Synced {totalAccepted} new event{(totalAccepted != 1 ? "s" : "")}";
                }
                else if (totalSent > 0)
                {
                    // Server had them all already — still a success, just nothing new
                    success = true;
                    msg = $"All {compacted.Count} event{(compacted.Count != 1 ? "s" : "")} already synced";
                }
                else
                {
                    success = false;
                    msg = "Could not reach server";
                }

                Debug.Log($"[GameLogr] {msg}");

                return new PushResult
                {
                    Success = success,
                    EventCount = compacted.Count,
                    AcceptedCount = totalAccepted,
                    DuplicateCount = totalSent > 0 ? compacted.Count - totalAccepted : 0,
                    Message = msg
                };
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameLogr] Push failed: {ex.Message}");
                return new PushResult { Success = false, Message = ex.Message };
            }
            finally
            {
                _isPushing = false;
            }
        }

        /// <summary>
        /// Send a batch with up to 3 retry attempts on failure.
        /// Auth failures (401/410) short-circuit immediately and trigger disconnect.
        /// </summary>
        private async Task<ApiClient.SyncResponse> SendWithRetry(
            List<TrackedEvent> events, string sessionId,
            string pushId, int chunkIndex, int totalChunks)
        {
            string json;
            try
            {
                json = _client.BuildBatchJson(events, sessionId, pushId, chunkIndex, totalChunks);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameLogr] Failed to serialize batch: {ex.Message}");
                // Try to serialize events one by one, skipping bad ones
                var safeEvents = new List<TrackedEvent>();
                foreach (var evt in events)
                {
                    try
                    {
                        _client.BuildBatchJson(new List<TrackedEvent> { evt }, sessionId, pushId, chunkIndex, totalChunks);
                        safeEvents.Add(evt);
                    }
                    catch
                    {
                        Debug.LogWarning($"[GameLogr] Skipping unserializable event: {evt.Type} {evt.FilePath}");
                    }
                }

                if (safeEvents.Count == 0) return null;
                json = _client.BuildBatchJson(safeEvents, sessionId, pushId, chunkIndex, totalChunks);
            }

            for (int attempt = 0; attempt <= RetryDelaysMs.Length; attempt++)
            {
                var response = await _client.SyncEventsRaw(json);

                // Auth failure — don't retry, trigger full disconnect
                if (response.IsAuthError || response.IsProjectDeleted)
                {
                    ConnectionManager.OnAuthFailure();
                    return null;
                }

                if (response.Success && response.Data?.accepted != null)
                {
                    if (PluginConfig.VerboseLogging && !string.IsNullOrEmpty(response.Data.syncId))
                        Debug.Log($"[GameLogr] Server sync ID: {response.Data.syncId}");
                    return response.Data;
                }

                if (attempt < RetryDelaysMs.Length)
                {
                    var delay = RetryDelaysMs[attempt];
                    Debug.LogWarning($"[GameLogr] Sync attempt {attempt + 1} failed, retrying in {delay}ms...");
                    await Task.Delay(delay);
                }
            }

            Debug.LogWarning("[GameLogr] All sync retry attempts exhausted.");
            return null;
        }

        /// <summary>
        /// Compact events: collapse multiple modifications to the same file
        /// into a single event with the first timestamp and last content.
        /// </summary>
        private List<TrackedEvent> CompactEvents(List<TrackedEvent> events)
        {
            var result = new List<TrackedEvent>();
            var fileEvents = new Dictionary<string, List<TrackedEvent>>();

            // Separate file-modification events from non-file events
            foreach (var evt in events)
            {
                if (evt == null) continue;

                bool isFileEvent = evt.Type == "file_modified" ||
                                   evt.Type == "file_created" ||
                                   evt.Type == "prefab_changed" ||
                                   evt.Type == "scene_saved";

                if (isFileEvent && !string.IsNullOrEmpty(evt.FilePath))
                {
                    if (!fileEvents.ContainsKey(evt.FilePath))
                        fileEvents[evt.FilePath] = new List<TrackedEvent>();
                    fileEvents[evt.FilePath].Add(evt);
                }
                else
                {
                    // Non-file events pass through as-is
                    result.Add(evt);
                }
            }

            // Compact file events: one event per file
            foreach (var kv in fileEvents)
            {
                var fileEvts = kv.Value;
                if (fileEvts.Count == 1)
                {
                    result.Add(fileEvts[0]);
                    continue;
                }

                // Use the first event as the base (keeps earliest timestamp)
                var first = fileEvts[0];
                var last = fileEvts[fileEvts.Count - 1];

                // Determine the type: if any is file_created, keep that
                var type = fileEvts.Any(e => e.Type == "file_created")
                    ? "file_created"
                    : first.Type;

                // Merge payload: keep first's oldHash/oldContent, last's newContent/newHash
                var mergedPayload = new Dictionary<string, object>();

                // Copy base fields from first (Payload may be null after disk recovery)
                if (first.Payload != null)
                {
                    foreach (var pair in first.Payload)
                        mergedPayload[pair.Key] = pair.Value;
                }

                // Overwrite with last event's content/hash
                if (last.Payload != null)
                {
                    foreach (var pair in last.Payload)
                    {
                        if (pair.Key == "newContent" || pair.Key == "newHash" || pair.Key == "sizeBytes")
                            mergedPayload[pair.Key] = pair.Value;
                    }
                }

                // Record compaction metadata
                mergedPayload["compactedFrom"] = fileEvts.Count;

                var compacted = new TrackedEvent
                {
                    ClientId = first.ClientId,
                    Type = type,
                    Timestamp = first.Timestamp,
                    FilePath = first.FilePath,
                    Payload = mergedPayload,
                    PayloadJson = PayloadSerializer.Serialize(mergedPayload),
                    SessionId = first.SessionId
                };

                result.Add(compacted);

                if (PluginConfig.VerboseLogging)
                {
                    Debug.Log($"[GameLogr] Compacted {fileEvts.Count} events for {kv.Key}");
                }
            }

            return result;
        }

        private static List<List<T>> ChunkList<T>(List<T> source, int chunkSize)
        {
            var chunks = new List<List<T>>();
            for (int i = 0; i < source.Count; i += chunkSize)
            {
                chunks.Add(source.GetRange(i, Math.Min(chunkSize, source.Count - i)));
            }
            return chunks;
        }

        public class PushResult
        {
            public bool Success;
            public int EventCount;
            public int AcceptedCount;
            public int DuplicateCount;
            public string Message;
        }
    }
}
