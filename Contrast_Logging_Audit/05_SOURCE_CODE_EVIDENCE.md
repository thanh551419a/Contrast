# 05 — Source Code Evidence

All citations below reflect direct inspection of current HEAD (`b4f9bfd`, branch `Unity2019`).

## LOG-001 — Missing `user_name` Initialization & Hardcoded Config Overrides
**File**: `Assets/Script/Contrast/Telemetry/ContrastTelemetryObserver.cs:1335-1365`
- Calls `TrackingLog.SetUserId(effectiveUser)` (`line 1362`) even though `InitializeIdentityAndSdk()` (`1307-1320`) resolved `userName`, yet `cfg.UserName` and `TrackingLog.SetUserName(userName)` are never called.
- Hardcodes `cfg.SendDeviceMetadataOnlyOnSessionStart = false` (`1344`), `cfg.AutoLogPauseEvents = true` (`1347`), `cfg.PersistAttemptCounts = false` (`1348`), silently overwriting inspector settings in `TrackingLogConfig.asset`.

## LOG-002 — Fragile `Application.logMessageReceived` String Scraping
**File**: `Assets/Script/Contrast/Telemetry/ContrastTelemetryObserver.cs:397-427`
```csharp
private void ObserveRuntimeLog(string message, string stackTrace, LogType type)
{
    if (string.IsNullOrEmpty(message))
        return;

    if (message.StartsWith("[FLOW][AUTO_RESPAWN]", StringComparison.Ordinal))
        ...
    else if (message.StartsWith("[FLOW][RESTART]", StringComparison.Ordinal))
        ...
    else if (message.StartsWith("[CHECKPOINT] reached", StringComparison.Ordinal))
        ...
}
```
Checkpoint arrival, death detection, and level restart telemetry depend on free-text `Debug.Log` prefixes rather than C# events (`Action`). If `logFlow` is disabled or message text changes, telemetry silently drops.

## LOG-003 — Non-Blocking Fire-and-Forget Immediate Flush (`TrySendImmediate`)
**File**: `Packages/com.trackinglog.sdk/Runtime/Transport/HttpLogTransport.cs:58-80`
```csharp
public bool TrySendImmediate(TrackingEnvelope envelope)
{
    ...
#else
    try
    {
        UnityWebRequest request = CreateRequest(envelope.JsonBody);
        request.SendWebRequest();
        return true;
    }
    catch
    {
        return false;
    }
#endif
}
```
Returning `true` synchronously immediately after initiating `SendWebRequest()` causes `LogDispatchQueue` to remove the envelope from pending & offline storage before any HTTP status code is received. Process exit aborts the native socket (`Curl error 42: Callback aborted`).

## LOG-004 — Fringe Order Clamping (`MaxFringeOrderK = 5`) Disagrees with Level JSON
**File**: `Assets/Script/Contrast/Level/EasyNewtonFinaleController.cs:35,353-356` vs `Assets/Script/Contrast/Telemetry/LevelSessionMetrics.cs:430`
- `EasyNewtonFinaleController.cs:35`: `public const int MaxFringeOrderK = 5;`
- `EasyNewtonFinaleController.cs:355`: `fringeOrderK = Mathf.Clamp(rawK, 1, MaxFringeOrderK);`
- `LevelSessionMetrics.cs:430`: `NewtonK = (data != null && data.newton != null && data.newton.k > 0) ? data.newton.k : 4;`
- `Assets/Resources/Levels/L01.json` configures `k=6`, `L03.json` configures `k=7`. Controller sub-events emit `k=5` while level end metrics report `newton_k=6`/`7`.

## LOG-005 — 32-Bit Float Quantization Bug on Pause Timestamps
**File**: `Packages/com.trackinglog.sdk/Runtime/Core/LevelTracker.cs:155,169`
- Line `155`: `_pauseStartedAtActiveSec = (float)(_clock.UtcNowMs / 1000.0);`
- Line `169`: `float pauseDuration = Math.Max(0f, (float)(_clock.UtcNowMs / 1000.0) - _pauseStartedAtActiveSec);`
At `UtcNowMs = 1,796,634,000,000` (`~1.797e9` seconds), IEEE-754 `float32` has ULP `= 128 seconds`. Any pause under `64s` subtracts to `0f`, producing `"value":"0"` in runtime `resume` events (`12_ACTUAL_LOG.jsonl` line 6).

## LOG-006 — Unreachable `"crush"` Death Classification
**File**: `Assets/Script/Contrast/Player/PlayerController.cs:750-762` vs `Assets/Script/Contrast/Telemetry/ContrastTelemetryObserver.cs:801-803`
- `PlayerController.cs:750` sets `State = PlayerState.Dead;` BEFORE `GameManager.Instance?.OnPlayerDied();` (`line 762`), which triggers `[FLOW][AUTO_RESPAWN]`.
- `ContrastTelemetryObserver.cs:801` checks `pc.State == PlayerState.Stuck ? "crush" : "void"`. Because `State` is already `Dead`, `"crush"` is never emitted on death.

## LOG-007 — Unexpected `resume` Emitted When Quitting From Pause Menu
**File**: `Assets/Script/Contrast/Telemetry/ContrastTelemetryObserver.cs:434-438`
```csharp
if (isMenuPaused && TrackingLog.IsInitialized)
{
    isMenuPaused = false;
    TrackingLog.ResumeLevel();
}
```
Exiting to menu/restart while paused calls `ResumeLevel()` immediately before `EndLevel("quit_level")`, injecting an unspecifed `"resume"` sub-event (`17_UNEXPECTED_EVENTS.csv`).

## LOG-008 — `TelemetrySettings.IsActionAllowed()` Switch Mismatch / Toggle Bypass
**File**: `Assets/Script/Contrast/Telemetry/TelemetrySettings.cs:167-193`
Switch cases match legacy track names (`"checkpoint_track"`, `"jump_track"`, `"respawn_track"`, `"pause_track"`) and only 4 of 6 Newton events (`newton_shot`, `newton_lock`, `newton_quiz_show`, `newton_quiz_answer`). Emitted names `"checkpoint_reached"`, `"jump"`, `"jump_land"`, `"respawn"`, `"newton_enter"`, `"newton_complete"` hit `default: return true;`, ignoring inspector toggles (`T-EDGE-07`).

## LOG-011 — Case-Only Key Collision in `BuildResultDictionary()`
**File**: `Assets/Script/Contrast/Telemetry/LevelSessionMetrics.cs` (`BuildResultDictionary`) & Verified in `12_ACTUAL_LOG.jsonl`:
Emits both `"newton_B_mm"` and `"newton_b_mm"` in the same JSON object (`"newton_B_mm":null,"newton_b_mm":null`), throwing `Cannot convert the JSON string because a dictionary already contains key 'newton_B_mm'` in case-insensitive parsers (`ConvertFrom-Json`, SQL/JSON extensions).
