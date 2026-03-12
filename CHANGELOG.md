# Changelog

All notable changes to the GameLogr Unity Plugin will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.2.0] - 2026-03-12

### Added

- **Scene hierarchy snapshots**: On every scene save, the plugin now captures a structured snapshot of the scene hierarchy, including game object names, nesting depth, and component counts. This data feeds into richer topic classification on the dashboard.
- **Compilation tracking**: Build-time script compilations are now tracked, recording duration, success/failure status, error count, and warning count. Useful for monitoring iteration speed over time.
- **Project structure capture**: Each sync now includes a lightweight summary of the project's assembly definitions, script file counts, and folder structure. This provides context for AI-generated content.
- **Inspector selection tracking**: Opt-in setting that records which game objects and assets you select in the Inspector, giving the dashboard more granular context about your workflow.
- **Plugin version header**: All API requests now include an `X-Plugin-Version` header, enabling the server to enforce minimum version requirements.
- **Server version compatibility check**: On each heartbeat, the plugin compares its version against the server's minimum requirement and displays an update notification in the Editor window if an upgrade is needed.
- **Update notification UI**: A non-intrusive banner in the GameLogr Editor window alerts you when a newer plugin version is available.

### Changed

- **Durable local event store**: Events are now persisted to disk immediately on capture, replacing the previous in-memory buffer. This eliminates data loss if Unity crashes or is force-closed before a sync completes.
- **Chunked sync uploads**: Large event batches are automatically split into smaller chunks (configurable, default 500 events per chunk) to avoid request timeouts and reduce memory pressure during sync.
- **Connection robustness**: The connection handshake now retries with exponential backoff on transient failures. Heartbeat intervals adapt dynamically based on server response times.
- **Improved error logging**: Sync and connection errors now include structured context (event count, chunk index, response status) to simplify debugging.

### Fixed

- Fixed an issue where file change events could be duplicated if a sync completed during an active asset import.
- Fixed scene tracking not firing for additively loaded scenes.
- Fixed the plugin window layout breaking on Unity 2022.3 with certain display scaling settings.

## [0.1.0] - 2026-01-15

### Added

- **Initial release** of the GameLogr Unity Plugin.
- **File change tracking**: Automatically detects asset and script modifications, additions, and deletions within the Unity project.
- **Scene tracking**: Records scene open, save, and switch events.
- **Build tracking**: Captures build start/end events with target platform, duration, and result.
- **Play session tracking**: Logs play mode enter/exit with session duration.
- **Screenshot capture**: One-click screenshot capture from the Editor window, uploaded to the GameLogr dashboard.
- **Developer notes**: Freeform text notes that can be attached to the project timeline from within the Editor.
- **Dashboard link code connection**: Secure, time-limited code-based flow to link a Unity project to a GameLogr dashboard project without exposing API keys.
- **Privacy controls**: Configurable path exclusions, extension filters, and per-category toggles for all tracked event types.
- **Automatic sync**: Events are batched and uploaded at a configurable interval (default 60 seconds).

[0.2.0]: https://github.com/idanklausner/gamelogr-unity/releases/tag/v0.2.0
[0.1.0]: https://github.com/idanklausner/gamelogr-unity/releases/tag/v0.1.0
