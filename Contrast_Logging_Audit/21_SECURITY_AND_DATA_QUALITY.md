# 21 — Security, Privacy, and Data Quality Audit

## 1. Security & Transport Controls
- **No Request Authentication (`TelemetrySettings.asset` & `TrackingLogConfig.asset`)**: Both configuration assets specify `endpointUrl: https://bigame.ezwork.vn/logs` (HTTPS transport) with empty `ApiKey` and empty `BearerToken`. Any client can forge arbitrary `collection="B1Quang"`, `user_id`, or fabricated quiz completion records.
- **Fire-and-Forget Shutdown Vulnerability (`LOG-003`)**: `HttpLogTransport.TrySendImmediate` discards response codes on app exit, enabling silent telemetry loss (`3` `Curl error 42` failures documented in `DefaultCompany/Contrast2019/Player.log`).
- **PII Check**: `TrackingMetadata` collects `user_id` (`player_<8-hex>`), `session_id`, `game_version`, `platform`, `browser`, `device_model`, `os_version`, `country`. No emails, passwords, or payment secrets were found in payloads (`user_name` is currently missing/null across all payloads — `LOG-001`).

## 2. Data Quality Defects Impacting Analytics / ML
1. **Silent Missing `user_name` (`33 / 33` invalid rows, `LOG-001`)**: Breaks downstream student identity join keys unless mapped externally via `user_id`.
2. **Corrupted `resume` Duration (`"0"` on `4.5s` pause, `LOG-005`)**: `LevelTracker.cs:155,169` float32 truncation corrupts active-vs-paused engagement duration labels for ML features and analytics.
3. **Split Fringe Order `k` (`LOG-004`)**: Sub-events record `k=5` while end-of-level summary `result.newton_k` records `6` (L01) or `7` (L03), corrupting optical physics parameter reconstruction (`r_k = sqrt(k * lambda * R)`).
4. **Case-Only JSON Key Collision (`LOG-011`)**: `result.newton_B_mm` vs `result.newton_b_mm` causes case-insensitive deserializers (PowerShell `ConvertFrom-Json`, several SQL JSON parsers) to crash with duplicate-key errors.
5. **Unreachable `"crush"` Death Cause (`LOG-006`)** and **Phantom `"resume"` on Quit (`LOG-007`)**: Skew platform difficulty & pause/drop-off funnels.
6. **Legacy Typo Preserved in Schema (`attemp_id`)**: Backend contract uses `"attemp_id"` (missing second `'t'`).
7. **Deterministic Case-Sensitive Verification**: `AuditLogParser.cs` and `AuditLogComparator.cs` validated `0` syntax parse errors across all generated JSONL files using `StringComparer.Ordinal`.
