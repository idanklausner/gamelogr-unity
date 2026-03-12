using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace GameLogr.Editor.Core
{
    public class ApiClient
    {
        private string BaseUrl => PluginConfig.ApiBaseUrl;
        private string ApiKey => PluginConfig.ApiKey;

        public async Task<ExchangeResult> ExchangeLinkCode(string code)
        {
            var unityId = PluginConfig.GetUnityProjectGuid();
            var body = $"{{\"code\":\"{EscapeJson(code)}\",\"unityProjectId\":\"{EscapeJson(unityId)}\"}}";

            var request = new UnityWebRequest($"{BaseUrl}/api/connect/exchange", "POST");
            var bodyRaw = Encoding.UTF8.GetBytes(body);
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("x-plugin-version", PluginVersion.Current);

            await SendRequest(request);

            if (request.responseCode == 409)
            {
                var errorText = request.downloadHandler?.text ?? "Unity project mismatch";
                throw new Exception($"Unity project mismatch: {errorText}");
            }

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"[GameLogr] Exchange error: {request.error} - {request.downloadHandler?.text}");
                return null;
            }

            return JsonUtility.FromJson<ExchangeResult>(request.downloadHandler.text);
        }

        public async Task<ApiResponse<SyncResponse>> SyncEvents(List<TrackedEvent> events, string sessionId)
        {
            var json = BuildBatchJson(events, sessionId);
            return await SyncEventsRaw(json);
        }

        public async Task<ApiResponse<SyncResponse>> SyncEventsRaw(string json)
        {
            try
            {
                var request = new UnityWebRequest($"{BaseUrl}/api/sync/events", "POST");
                var bodyRaw = Encoding.UTF8.GetBytes(json);
                request.uploadHandler = new UploadHandlerRaw(bodyRaw);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("x-plugin-version", PluginVersion.Current);

                if (!string.IsNullOrEmpty(ApiKey))
                {
                    request.SetRequestHeader("Authorization", $"Bearer {ApiKey}");
                }

                await SendRequest(request);

                var response = new ApiResponse<SyncResponse>
                {
                    StatusCode = (int)request.responseCode
                };

                if (request.result == UnityWebRequest.Result.Success)
                {
                    response.Success = true;
                    response.Data = JsonUtility.FromJson<SyncResponse>(request.downloadHandler.text);
                }
                else
                {
                    response.Success = false;
                    response.Error = request.downloadHandler?.text ?? request.error;
                }

                return response;
            }
            catch (Exception ex)
            {
                return new ApiResponse<SyncResponse>
                {
                    Success = false,
                    StatusCode = 0,
                    Error = ex.Message
                };
            }
        }

        public async Task<ApiResponse<HeartbeatResponse>> Heartbeat()
        {
            try
            {
                var request = UnityWebRequest.Get($"{BaseUrl}/api/sync/heartbeat");
                request.SetRequestHeader("Authorization", $"Bearer {ApiKey}");
                request.SetRequestHeader("x-plugin-version", PluginVersion.Current);
                await SendRequest(request);

                var response = new ApiResponse<HeartbeatResponse>
                {
                    StatusCode = (int)request.responseCode
                };

                if (request.result == UnityWebRequest.Result.Success)
                {
                    response.Success = true;
                    response.Data = JsonUtility.FromJson<HeartbeatResponse>(request.downloadHandler.text);
                }
                else
                {
                    response.Success = false;
                    response.Error = request.downloadHandler?.text ?? request.error;
                }

                return response;
            }
            catch (Exception ex)
            {
                return new ApiResponse<HeartbeatResponse>
                {
                    Success = false,
                    StatusCode = 0,
                    Error = ex.Message
                };
            }
        }

        public async Task<ScreenshotUploadResponse> UploadScreenshot(
            string filename, string captureMode, string captureTime,
            int width, int height, string imageBase64)
        {
            var sb = new StringBuilder(imageBase64.Length + 512);
            sb.Append("{");
            sb.Append("\"filename\":\"").Append(EscapeJson(filename)).Append("\",");
            sb.Append("\"captureMode\":\"").Append(EscapeJson(captureMode)).Append("\",");
            sb.Append("\"captureTime\":\"").Append(EscapeJson(captureTime)).Append("\",");
            sb.Append("\"width\":").Append(width).Append(",");
            sb.Append("\"height\":").Append(height).Append(",");
            sb.Append("\"imageBase64\":\"").Append(imageBase64).Append("\"");
            sb.Append("}");

            var result = await PostJson($"{BaseUrl}/api/sync/screenshots", sb.ToString());
            if (result == null) return null;
            return JsonUtility.FromJson<ScreenshotUploadResponse>(result);
        }

        public string BuildBatchJson(List<TrackedEvent> events, string sessionId,
            string pushId = null, int chunkIndex = 0, int totalChunks = 1)
        {
            var sb = new StringBuilder(4096);
            sb.Append("{\"projectId\":\"").Append(EscapeJson(PluginConfig.ProjectId)).Append("\",");
            sb.Append("\"sessionId\":\"").Append(EscapeJson(sessionId)).Append("\",");
            sb.Append("\"clientTimestamp\":\"").Append(DateTime.UtcNow.ToString("o")).Append("\",");

            // Push aggregation metadata
            if (!string.IsNullOrEmpty(pushId))
            {
                sb.Append("\"pushId\":\"").Append(EscapeJson(pushId)).Append("\",");
                sb.Append("\"chunkIndex\":").Append(chunkIndex).Append(",");
                sb.Append("\"totalChunks\":").Append(totalChunks).Append(",");
            }

            sb.Append("\"events\":[");

            for (int i = 0; i < events.Count; i++)
            {
                if (i > 0) sb.Append(",");
                var e = events[i];
                if (e == null) continue;
                sb.Append("{\"clientId\":\"").Append(EscapeJson(e.ClientId ?? Guid.NewGuid().ToString())).Append("\",");
                sb.Append("\"type\":\"").Append(EscapeJson(e.Type ?? "unknown")).Append("\",");
                sb.Append("\"timestamp\":\"").Append(EscapeJson(e.Timestamp ?? DateTime.UtcNow.ToString("o"))).Append("\"");

                if (!string.IsNullOrEmpty(e.FilePath))
                {
                    sb.Append(",\"filePath\":\"").Append(EscapeJson(e.FilePath)).Append("\"");
                }

                // Use PayloadJson if available (survives disk round-trip), fall back to Dictionary
                if (!string.IsNullOrEmpty(e.PayloadJson) && e.PayloadJson != "{}")
                {
                    sb.Append(",\"payload\":").Append(e.PayloadJson);
                }
                else
                {
                    sb.Append(",\"payload\":{");
                    if (e.Payload != null && e.Payload.Count > 0)
                    {
                        int j = 0;
                        foreach (var kv in e.Payload)
                        {
                            if (j > 0) sb.Append(",");
                            sb.Append("\"").Append(EscapeJson(kv.Key)).Append("\":");
                            if (kv.Value is string s)
                                sb.Append("\"").Append(EscapeJson(s)).Append("\"");
                            else if (kv.Value is bool b)
                                sb.Append(b ? "true" : "false");
                            else
                                sb.Append(kv.Value?.ToString() ?? "null");
                            j++;
                        }
                    }
                    sb.Append("}");
                }

                sb.Append("}");
            }

            sb.Append("]}");
            return sb.ToString();
        }

        private static string EscapeJson(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
        }

        private async Task<string> PostJson(string url, string json, bool useAuth = true)
        {
            try
            {
                var request = new UnityWebRequest(url, "POST");
                var bodyRaw = Encoding.UTF8.GetBytes(json);
                request.uploadHandler = new UploadHandlerRaw(bodyRaw);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("x-plugin-version", PluginVersion.Current);

                if (useAuth && !string.IsNullOrEmpty(ApiKey))
                {
                    request.SetRequestHeader("Authorization", $"Bearer {ApiKey}");
                }

                await SendRequest(request);

                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning($"[GameLogr] API error: {request.error} - {request.downloadHandler?.text}");
                    return null;
                }

                return request.downloadHandler.text;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameLogr] API request failed: {ex.Message}");
                return null;
            }
        }

        private Task SendRequest(UnityWebRequest request)
        {
            var tcs = new TaskCompletionSource<bool>();
            var operation = request.SendWebRequest();
            operation.completed += _ => tcs.SetResult(true);
            return tcs.Task;
        }

        // ── Response Types ──

        [Serializable]
        public class ExchangeResult
        {
            public string apiKey;
            public string projectId;
            public string projectName;

            public string ApiKey => apiKey;
            public string ProjectId => projectId;
            public string ProjectName => projectName;
        }

        [Serializable]
        public class SyncResponse
        {
            public string[] accepted;
            public string serverTimestamp;
            public string syncId;
        }

        [Serializable]
        public class HeartbeatResponse
        {
            public bool ok;
            public string projectId;
            public string projectName;
            public string connectionStatus;
            public string lastSyncAt;
            public string serverTimestamp;
            public string minimumPluginVersion;
            public string error;
        }

        [Serializable]
        public class ScreenshotUploadResponse
        {
            public string id;
            public string storageKey;
            public string serverTimestamp;
        }

        public class ApiResponse<T>
        {
            public bool Success;
            public int StatusCode;
            public T Data;
            public string Error;

            public bool IsAuthError => StatusCode == 401;
            public bool IsProjectDeleted => StatusCode == 410;
        }
    }
}
