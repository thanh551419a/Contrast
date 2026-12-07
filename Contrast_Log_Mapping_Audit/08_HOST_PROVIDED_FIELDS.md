# 08 — Host-Provided Metadata Ownership & Propagation

Under the mini-game architecture, Contrast may run either standalone or embedded inside a larger host game that initializes `TrackingLog`.

## 1. Field Ownership Classification

| Field | Ownership | Source / Inheritance Path | Standalone Status | Integrated Host Status |
| :--- | :--- | :--- | :--- | :--- |
| `user_id` | **HOST-PROVIDED** (Contrast fallback) | Host via `TrackingLog.Initialize` / `SetUserId`, OR Contrast `PlayerPrefs` `"player_<8hex>"` (`Observer.cs:1290-1305`) | Local fallback generated | **DEFECT `NEW-03`**: `Observer.cs:1369` overwrites host `UserId` when already initialized |
| `user` | **HOST-PROVIDED** (mirror) | `TrackingPayloadBuilder.cs:231` copies `meta.UserId` | Mirrors `user_id` | Mirrors overwritten `user_id` (`NEW-03`) |
| `user_name` | **HOST-PROVIDED (Optional)** | Host `cfg.UserName`/`TrackingLog.SetUserName`, OR `Observer.SetUserName`; **not** in `Mọi Event (Metadata)` spec | Omitted unless `Observer.SetUserName` called | Preserved if host already initialized SDK (`TrackingLog.IsInitialized==true`) |
| `session_id` | **SDK / HOST-PROVIDED** | `SessionTracker` or pre-initialized host SDK (`Observer.cs:1365,1371`) | `a58e67f3731b` (generated) | Preserved cleanly (`Observer.cs:1371` reads `TrackingLog.SessionId`) |
| `collection` | **HOST / CONFIG-PROVIDED** | `TrackingLogConfig.asset` / `TelemetrySettings.asset` (`"B1Quang"`) | `"B1Quang"` | Preserved if host already initialized SDK |
| `game_id` | **HOST / CONFIG-PROVIDED** | `TelemetrySettings.gameId` (`"physic_game"`) | `"physic_game"` | Preserved if host already initialized SDK |
| `game_version` / `build_id` | **HOST / UNITY** | `Application.version` / `TelemetrySettings.buildId` | `"1.0.0"` / `"build_01"` | Preserved if host already initialized SDK |
| `country` / `CustomMetadata` | **HOST-PROVIDED** | `TrackingLog.SetCountry` / `SetCustomMetadata` (`TrackingPayloadBuilder.cs:254-263`) | Empty unless set | Preserved (`Observer` never clears `CustomMetadata`) |
| `platform`, `browser`, `device_model`, `os_version`, `timestamp`, `start_time`, `end_time`, `duration`, `attemp_id`, `time_tick` | **SDK-GENERATED** | `UnityEnvironmentCollector`, `SessionTracker`, `LevelTracker` | Generated cleanly (caveat: `LOG-005` float32 resume) | `NOT VERIFIED` in host container |

## 2. Detailed Propagation Evidence (`NEW-03`)
In `ContrastTelemetryObserver.cs:1325-1373`:
- **When host has NOT initialized `TrackingLog`** (`if (!TrackingLog.IsInitialized)` at `line 1335`): Contrast calls `TrackingLog.Initialize(cfg)`, `TrackingLog.SetUserId(effectiveUser)`, `TrackingLog.StartSession()`. Notice `cfg.UserName` and `TrackingLog.SetUserName` are omitted (`line 1362`).
- **When host HAS already initialized `TrackingLog`** (`else if (TrackingLog.Engine != null)` at `line 1367-1372`):
```csharp
1367:             else if (TrackingLog.Engine != null)
1368:             {
1369:                 TrackingLog.SetUserId(effectiveUser);
1370:                 ConfigureDefaultIsGameField();
1371:                 sessionId = TrackingLog.SessionId;
1372:             }
```
Because `InitializeIdentityAndSdk()` (`1290-1305`) populates `this.userId` from `PlayerPrefs` (`"player_<8hex>"`) when empty, line `1369` **overwrites any host-provided `UserId` with Contrast's local anonymous fallback** (`NEW-03`). Contrast should only fall back to `PlayerPrefs` / call `SetUserId` if `TrackingLog.Engine.Metadata.UserId` is null or empty.
