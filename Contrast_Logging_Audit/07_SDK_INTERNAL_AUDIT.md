# 07 — Logging SDK (`com.trackinglog.sdk` v1.2.0) Internal Audit

## 1. Architecture & Components Audited
- Facade & Engine: `TrackingLog.cs`, `TrackingEngine.cs`, `SessionTracker.cs`, `LevelTracker.cs`
- Config & Metadata: `TrackingConfig.cs`, `TrackingConfigAsset.cs`, `UnityEnvironmentCollector.cs`
- Serialization: `TrackingPayloadBuilder.cs`, `TrackingJsonWriter.cs`
- Queue & Transport: `LogDispatchQueue.cs`, `HttpLogTransport.cs`, `FileLogTransport.cs`, `CompositeLogTransport.cs`, `TrackingWebGL.jslib`

## 2. Internal Audit Results

### Serialization & JSON Integrity (`PASS` with Schema Caveat)
- `TrackingJsonWriter` writes ordinal dictionaries, UTF-8 escapes, booleans, nulls, and invariant-culture numbers cleanly (`JsonWriter_SerializesNullEscapingUtf8AndInvariantFloats` **PASS**).
- Note schema spelling discrepancy preserved from backend contract: field name is `"attemp_id"` (missing `'t'`).

### State Machine & Attempt Tracking (`FAIL` — `LOG-005`, `LOG-009`, `LOG-010`)
- **`Pause` / `Resume` Float32 Bug (`LOG-005`)**: `LevelTracker.cs:155` & `169` cast Unix epoch seconds (`1.797e9`) to 32-bit `float`, destroying sub-128s precision and emitting `"resume": "0"`.
- **Empty `level_id` + `AutoStartSession=false` Bypass (`LOG-010`, `T-EDGE-01` FAIL)**: Calling `TrackingEngine.StartLevel("", "normal")` while `AutoStartSession=false` auto-started a session and emitted `level_track` with `"level_id":""`.
- **Unit Test Collection Drift (`LOG-009`)**: Executing all `11` unit tests in `TrackingLogSDK.Editor.Tests.dll` under `.NET 4.8` yielded `9 PASS, 2 FAIL`; both failing assertions check `"collection":"session_track"`, whereas `TrackingConfig` now defaults `Collection = "B1Quang"`.
- **Quit Idempotency & Custom `is_game` Reset (`T-EDGE-02`, `T-EDGE-03`, `T-EDGE-04` PASS)**: Repeated `HandleApplicationQuit()` emits no duplicate `quit_app`/`session_track` end envelopes; `is_game` resets to default `null` across `RetryLevel`.

### Queueing, Retry Backoff & Transport (`PARTIAL` — `LOG-003`)
- **Dispatch Queue (`T-NET-01`, `T-NET-02`, `T-NET-03` PASS)**: Under simulated HTTP 500 x2, `LogDispatchQueue` retried with `2s` and `4s` delays and delivered on attempt 3 (`pending=0`). Under HTTP 400 (`IsRetryable=false`), dropped immediately (`pending=0`, `failed=1`). Under `maxSize=5`, overflow dropped oldest `ov-1..ov-3` and persisted `ov-4..ov-8` via `FileLogQueueStorage`.
- **Immediate Shutdown Flush (`LOG-003`)**: In contrast to `NetHttpAuditTransport`, real `HttpLogTransport.TrySendImmediate()` (`HttpLogTransport.cs:69-74`) does not wait for HTTP response or use synchronous fallback on desktop/standalone — it calls `request.SendWebRequest()` and immediately returns `true`, causing `LogDispatchQueue` to drop the envelope before network transmission completes.
