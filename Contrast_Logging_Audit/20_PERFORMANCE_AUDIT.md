# 20 — Performance Audit

## 1. SDK Serialization & Dispatch Throughput (`T-PERF-01`)
Measured in `ContrastAuditHarness.exe` (`.NET Framework 4.8`, `NullTransport`, `InProgressIntervalSeconds = 0.01f`):
- **Volume**: `2,000` `TrackLevelEvent("jump", i)` + `Tick(0.02f)` cycles + `EndLevelWin` + `Flush`
- **Elapsed Wall Time**: **`16.9 ms`**
- **Sustained Throughput**: **`118,441.3 events/sec`** (~`8.44 µs` per event including queue allocation)
- **Managed Heap Delta**: **`1,107,840 bytes`** (~`554 bytes/event` before GC)

## 2. Production Frame & Disk Allocation Concerns
1. **Unthrottled `LateUpdate()` Polling**: `ContrastTelemetryObserver` allocates per-frame snapshots in `LateUpdate()` regardless of whether gameplay telemetry changed (movement tracking disabled in `TelemetrySettings.asset`, but `PlayerController` transforms, ground checks, and phase transitions are inspected every frame).
2. **`Application.logMessageReceived` Handler (`LOG-002`)**: Every Unity `Debug.Log` invokes `ObserveRuntimeLog`, which checks three `string.StartsWith(..., StringComparison.Ordinal)` predicates across all console spam.
3. **Excessive Console Spam (`LOG-012`)**: Historical Unity Player logs confirm `PlayerController.logFlow=true` and `PlayerInput.logInput=true` write tens of thousands of debug lines (`64,096` lines and **`496,028,022 bytes`** in `Player-prev.log`), causing heavy synchronous OS file flushes on every frame of gameplay.
4. **Full Cumulative Event Snapshots on `in_progress` / `end`**: When `InProgressDeltaEventsOnly=true` (configured by `ContrastTelemetryObserver.cs:1350`), `in_progress` ticks transmit deltas, while `end` (`win`/`lose`/`quit`) re-serializes the full cumulative `_allEvents` list once per attempt (`12_ACTUAL_LOG.jsonl` line 6).
