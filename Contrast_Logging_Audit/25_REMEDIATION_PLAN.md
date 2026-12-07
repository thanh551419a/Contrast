# 25 — Prioritized Remediation Plan

No production code was changed during this audit. Apply these fixes in a dedicated engineering PR and verify with `RunFullAudit.ps1` + activated Unity PlayMode tests.

## Priority 0 (Data Loss & Broken Identity / Timing)
1. **Fix `LOG-001` (`ContrastTelemetryObserver.cs:1335-1365`)**:
   - Assign `cfg.UserName = userName;` and call `TrackingLog.SetUserName(userName);` alongside `SetUserId`.
   - Stop silently overwriting `PersistAttemptCounts`, `AutoLogPauseEvents`, and `SendDeviceMetadataOnlyOnSessionStart` if `TrackingLogConfig.asset` already specifies them.
2. **Fix `LOG-005` (`LevelTracker.cs:155,169`)**:
   - Store `_pauseStartedAtUnixMs` as `long` (`_clock.UtcNowMs`) or elapsed double seconds (`(_clock.UtcNowMs - _pauseStartedMs) / 1000.0`), eliminating 32-bit float quantization on Unix timestamps.
3. **Fix `LOG-003` (`HttpLogTransport.cs:69-78`)**:
   - Wait synchronously up to a bounded shutdown deadline (e.g. `HttpWebRequest` or bounded spin-wait on `request.isDone`) in `TrySendImmediate`, returning `false` on timeout/failure so `LogDispatchQueue` persists unsent shutdown envelopes via `FileLogQueueStorage` for retry on next launch.

## Priority 1 (Physics / Gameplay Semantics & Schema Hygiene)
4. **Fix `LOG-004` (`EasyNewtonFinaleController.cs:35,355` vs `LevelData`)**:
   - Align `MaxFringeOrderK` (`>= 7`) or read/persist the exact configured `fringeOrderK` consistently across controller sub-events (`newton_*`) and `LevelSessionMetrics.NewtonK`.
5. **Fix `LOG-006` (`PlayerController.cs:750-762`)**:
   - Pass explicit death cause (`"crush"` vs `"void"`) via a C# event `OnPlayerDied(PlayerDeathCause cause)` before mutating `State = PlayerState.Dead`.
6. **Fix `LOG-007` (`ContrastTelemetryObserver.cs:434-438`)**:
   - On `quit_level` / `quit_app` from paused state, compute/exclude pause time cleanly in `EndLevel` without calling `TrackingLog.ResumeLevel()` and emitting a false `"resume"` event.
7. **Fix `LOG-008` (`TelemetrySettings.cs:167-193`)**:
   - Map actual runtime sub-event names (`checkpoint_reached`, `jump`, `jump_land`, `respawn`, `newton_enter`, `newton_complete`, etc.) to their category flags, and default unknown actions safely or fail fast in Editor validation.
8. **Fix `LOG-011` (`LevelSessionMetrics.cs` `BuildResultDictionary`)**:
   - Rename `newton_B_mm` to `newton_fringe_spacing_mm` (or `newton_big_b_mm`) to eliminate case-only collisions with `newton_b_mm`.

## Priority 2 (SDK Robustness, Tests, & Disk Hygiene)
9. **Fix `LOG-002` (`ContrastTelemetryObserver.cs:397-427`)**:
   - Replace `Application.logMessageReceived` string parsing with direct typed C# events on `GameManager` and checkpoint triggers.
10. **Fix `LOG-009` (`TrackingLogCoreTests.cs`)**:
    - Update assertions or inject explicit `Collection = "session_track"` in `SessionTrack` / `HandleApplicationQuit` unit tests so all `11/11` SDK unit tests pass.
11. **Fix `LOG-010` (`TrackingEngine.cs`)**:
    - Reject empty/whitespace `levelId` in `StartLevel` / `RetryLevel`, and enforce `AutoStartSession=false` consistently.
12. **Fix `LOG-012` (`PlayerController.cs`, `PlayerInput.cs`, `TelemetrySettings.asset`)**:
    - Default `logFlow = false` and `logInput = false` in Release builds to stop multi-hundred-MB `Player.log` bloat, and configure bearer/API key auth headers if required by backend security policy.
