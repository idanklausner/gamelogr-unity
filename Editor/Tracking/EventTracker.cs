using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GameLogr.Editor.Core
{
    public class EventTracker
    {
        private static EventTracker _instance;
        public static EventTracker Instance => _instance ??= new EventTracker();

        private readonly LocalEventStore _store = new LocalEventStore();
        private bool _isTracking;
        private string _sessionId;

        public bool IsTracking => _isTracking;
        public int PendingEventCount => _store.GetPendingCount();

        public void StartTracking()
        {
            if (_isTracking) return;
            _isTracking = true;
            _sessionId = Guid.NewGuid().ToString("N").Substring(0, 16);

            // Register Unity callbacks
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.hierarchyChanged += OnHierarchyChanged;

            Debug.Log($"[GameLogr] Tracking started (session: {_sessionId})");
        }

        public void StopTracking()
        {
            if (!_isTracking) return;
            _isTracking = false;

            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;

            Debug.Log("[GameLogr] Tracking stopped.");
        }

        public void RecordEvent(string type, string filePath = null, Dictionary<string, object> payload = null)
        {
            // Use PluginConfig.IsTrackingActive (EditorPrefs-backed) instead of
            // the in-memory _isTracking flag. During domain reload, AssetPostprocessor
            // callbacks fire BEFORE [InitializeOnLoad] runs StartTracking(), so
            // _isTracking would be false and events would be silently dropped.
            if (!PluginConfig.IsTrackingActive) return;

            // Ensure we have a session ID even if StartTracking() hasn't run yet
            if (string.IsNullOrEmpty(_sessionId))
            {
                _sessionId = Guid.NewGuid().ToString("N").Substring(0, 16);
            }

            var eventPayload = payload ?? new Dictionary<string, object>();
            var evt = new TrackedEvent
            {
                ClientId = Guid.NewGuid().ToString("N").Substring(0, 16),
                Type = type,
                Timestamp = DateTime.UtcNow.ToString("o"),
                FilePath = filePath,
                Payload = eventPayload,
                PayloadJson = PayloadSerializer.Serialize(eventPayload),
                SessionId = _sessionId
            };

            _store.Add(evt);

            if (PluginConfig.VerboseLogging)
            {
                Debug.Log($"[GameLogr] Event recorded: {type}{(filePath != null ? $" — {filePath}" : "")}");
            }
        }

        public void RecordNote(string note)
        {
            RecordEvent("user_note_added", null, new Dictionary<string, object>
            {
                { "note", note }
            });
        }

        public void MarkMoment(string label = null)
        {
            RecordEvent("moment_marked", null, new Dictionary<string, object>
            {
                { "label", label ?? "Marked moment" }
            });
        }

        public List<TrackedEvent> DrainPendingEvents(int maxCount = 100)
        {
            return _store.DrainBatch(maxCount);
        }

        public List<TrackedEvent> PeekPendingEvents()
        {
            return _store.PeekPending();
        }

        public void ConfirmSynced(List<string> clientIds)
        {
            _store.MarkSynced(clientIds);
        }

        public void FlushStore()
        {
            _store.Flush();
        }

        /// <summary>
        /// Delete all local events from memory and disk. Used during full disconnect/reset.
        /// </summary>
        public void DeleteLocalStore()
        {
            StopTracking();
            _store.DeleteAll();
        }

        private void OnPlayModeChanged(PlayModeStateChange state)
        {
            switch (state)
            {
                case PlayModeStateChange.EnteredPlayMode:
                    RecordEvent("play_mode_started");
                    break;
                case PlayModeStateChange.ExitingPlayMode:
                    RecordEvent("play_mode_ended");
                    break;
            }
        }

        private void OnHierarchyChanged()
        {
            // Lightweight signal that something changed in the scene hierarchy
            // Actual file tracking is handled by FileChangeTracker (AssetPostprocessor)
        }
    }

    [Serializable]
    public class TrackedEvent
    {
        public string ClientId;
        public string Type;
        public string Timestamp;
        public string FilePath;
        [NonSerialized]
        public Dictionary<string, object> Payload;  // In-memory only
        public string PayloadJson;                   // Survives JsonUtility round-trip
        public string SessionId;
    }

    /// <summary>
    /// Manual Dictionary→JSON serializer/deserializer for payload data.
    /// Unity's JsonUtility cannot handle Dictionary&lt;string, object&gt;.
    /// All payload values are strings, numbers, or booleans — no nested objects.
    /// </summary>
    public static class PayloadSerializer
    {
        public static string Serialize(Dictionary<string, object> dict)
        {
            if (dict == null || dict.Count == 0) return "{}";

            var sb = new System.Text.StringBuilder(256);
            sb.Append("{");
            int i = 0;
            foreach (var kv in dict)
            {
                if (i > 0) sb.Append(",");
                sb.Append("\"").Append(EscapeJson(kv.Key)).Append("\":");
                if (kv.Value is string s)
                    sb.Append("\"").Append(EscapeJson(s)).Append("\"");
                else if (kv.Value is bool b)
                    sb.Append(b ? "true" : "false");
                else if (kv.Value == null)
                    sb.Append("null");
                else
                    sb.Append(kv.Value.ToString());
                i++;
            }
            sb.Append("}");
            return sb.ToString();
        }

        public static Dictionary<string, object> Deserialize(string json)
        {
            var dict = new Dictionary<string, object>();
            if (string.IsNullOrEmpty(json) || json == "{}") return dict;

            // Simple top-level key-value parser (no nested objects)
            int pos = json.IndexOf('{') + 1;
            int end = json.LastIndexOf('}');
            if (pos <= 0 || end < pos) return dict;

            while (pos < end)
            {
                // Skip whitespace and commas
                while (pos < end && (json[pos] == ' ' || json[pos] == ',' || json[pos] == '\n' || json[pos] == '\r' || json[pos] == '\t'))
                    pos++;
                if (pos >= end) break;

                // Parse key (must be quoted)
                if (json[pos] != '"') break;
                string key = ParseString(json, ref pos);

                // Skip colon
                while (pos < end && json[pos] != ':') pos++;
                pos++; // skip ':'
                while (pos < end && json[pos] == ' ') pos++;

                if (pos >= end) break;

                // Parse value
                if (json[pos] == '"')
                {
                    dict[key] = ParseString(json, ref pos);
                }
                else if (json[pos] == 't' || json[pos] == 'f')
                {
                    if (json.Substring(pos, 4) == "true") { dict[key] = true; pos += 4; }
                    else if (json.Substring(pos, 5) == "false") { dict[key] = false; pos += 5; }
                }
                else if (json[pos] == 'n')
                {
                    dict[key] = null;
                    pos += 4;
                }
                else
                {
                    // Number
                    int numStart = pos;
                    while (pos < end && json[pos] != ',' && json[pos] != '}' && json[pos] != ' ')
                        pos++;
                    string numStr = json.Substring(numStart, pos - numStart);
                    if (int.TryParse(numStr, out int intVal))
                        dict[key] = intVal;
                    else if (double.TryParse(numStr, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double dblVal))
                        dict[key] = dblVal;
                    else
                        dict[key] = numStr;
                }
            }

            return dict;
        }

        private static string ParseString(string json, ref int pos)
        {
            pos++; // skip opening quote
            var sb = new System.Text.StringBuilder();
            while (pos < json.Length)
            {
                char c = json[pos];
                if (c == '\\' && pos + 1 < json.Length)
                {
                    char next = json[pos + 1];
                    if (next == '"') { sb.Append('"'); pos += 2; }
                    else if (next == '\\') { sb.Append('\\'); pos += 2; }
                    else if (next == 'n') { sb.Append('\n'); pos += 2; }
                    else if (next == 'r') { sb.Append('\r'); pos += 2; }
                    else if (next == 't') { sb.Append('\t'); pos += 2; }
                    else { sb.Append(next); pos += 2; }
                }
                else if (c == '"')
                {
                    pos++; // skip closing quote
                    return sb.ToString();
                }
                else
                {
                    sb.Append(c);
                    pos++;
                }
            }
            return sb.ToString();
        }

        private static string EscapeJson(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"")
                    .Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
        }
    }
}
