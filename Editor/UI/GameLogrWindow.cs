using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace GameLogr.Editor.Core
{
    public class GameLogrWindow : EditorWindow
    {
        private TextField _linkCodeField;
        private TextField _noteField;
        private Label _statusLabel;
        private Label _pendingLabel;
        private Label _pendingBreakdownLabel;
        private Label _pushStatusLabel;
        private Label _screenshotCountLabel;
        private Label _trackingStatusLabel;
        private Button _pushButton;

        [MenuItem("Window/GameLogr")]
        public static void ShowWindow()
        {
            var window = GetWindow<GameLogrWindow>();
            window.titleContent = new GUIContent("GameLogr");
            window.minSize = new Vector2(340, 500);
        }

        private void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            root.style.paddingTop = 12;
            root.style.paddingRight = 14;
            root.style.paddingBottom = 12;
            root.style.paddingLeft = 14;

            if (!PluginConfig.IsConnected)
            {
                BuildConnectionUI(root);
            }
            else
            {
                BuildConnectedUI(root);
            }
        }

        // ────────────────────────────────────────────────────────
        //  CONNECTION UI (disconnected state)
        // ────────────────────────────────────────────────────────

        private void BuildConnectionUI(VisualElement root)
        {
            var header = new Label("GameLogr");
            header.style.fontSize = 22;
            header.style.unityFontStyleAndWeight = FontStyle.Bold;
            header.style.marginBottom = 8;
            root.Add(header);

            root.Add(MakeLabel("Connect to a project to start tracking your Unity development progress.", wrap: true));
            root.Add(MakeLabel("Enter the 6-character link code from your GameLogr dashboard:", wrap: true, topMargin: 12));

            _linkCodeField = new TextField("Link Code");
            _linkCodeField.style.marginTop = 8;
            root.Add(_linkCodeField);

            var connectBtn = new Button(() => OnConnectClicked()) { text = "Connect" };
            connectBtn.style.marginTop = 10;
            connectBtn.style.height = 28;
            root.Add(connectBtn);

            _statusLabel = new Label("");
            _statusLabel.style.marginTop = 8;
            root.Add(_statusLabel);
        }

        // ────────────────────────────────────────────────────────
        //  CONNECTED UI
        // ────────────────────────────────────────────────────────

        private void BuildConnectedUI(VisualElement root)
        {
            // ── Header ──
            var headerRow = new VisualElement();
            headerRow.style.flexDirection = FlexDirection.Row;
            headerRow.style.alignItems = Align.Center;
            headerRow.style.marginBottom = 4;

            var title = new Label("GameLogr");
            title.style.fontSize = 20;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.flexGrow = 1;
            headerRow.Add(title);
            root.Add(headerRow);

            var projectLabel = new Label($"Project: {PluginConfig.ProjectName}");
            projectLabel.style.fontSize = 13;
            projectLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            projectLabel.style.marginBottom = 2;
            root.Add(projectLabel);

            var connectedLabel = new Label("Connected");
            connectedLabel.style.color = new StyleColor(new Color(0.3f, 0.85f, 0.4f));
            connectedLabel.style.fontSize = 11;
            connectedLabel.style.marginBottom = 6;
            root.Add(connectedLabel);

            // ── Update Available Banner ──
            if (ConnectionManager.UpdateAvailable)
            {
                var updateBanner = new VisualElement();
                updateBanner.style.backgroundColor = new StyleColor(new Color(0.85f, 0.65f, 0.1f, 0.15f));
                updateBanner.style.borderTopWidth = 1;
                updateBanner.style.borderBottomWidth = 1;
                updateBanner.style.borderLeftWidth = 1;
                updateBanner.style.borderRightWidth = 1;
                updateBanner.style.borderTopColor = new StyleColor(new Color(0.85f, 0.65f, 0.1f, 0.4f));
                updateBanner.style.borderBottomColor = new StyleColor(new Color(0.85f, 0.65f, 0.1f, 0.4f));
                updateBanner.style.borderLeftColor = new StyleColor(new Color(0.85f, 0.65f, 0.1f, 0.4f));
                updateBanner.style.borderRightColor = new StyleColor(new Color(0.85f, 0.65f, 0.1f, 0.4f));
                updateBanner.style.borderTopLeftRadius = 6;
                updateBanner.style.borderTopRightRadius = 6;
                updateBanner.style.borderBottomLeftRadius = 6;
                updateBanner.style.borderBottomRightRadius = 6;
                updateBanner.style.paddingTop = 8;
                updateBanner.style.paddingBottom = 8;
                updateBanner.style.paddingLeft = 10;
                updateBanner.style.paddingRight = 10;
                updateBanner.style.marginBottom = 8;

                var updateLabel = new Label(
                    $"Plugin update available. Your version: {PluginVersion.Current}. Required: {ConnectionManager.MinimumVersion}.");
                updateLabel.style.color = new StyleColor(new Color(0.95f, 0.75f, 0.2f));
                updateLabel.style.fontSize = 11;
                updateLabel.style.whiteSpace = WhiteSpace.Normal;
                updateBanner.Add(updateLabel);

                root.Add(updateBanner);
            }

            // ── Section 1: Push to Dashboard ──
            root.Add(MakeSectionHeader("Push Changes"));

            _pendingLabel = new Label(GetPendingText());
            _pendingLabel.style.marginBottom = 2;
            root.Add(_pendingLabel);

            // Pending event breakdown
            _pendingBreakdownLabel = new Label(GetPendingBreakdown());
            _pendingBreakdownLabel.style.fontSize = 10;
            _pendingBreakdownLabel.style.color = new StyleColor(new Color(0.5f, 0.5f, 0.5f));
            _pendingBreakdownLabel.style.marginBottom = 6;
            _pendingBreakdownLabel.style.whiteSpace = WhiteSpace.Normal;
            root.Add(_pendingBreakdownLabel);

            _pushButton = new Button(() => OnPushClicked())
            {
                text = GetPushButtonText()
            };
            _pushButton.style.height = 32;
            _pushButton.style.fontSize = 13;
            _pushButton.style.unityFontStyleAndWeight = FontStyle.Bold;
            root.Add(_pushButton);

            _pushStatusLabel = new Label(GetLastPushText());
            _pushStatusLabel.style.marginTop = 4;
            _pushStatusLabel.style.color = new StyleColor(new Color(0.55f, 0.55f, 0.55f));
            root.Add(_pushStatusLabel);

            // Auto-refresh pending count every 2 seconds
            root.schedule.Execute(RefreshStatus).Every(2000);

            // ── Section 2: Tracking Status ──
            root.Add(MakeSectionHeader("Status"));

            _trackingStatusLabel = new Label(GetTrackingStatus());
            _trackingStatusLabel.style.marginBottom = 2;
            root.Add(_trackingStatusLabel);

            // ── Section 3: Quick Actions ──
            root.Add(MakeSectionHeader("Quick Actions"));

            var actionsRow = new VisualElement();
            actionsRow.style.flexDirection = FlexDirection.Row;
            actionsRow.style.flexWrap = Wrap.Wrap;

            var momentBtn = MakeCompactButton("Mark Moment", () => {
                EventTracker.Instance.MarkMoment();
                Debug.Log("[GameLogr] Moment marked.");
            });
            actionsRow.Add(momentBtn);

            var ssBtn = MakeCompactButton("Take Screenshot", () => {
                if (!EditorApplication.isPlaying)
                {
                    EditorUtility.DisplayDialog("GameLogr", "Enter Play Mode first to take a screenshot.", "OK");
                    return;
                }

                if (!PluginConfig.ScreenshotConsentGiven)
                {
                    bool consented = EditorUtility.DisplayDialog(
                        "GameLogr — Screenshot Capture",
                        "You are about to take a screenshot.\n\n" +
                        "What this does:\n" +
                        "• Captures an image of your Game View\n" +
                        "• Uploads it to your GameLogr dashboard\n" +
                        "• Never captures editor UI, desktop, or other apps\n\n" +
                        "You can take screenshots anytime during Play Mode.",
                        "I understand, take screenshot",
                        "Cancel"
                    );

                    if (!consented) return;
                    PluginConfig.ScreenshotConsentGiven = true;
                }

                ScreenshotManager.Instance.CaptureManual();
            });
            actionsRow.Add(ssBtn);

            var dashBtn = MakeCompactButton("Dashboard", () => {
                Application.OpenURL(PluginConfig.DashboardUrl);
            });
            actionsRow.Add(dashBtn);

            root.Add(actionsRow);

            // Quick Note
            var noteRow = new VisualElement();
            noteRow.style.flexDirection = FlexDirection.Row;
            noteRow.style.marginTop = 8;
            noteRow.style.alignItems = Align.FlexEnd;

            _noteField = new TextField();
            _noteField.style.flexGrow = 1;
            _noteField.style.marginRight = 4;
            noteRow.Add(_noteField);

            var noteBtn = new Button(() => {
                if (!string.IsNullOrWhiteSpace(_noteField.value))
                {
                    EventTracker.Instance.RecordNote(_noteField.value);
                    _noteField.value = "";
                }
            }) { text = "Add Note" };
            noteBtn.style.width = 70;
            noteRow.Add(noteBtn);
            root.Add(noteRow);

            // ── Section 4: Sync Settings ──
            root.Add(MakeSectionHeader("Sync Settings"));

            // Sync mode dropdown
            var syncModeLabel = new Label("Push mode");
            syncModeLabel.style.marginBottom = 2;
            root.Add(syncModeLabel);

            var currentMode = PluginConfig.SyncMode == "scheduled" ? 1 : 0;
            var syncModeField = new PopupField<string>(
                new System.Collections.Generic.List<string> { "Manual", "Scheduled" },
                currentMode
            );
            syncModeField.RegisterValueChangedCallback(evt => {
                PluginConfig.SyncMode = evt.newValue == "Scheduled" ? "scheduled" : "manual";
                SyncManager.Instance.OnSyncModeChanged();
                rootVisualElement.Clear();
                CreateGUI();
            });
            root.Add(syncModeField);

            // Schedule interval (only shown in scheduled mode)
            if (PluginConfig.SyncMode == "scheduled")
            {
                var intervalLabel = new Label("Push every (hours)");
                intervalLabel.style.marginTop = 8;
                intervalLabel.style.marginBottom = 2;
                root.Add(intervalLabel);

                var choices = new System.Collections.Generic.List<string> { "1", "2", "4", "8", "12", "24", "48" };
                var currentVal = PluginConfig.ScheduleIntervalHours.ToString();
                if (!choices.Contains(currentVal)) currentVal = "4";
                var intervalField = new PopupField<string>(
                    choices,
                    currentVal,
                    s => $"{s} hour{(s == "1" ? "" : "s")}",
                    s => $"{s} hour{(s == "1" ? "" : "s")}"
                );
                intervalField.RegisterValueChangedCallback(evt => {
                    if (int.TryParse(evt.newValue, out var hours))
                    {
                        PluginConfig.ScheduleIntervalHours = hours;
                        SyncManager.Instance.OnSyncModeChanged();
                    }
                });
                root.Add(intervalField);
            }

            // ── Section 5: Collection Settings ──
            root.Add(MakeSectionHeader("Collection Settings"));

            // Tracking toggle
            var trackingToggle = new Toggle("Tracking enabled") { value = PluginConfig.TrackingEnabled };
            trackingToggle.RegisterValueChangedCallback(evt => {
                PluginConfig.TrackingEnabled = evt.newValue;
                RefreshStatus();
            });
            root.Add(trackingToggle);

            // Pause toggle
            var pauseToggle = new Toggle("Temporarily pause tracking") { value = PluginConfig.TrackingPaused };
            pauseToggle.tooltip = "Pauses event collection until you turn this off. Does not disconnect.";
            pauseToggle.RegisterValueChangedCallback(evt => {
                PluginConfig.TrackingPaused = evt.newValue;
                RefreshStatus();
            });
            root.Add(pauseToggle);

            root.Add(MakeSeparator());

            // File contents toggle
            var fileContentsToggle = new Toggle("Include file contents for AI analysis") { value = PluginConfig.CollectFileContents };
            fileContentsToggle.tooltip = "When enabled, text file contents (code, configs) are included in sync data so the AI can generate more accurate summaries.";
            fileContentsToggle.RegisterValueChangedCallback(evt => PluginConfig.CollectFileContents = evt.newValue);
            root.Add(fileContentsToggle);

            // Build info toggle
            var buildToggle = new Toggle("Collect build events") { value = PluginConfig.CollectBuildInfo };
            buildToggle.tooltip = "Track when builds start and complete, including platform, duration, and result.";
            buildToggle.RegisterValueChangedCallback(evt => PluginConfig.CollectBuildInfo = evt.newValue);
            root.Add(buildToggle);

            // Selection tracking toggle (opt-in)
            var selectionToggle = new Toggle("Selection tracking (opt-in)") { value = PluginConfig.CollectSelectionInfo };
            selectionToggle.tooltip = "Track which objects you select in the editor. Summarized every 60 seconds. Disabled by default for privacy.";
            selectionToggle.RegisterValueChangedCallback(evt => {
                PluginConfig.CollectSelectionInfo = evt.newValue;
                GameLogrPlugin.UpdateSelectionTracking(evt.newValue);
            });
            root.Add(selectionToggle);

            root.Add(MakeSeparator());

            // Verbose logging toggle
            var verboseToggle = new Toggle("Verbose console logging") { value = PluginConfig.VerboseLogging };
            verboseToggle.tooltip = "Log detailed sync and tracking activity to the Unity Console for debugging.";
            verboseToggle.RegisterValueChangedCallback(evt => PluginConfig.VerboseLogging = evt.newValue);
            root.Add(verboseToggle);

            // ── Screenshot info ──
            root.Add(MakeSeparator());

            var count = ScreenshotManager.Instance.GetLocalScreenshotCount();
            _screenshotCountLabel = new Label($"{count} screenshot{(count != 1 ? "s" : "")} stored locally");
            _screenshotCountLabel.style.color = new StyleColor(new Color(0.55f, 0.55f, 0.55f));
            root.Add(_screenshotCountLabel);

            if (count > 0)
            {
                var deleteBtn = new Button(() => {
                    if (EditorUtility.DisplayDialog(
                        "Delete Screenshots",
                        $"Delete all {count} locally stored screenshots?\nThis cannot be undone.",
                        "Delete All", "Cancel"))
                    {
                        ScreenshotManager.Instance.DeleteAllLocalScreenshots();
                        rootVisualElement.Clear();
                        CreateGUI();
                    }
                }) { text = "Delete All Local Screenshots" };
                deleteBtn.style.marginTop = 4;
                root.Add(deleteBtn);
            }

            // ── Privacy & Transparency ──
            var privacyFoldout = new Foldout { text = "Privacy & Transparency", value = false };
            privacyFoldout.style.marginTop = 16;

            privacyFoldout.Add(MakeSubHeader("What GameLogr collects"));
            privacyFoldout.Add(MakeLabel(
                "• File changes: which files you create, modify, or delete\n" +
                "• Scene events: when scenes are opened or saved\n" +
                "• Scene hierarchy snapshots: captured on scene save (depth-limited)\n" +
                "• Play mode sessions: when you enter and exit Play Mode\n" +
                "• Compilation events: duration, assembly count, and success/failure\n" +
                "• Build events: build results, duration, and platform (if enabled)\n" +
                "• Project structure: assembly definitions and script counts (once per session)\n" +
                "• User notes and marked moments\n" +
                "• Optionally: file contents for richer AI analysis\n" +
                "• Optionally: selection tracking — which objects you select (opt-in)\n" +
                "• Screenshots: only when you click 'Take Screenshot'",
                wrap: true, color: "#888888"));

            privacyFoldout.Add(MakeSubHeader("How syncing works"));
            privacyFoldout.Add(MakeLabel(
                "Events are stored locally until you push them to your dashboard. " +
                "In manual mode, nothing leaves your machine until you click Push. " +
                "In scheduled mode, events are pushed automatically at your chosen interval. " +
                "Same-file edits are compacted before pushing — only the final state is sent.",
                wrap: true, color: "#888888"));

            privacyFoldout.Add(MakeSubHeader("Screenshots"));
            privacyFoldout.Add(MakeLabel(
                "Screenshots capture only the Game View — never your editor UI, desktop, " +
                "or other applications. They are taken manually when you click the button, " +
                "uploaded to your dashboard automatically, and linked to your development events.",
                wrap: true, color: "#888888"));

            var resetBtn = new Button(() => {
                PluginConfig.ResetPrivacyDefaults();
                rootVisualElement.Clear();
                CreateGUI();
            }) { text = "Reset All Privacy Settings to Defaults" };
            resetBtn.style.marginTop = 8;
            privacyFoldout.Add(resetBtn);

            root.Add(privacyFoldout);

            // ── Connection ──
            root.Add(MakeSectionHeader("Connection"));

            root.Add(MakeLabel($"Server: {PluginConfig.ApiBaseUrl}", color: "#888888"));
            root.Add(MakeLabel($"Plugin version: {PluginVersion.Current}", color: "#888888"));

            var disconnectBtn = new Button(() => {
                if (EditorUtility.DisplayDialog(
                    "Disconnect",
                    "Disconnect from this project?\n\n" +
                    "This will:\n" +
                    "• Stop all tracking\n" +
                    "• Delete pending events\n" +
                    "• Clear local screenshots\n" +
                    "• Remove all stored settings\n\n" +
                    "You can reconnect later with a new link code.",
                    "Disconnect", "Cancel"))
                {
                    ConnectionManager.Disconnect();
                    rootVisualElement.Clear();
                    CreateGUI();
                }
            }) { text = "Disconnect" };
            disconnectBtn.style.marginTop = 10;
            disconnectBtn.style.color = new StyleColor(new Color(0.9f, 0.3f, 0.3f));
            root.Add(disconnectBtn);
        }

        // ────────────────────────────────────────────────────────
        //  CONNECTION HANDLER
        // ────────────────────────────────────────────────────────

        private async void OnConnectClicked()
        {
            var code = _linkCodeField?.value?.Trim();
            if (string.IsNullOrEmpty(code))
            {
                _statusLabel.text = "Please enter a link code.";
                return;
            }

            _statusLabel.text = "Connecting...";
            var success = await ConnectionManager.ConnectWithLinkCode(code);

            if (success)
            {
                rootVisualElement.Clear();
                CreateGUI();
            }
            else
            {
                _statusLabel.text = "Connection failed. Check that your code is correct, not expired, and the server is running.";
            }
        }

        // ────────────────────────────────────────────────────────
        //  PUSH HANDLER
        // ────────────────────────────────────────────────────────

        private async void OnPushClicked()
        {
            try
            {
                var pending = EventTracker.Instance.PendingEventCount;
                if (pending == 0)
                {
                    if (_pushStatusLabel != null) _pushStatusLabel.text = "No events to push.";
                    return;
                }

                if (_pushButton != null) { _pushButton.SetEnabled(false); _pushButton.text = "Pushing..."; }
                if (_pushStatusLabel != null) _pushStatusLabel.text = "Sending events to dashboard...";

                var result = await SyncManager.Instance.PushNow();

                if (_pushButton != null) _pushButton.SetEnabled(true);
                RefreshStatus();

                if (_pushStatusLabel == null) return;

                if (result.Success)
                {
                    if (result.AcceptedCount > 0)
                    {
                        _pushStatusLabel.text = $"Synced {result.AcceptedCount} new event{(result.AcceptedCount != 1 ? "s" : "")} to dashboard.";
                        _pushStatusLabel.style.color = new StyleColor(new Color(0.3f, 0.85f, 0.4f));
                    }
                    else if (result.EventCount > 0)
                    {
                        _pushStatusLabel.text = "Everything already synced.";
                        _pushStatusLabel.style.color = new StyleColor(new Color(0.55f, 0.55f, 0.55f));
                    }
                    else
                    {
                        _pushStatusLabel.text = "No events to push.";
                        _pushStatusLabel.style.color = new StyleColor(new Color(0.55f, 0.55f, 0.55f));
                    }
                }
                else
                {
                    _pushStatusLabel.text = $"Push failed: {result.Message}";
                    _pushStatusLabel.style.color = new StyleColor(new Color(0.9f, 0.35f, 0.3f));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameLogr] Push UI error: {ex.Message}");
                if (_pushButton != null) _pushButton.SetEnabled(true);
            }
        }

        // ────────────────────────────────────────────────────────
        //  STATUS HELPERS
        // ────────────────────────────────────────────────────────

        private void RefreshStatus()
        {
            if (_trackingStatusLabel != null)
                _trackingStatusLabel.text = GetTrackingStatus();
            if (_pendingLabel != null)
                _pendingLabel.text = GetPendingText();
            if (_pendingBreakdownLabel != null)
                _pendingBreakdownLabel.text = GetPendingBreakdown();
            if (_pushButton != null)
                _pushButton.text = GetPushButtonText();
            if (_screenshotCountLabel != null)
            {
                var count = ScreenshotManager.Instance.GetLocalScreenshotCount();
                _screenshotCountLabel.text = $"{count} screenshot{(count != 1 ? "s" : "")} stored locally";
            }
        }

        private string GetPendingText()
        {
            var count = EventTracker.Instance.PendingEventCount;
            if (count == 0) return "All changes synced — nothing to push.";
            return $"{count} pending event{(count != 1 ? "s" : "")} ready to push";
        }

        private string GetPushButtonText()
        {
            var count = EventTracker.Instance.PendingEventCount;
            return count == 0
                ? "Push to Dashboard"
                : $"Push {count} Event{(count != 1 ? "s" : "")} to Dashboard";
        }

        private string GetLastPushText()
        {
            var lastPush = PluginConfig.LastPushTime;
            if (string.IsNullOrEmpty(lastPush)) return "Never pushed";

            if (DateTime.TryParse(lastPush, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt))
            {
                var ago = DateTime.UtcNow - dt;
                if (ago.TotalMinutes < 1) return "Last push: just now";
                if (ago.TotalHours < 1) return $"Last push: {(int)ago.TotalMinutes}m ago";
                if (ago.TotalDays < 1) return $"Last push: {(int)ago.TotalHours}h ago";
                return $"Last push: {dt.ToLocalTime():MMM d, HH:mm}";
            }

            return "Last push: unknown";
        }

        private string GetPendingBreakdown()
        {
            try
            {
                var events = EventTracker.Instance.PeekPendingEvents();
                if (events == null || events.Count == 0) return "";

                int files = 0, scenes = 0, playMode = 0, notes = 0, other = 0;
                var changedFiles = new System.Collections.Generic.HashSet<string>();

                foreach (var evt in events)
                {
                    if (evt == null) continue;
                    var type = evt.Type ?? "";

                    switch (type)
                    {
                        case "file_modified":
                        case "file_created":
                        case "file_deleted":
                        case "prefab_changed":
                            files++;
                            if (!string.IsNullOrEmpty(evt.FilePath))
                                changedFiles.Add(evt.FilePath);
                            break;
                        case "scene_opened":
                        case "scene_saved":
                            scenes++;
                            break;
                        case "play_mode_started":
                        case "play_mode_ended":
                            playMode++;
                            break;
                        case "user_note_added":
                        case "moment_marked":
                            notes++;
                            break;
                        default:
                            other++;
                            break;
                    }
                }

                var parts = new System.Collections.Generic.List<string>();
                if (files > 0) parts.Add($"{changedFiles.Count} file{(changedFiles.Count != 1 ? "s" : "")} changed ({files} edit{(files != 1 ? "s" : "")})");
                if (scenes > 0) parts.Add($"{scenes} scene event{(scenes != 1 ? "s" : "")}");
                if (playMode > 0) parts.Add($"{playMode} play session{(playMode != 1 ? "s" : "")}");
                if (notes > 0) parts.Add($"{notes} note{(notes != 1 ? "s" : "")}");
                if (other > 0) parts.Add($"{other} other");

                return string.Join(" · ", parts);
            }
            catch
            {
                return "";
            }
        }

        private string GetTrackingStatus()
        {
            if (!PluginConfig.TrackingEnabled)
                return "Tracking: Disabled";
            if (PluginConfig.TrackingPaused)
                return "Tracking: Paused (temporary)";
            return "Tracking: Active";
        }

        // ────────────────────────────────────────────────────────
        //  UI HELPERS
        // ────────────────────────────────────────────────────────

        private Label MakeSectionHeader(string text)
        {
            var label = new Label(text);
            label.style.fontSize = 13;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginTop = 16;
            label.style.marginBottom = 4;
            return label;
        }

        private Label MakeSubHeader(string text)
        {
            var label = new Label(text);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginTop = 8;
            label.style.marginBottom = 2;
            return label;
        }

        private Label MakeLabel(string text, bool wrap = false, int topMargin = 0, string color = null)
        {
            var label = new Label(text);
            if (wrap) label.style.whiteSpace = WhiteSpace.Normal;
            if (topMargin > 0) label.style.marginTop = topMargin;
            if (color != null && ColorUtility.TryParseHtmlString(color, out var c))
                label.style.color = new StyleColor(c);
            return label;
        }

        private VisualElement MakeSeparator()
        {
            var sep = new VisualElement();
            sep.style.height = 1;
            sep.style.marginTop = 8;
            sep.style.marginBottom = 4;
            sep.style.backgroundColor = new StyleColor(new Color(0.3f, 0.3f, 0.3f, 0.4f));
            return sep;
        }

        private Button MakeCompactButton(string text, Action onClick)
        {
            var btn = new Button(onClick) { text = text };
            btn.style.marginRight = 4;
            btn.style.marginBottom = 4;
            btn.style.paddingLeft = 8;
            btn.style.paddingRight = 8;
            btn.style.height = 24;
            return btn;
        }
    }
}
