# 22 — Confirmed Audit Findings (`LOG-001` – `LOG-012`)

Every finding below is backed by direct source inspection and/or reproducible runtime harness / historical log evidence.

| ID | Severity | Title | Verification Status | Exact Evidence |
| :--- | :--- | :--- | :--- | :--- |
| **LOG-001** | **High** | Missing `user_name` initialization & silent config overrides | `STATIC + RUNTIME + LOG VERIFIED` | `ContrastTelemetryObserver.cs:1335-1365`; `15_INVALID_EVENTS.csv` (`33/33` missing `user_name`) |
| **LOG-002** | **Medium** | Gameplay death/checkpoint/restart scraped from `Debug.Log` text | `STATIC VERIFIED` | `ContrastTelemetryObserver.cs:397-427` (`[FLOW][AUTO_RESPAWN]`, `[FLOW][RESTART]`, `[CHECKPOINT] reached`) |
| **LOG-003** | **High** | Fire-and-forget `TrySendImmediate()` causes silent quit data loss | `STATIC + HISTORICAL LOG VERIFIED` | `HttpLogTransport.cs:69-74`; `DefaultCompany/Contrast2019/Player.log` (`3x Curl error 42: Callback aborted`) |
| **LOG-004** | **High** | `MaxFringeOrderK = 5` clamps L01/L03 `k` against `LevelData` (`6`/`7`) | `STATIC + RUNTIME + LOG VERIFIED` | `EasyNewtonFinaleController.cs:35,355` vs `LevelSessionMetrics.cs:430`; `12_ACTUAL_LOG.jsonl` lines 4, 11 |
| **LOG-005** | **High** | Float32 cast on Unix epoch seconds zeroes `resume` duration | `STATIC + RUNTIME + LOG VERIFIED` | `LevelTracker.cs:155,169`; `12_ACTUAL_LOG.jsonl` line 6 (`"value":"0"` after `4.5s` wait) |
| **LOG-006** | **Medium** | `"crush"` death cause unreachable (`State=Dead` set before callback) | `STATIC + RUNTIME + LOG VERIFIED` | `PlayerController.cs:750-762` vs `ContrastTelemetryObserver.cs:801-803`; `15_INVALID_EVENTS.csv` row 8 |
| **LOG-007** | **Medium** | Exiting from pause menu emits unexpected `"resume"` sub-event | `STATIC + RUNTIME + LOG VERIFIED` | `ContrastTelemetryObserver.cs:434-438`; `17_UNEXPECTED_EVENTS.csv` (`L02` `resume`) |
| **LOG-008** | **Medium** | `TelemetrySettings.IsActionAllowed` switch names mismatch runtime events | `STATIC + RUNTIME VERIFIED` | `TelemetrySettings.cs:167-193`; `harness_results.json` (`T-EDGE-07` **FAIL**) |
| **LOG-009** | **Medium** | `2 / 11` SDK unit tests fail due to default collection drift (`B1Quang`) | `RUNTIME VERIFIED (.NET 4.8)` | `sdk_unit_tests_dotnet48.json` (`9 PASS`, `2 FAIL` expecting `"session_track"`) |
| **LOG-010** | **Low** | `TrackingEngine.StartLevel("")` accepts empty ID & bypasses `AutoStartSession=false` | `RUNTIME VERIFIED` | `harness_results.json` (`T-EDGE-01` **FAIL**) |
| **LOG-011** | **Medium** | Case-only JSON key collision (`newton_B_mm` vs `newton_b_mm`) | `STATIC + RUNTIME + LOG VERIFIED` | `LevelSessionMetrics.BuildResultDictionary`; `12_ACTUAL_LOG.jsonl`; `harness_results.json` (`T-EDGE-06`) |
| **LOG-012** | **Medium** | Unauthenticated HTTPS endpoint & verbose `Debug.Log` bloating Player logs | `STATIC + HISTORICAL LOG VERIFIED` | `TelemetrySettings.asset` (empty `ApiKey`/`BearerToken`); `Contrast/Player-prev.log` (`496 MB`, `64,096` lines) |
