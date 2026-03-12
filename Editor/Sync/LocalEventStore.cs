using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace GameLogr.Editor.Core
{
    /// <summary>
    /// Durable event store that persists to disk in Library/GameLogr/events.json.
    /// Survives domain reloads, editor restarts, and crashes.
    /// </summary>
    public class LocalEventStore
    {
        private readonly List<TrackedEvent> _pending = new List<TrackedEvent>();
        private readonly HashSet<string> _syncedIds = new HashSet<string>();
        private readonly object _lock = new object();

        private static string StorageDir =>
            Path.Combine(Application.dataPath, "..", "Library", "GameLogr");

        private static string StoragePath =>
            Path.Combine(StorageDir, "events.json");

        public LocalEventStore()
        {
            LoadFromDisk();
        }

        public void Add(TrackedEvent evt)
        {
            lock (_lock)
            {
                _pending.Add(evt);
                FlushToDisk();
            }
        }

        public int GetPendingCount()
        {
            lock (_lock)
            {
                return _pending.Count(e => !_syncedIds.Contains(e.ClientId));
            }
        }

        public List<TrackedEvent> DrainBatch(int maxCount)
        {
            lock (_lock)
            {
                var batch = _pending
                    .Where(e => !_syncedIds.Contains(e.ClientId))
                    .Take(maxCount)
                    .ToList();
                return batch;
            }
        }

        public List<TrackedEvent> PeekPending()
        {
            lock (_lock)
            {
                return _pending
                    .Where(e => !_syncedIds.Contains(e.ClientId))
                    .ToList();
            }
        }

        public void MarkSynced(List<string> clientIds)
        {
            lock (_lock)
            {
                foreach (var id in clientIds)
                {
                    _syncedIds.Add(id);
                }

                // Prune synced events to prevent memory growth
                if (_syncedIds.Count > 1000)
                {
                    _pending.RemoveAll(e => _syncedIds.Contains(e.ClientId));
                    _syncedIds.Clear();
                }

                FlushToDisk();
            }
        }

        /// <summary>
        /// Force flush to disk. Call on editor quit or before risky operations.
        /// </summary>
        public void Flush()
        {
            lock (_lock)
            {
                FlushToDisk();
            }
        }

        /// <summary>
        /// Delete all events from memory and disk. Used during full disconnect/reset.
        /// </summary>
        public void DeleteAll()
        {
            lock (_lock)
            {
                _pending.Clear();
                _syncedIds.Clear();

                try
                {
                    if (File.Exists(StoragePath))
                        File.Delete(StoragePath);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[GameLogr] Failed to delete events file: {ex.Message}");
                }
            }
        }

        private void FlushToDisk()
        {
            try
            {
                if (!Directory.Exists(StorageDir))
                    Directory.CreateDirectory(StorageDir);

                // Only persist unsent events
                var unsent = _pending
                    .Where(e => !_syncedIds.Contains(e.ClientId))
                    .ToList();

                var wrapper = new EventStoreData { events = unsent };
                var json = JsonUtility.ToJson(wrapper, false);

                // Atomic write: write to temp file, then move
                var tmpPath = StoragePath + ".tmp";
                File.WriteAllText(tmpPath, json);

                if (File.Exists(StoragePath))
                    File.Delete(StoragePath);

                File.Move(tmpPath, StoragePath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameLogr] Failed to persist events to disk: {ex.Message}");
            }
        }

        private void LoadFromDisk()
        {
            try
            {
                if (!File.Exists(StoragePath)) return;

                var json = File.ReadAllText(StoragePath);
                if (string.IsNullOrEmpty(json)) return;

                var data = JsonUtility.FromJson<EventStoreData>(json);
                if (data?.events == null) return;

                // Reconstruct in-memory Payload from persisted PayloadJson
                foreach (var evt in data.events)
                {
                    if (evt.Payload == null && !string.IsNullOrEmpty(evt.PayloadJson))
                        evt.Payload = PayloadSerializer.Deserialize(evt.PayloadJson);
                    else if (evt.Payload == null)
                        evt.Payload = new Dictionary<string, object>();
                }

                _pending.AddRange(data.events);

                if (data.events.Count > 0)
                {
                    Debug.Log($"[GameLogr] Recovered {data.events.Count} pending events from disk.");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameLogr] Failed to load events from disk: {ex.Message}");
            }
        }

        [Serializable]
        private class EventStoreData
        {
            public List<TrackedEvent> events = new List<TrackedEvent>();
        }
    }
}
