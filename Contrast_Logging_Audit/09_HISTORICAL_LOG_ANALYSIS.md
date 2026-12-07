# 09 — Historical & Existing Log Analysis

Forensic scan of `9` existing log artifacts across the repository and Unity runtime folders ([08_EXISTING_LOG_INVENTORY.csv](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Logging_Audit/08_EXISTING_LOG_INVENTORY.csv), [forensic_summary.json](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Logging_Audit/evidence/original_logs/forensic_summary.json)). Zero original log files were modified.

## 1. Repository Diagnostic Traces (Clean JSONL/CSV, Separate From Telemetry SDK)
- `Reports/JumpBug/JUMP_FAILURE_TRACE.jsonl`: `18,276 bytes`, `37 lines`, `0` JSON parse errors, SHA256 `F4DCC3440AAE56B40C2471E3EC8C749F30319A7AD6089A16CCD5362F7CCBF00D`
- `Reports/PlatformJitter/MOVEMENT_TRACE.jsonl`: `42,731 bytes`, `76 lines`, `0` JSON parse errors, SHA256 `57B8F360F1ECCD72200E27731D71C903D58BD35B28AF3F293C26B54A03D5C526`
- `Reports/NewtonCamera/CAMERA_REVERSAL_TRACE.csv`: `215,570 bytes`, `1,502 lines` (`1,501` data rows), SHA256 `B5E2518ED78BD320BDD6FB9E30D3855EDA17F01EDED53C4CBF33644E5CBC7123`

## 2. Historical Unity Player Logs (`TelemetryConsoleLines = 0`, Massive Debug Bloat, Curl Errors)
- `ContrastTeam/Contrast/Player-prev.log`: **`496,028,022 bytes` (~473 MiB)**, `3,501,725 lines`, `64,096` `[FLOW]/[CHECKPOINT]/[INPUT]/[PLAYER]` debug lines, **`0`** telemetry console lines, `0` Curl 42 errors.
- `ContrastTeam/Contrast/Player.log`: `36,188,621 bytes` (~34.5 MiB), `254,593 lines`, `4,676` gameplay debug lines, `0` telemetry console lines.
- `DefaultCompany/Contrast2019/Player.log`: `175,190,348 bytes` (~167 MiB), `2,331,419 lines`, `46,777` gameplay debug lines, **`3` `Curl error 42: Callback aborted` network aborts**, `0` telemetry console lines.
- `ContrastLevelEditor/Player.log`: `1,267 bytes`, `25 lines`.
- `Unity/Editor/Editor.log` (`4,995 bytes`, `86 lines`) & `Editor-prev.log` (`4,997 bytes`, `86 lines`).

## 3. Forensic Conclusions (`LOG-003`, `LOG-012`)
1. **No Production Telemetry Evidence in Existing Player Logs**: All historical Player logs contain `0` `[TrackingLog]` / `ContrastTelemetryObserver` lines because `EnableConsoleTransport=0` and earlier builds predated or suppressed console echo.
2. **Confirmed Transport Abort Proof (`LOG-003`)**: `DefaultCompany/Contrast2019/Player.log` contains `3` occurrences of `Curl error 42: Callback aborted` — historical evidence consistent with `UnityWebRequest` sockets aborted during player shutdown.
3. **Log Bloat Hazard (`LOG-012`)**: `PlayerController.logFlow = true` and `PlayerInput.logInput = true` defaults generated multi-hundred-megabyte Player logs (up to `496 MB`), polluting disk I/O and local storage.
