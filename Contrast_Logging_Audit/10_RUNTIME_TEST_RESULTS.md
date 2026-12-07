# 10 — Runtime Test Results

## 1. Unity Batchmode EditMode Runner (`BLOCKED`)
- **Command**: `Unity.exe -batchmode -nographics -projectPath "y:\Contrast\My project\Sperush_Contrast" -runTests -testPlatform EditMode -testFilter "TrackingLogCoreTests" -testResults ...\unity_editmode_results.xml -logFile ...\unity_editmode.log`
- **Outcome**: `UNITY_EXIT_CODE=1`, `XML_EXISTS=False`
- **Reason** ([unity_editmode.log](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Logging_Audit/evidence/runtime/unity_editmode.log)): `BatchMode: Unity has not been activated with a valid License. Could be a new activation or renewal...`

## 2. Compiled SDK Unit Tests Under `.NET Framework 4.8` (`9 PASS / 2 FAIL`)
Executed all `11` `[Test]` methods in `Temp\Bin\Debug\TrackingLogSDK.Editor.Tests.dll` via Windows PowerShell 5.1 NUnit runner ([sdk_unit_tests_dotnet48.json](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Logging_Audit/evidence/runtime/sdk_unit_tests_dotnet48.json)):

| Test Method | Status | Duration | Notes / Failure Reason |
| :--- | :--- | :--- | :--- |
| `JsonWriter_SerializesNullEscapingUtf8AndInvariantFloats` | PASS | 16.44 ms | — |
| `SessionTrack_AttachesCommonMetadata_NoDuplicateSessionId_AndExcludesBackground` | **FAIL** | 284.65 ms | Asserts `"collection":"session_track"`, default is `"B1Quang"` (`LOG-009`) |
| `LevelTrack_Lifecycle_StartInProgressDelta_PauseExcluded_EndFullEvents` | PASS | 11.88 ms | — |
| `LevelTrack_LoseQuitAndRetry_EnforcesLoseReasonAndIncrementsAttemptAcrossReload` | PASS | 0.64 ms | — |
| `UserAgentParser_DetectsMajorBrowsersAndPlatforms` | PASS | 45.30 ms | — |
| `DispatchQueue_RetriesWithExponentialBackoff_AndPersistsOffline` | PASS | 20.81 ms | — |
| `HandleApplicationQuit_IsIdempotent_AndFlushesQuitAppAndSessionEnd` | **FAIL** | 2.14 ms | Asserts `"collection":"session_track"`, default is `"B1Quang"` (`LOG-009`) |
| `WrappedPayloadAndCustomEvents_SerializeExpectedStructure` | PASS | 0.96 ms | — |
| `BackendContract_UsesDefaultEndpoint_CollectionActionAndUserFields` | PASS | 0.72 ms | — |
| `ConfigSerializer_PartialJsonPreservesDefaults_AndFullRoundTripWorks` | PASS | 10.42 ms | — |
| `LevelTrack_CustomTopLevelIsGameField_SupportsNullTrueFalseAndResetsAcrossAttempts` | PASS | 1.90 ms | — |

## 3. Standalone Audit Harness & Local HTTP Pipeline (`RunFullAudit.ps1`)
Executed via `ContrastAuditHarness.exe` against live `MockTelemetryServer.ps1` (`http://127.0.0.1:18924/logs`):
- **Part A (Gameplay Scenarios S1–S4)**: Emitted `15` JSONL payloads (`12_ACTUAL_LOG.jsonl`), `15 / 15` HTTP `200 OK` delivered, `0` parse errors across `33` expected events (`0` exact field match, `33` field mismatches, `1` unexpected sub-event `resume` on L02 quit).
- **Part B (12 Edge / Fault / Perf Tests — `10 PASS / 2 FAIL`)** ([harness_results.json](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Logging_Audit/evidence/runtime/harness_results.json)):
  - `T-EDGE-01` **FAIL**: `StartLevel("")` auto-started session despite `AutoStartSession=false` and emitted empty `level_id=""` (`LOG-010`).
  - `T-EDGE-02` **PASS**: `HandleApplicationQuit()` idempotent (`before=13`, `after1=15`, `after2=15`).
  - `T-EDGE-03` **PASS**: `PauseLevel`/`ResumeLevel` with no active level emitted `0`.
  - `T-EDGE-04` **PASS**: `is_game` resets to `null` across `RetryLevel`.
  - `T-EDGE-05` **PASS**: `OpticalColorCatalog.Count == 18`, `550=GREEN`, `650=RED`, `470=BLUE`.
  - `T-EDGE-06` **PASS** *(reproduces defect)*: `BuildResultDictionary()` contains both `newton_B_mm` and `newton_b_mm`.
  - `T-EDGE-07` **FAIL**: With `trackCheckpoint/Respawn/Jump/Newton=false`, `TelemetrySettings.IsActionAllowed` returned `true` for `checkpoint_reached`, `respawn`, `jump_land`, `newton_enter`, `newton_complete` (`LOG-008`).
  - `T-NET-01` **PASS**: Fault-injected HTTP 500 x2 recovered on retry 3 (`pending=0`, `sent=1`, `failed=2`).
  - `T-NET-02` **PASS**: HTTP 400 (`IsRetryable=false`) dropped cleanly without retry (`pending=0`, `failed=1`).
  - `T-NET-03` **PASS**: Queue overflow (`maxSize=5`, `enqueued=8`) dropped oldest `ov-1..ov-3` and persisted `ov-4..ov-8`.
  - `T-NET-04` **PASS**: Loopback `NetHttpAuditTransport` flushed `2` synchronous envelopes (contrasts with fire-and-forget `HttpLogTransport.TrySendImmediate`).
  - `T-PERF-01` **PASS**: `2,000` events processed in `16.9 ms` (`118,441.3 ev/s`, managed heap delta `1,107,840 bytes`).
