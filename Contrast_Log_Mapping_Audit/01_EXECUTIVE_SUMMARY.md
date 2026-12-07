# 01 — Executive Summary (Gameplay-to-Log Mapping & Completeness Audit)

## 1. Re-Evaluated Scope & Context
This audit re-evaluates telemetry in `Sperush_Contrast` (`Unity2019` @ `b4f9bfd`) strictly on **whether Contrast's gameplay logic and actual log records are accurately, completely, and traceably mapped to each other**, under two mandatory corrections to the earlier broad audit ([Contrast_Logging_Audit/](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Logging_Audit)):
1. **Mini-Game Integration Model**: Contrast is a mini-game integrated into a larger host game. Metadata such as `user_id`, `user_name`, `game_id`, `game_version`, `build_id`, `collection`, and `CustomMetadata` may be inherited from or supplied by the host game and are evaluated separately from **Contrast-owned gameplay fields**. Missing `user_name` is **not** a Contrast gameplay defect (and is not even marked mandatory in the `Mọi Event (Metadata)` sheet).
2. **Mandatory Gameplay Semantics (`Stuck != Dead`)**: `PlayerState.Stuck` and `PlayerState.Dead` are distinct states (`PlayerController.cs:470-498,740-763`). Entering `Stuck` is not a death and must not trigger `player_death` or `respawn`.

## 2. Authoritative Logging Contract (`Form_Log_game_hóa_(2).xlsx` & `Mapping_Contrast - bài 1`)
The contract defines:
- **4 Envelope Types**: `session_track` (`start`, `end`), `level_track` (`start`, `retry`), `level_track` (`in_progress` 5s delta), `level_track` (`end`: `win`, `lose`, `quit_level`, `quit_app`).
- **20 Nested Sub-Events (`events[]`)**: `checkpoint_reached`, `phase_tune`, `phase_switch`, `phase_pass`, `phase_blocked`, `jump_land`, `jump_fail`, `player_death`, `respawn`, `collectible_seen`, `collectible_pickup`, `newton_enter`, `newton_rail_enter`, `newton_shot`, `newton_lock`, `newton_complete`, `pause`, `resume`, `newton_quiz_show`, `newton_quiz_answer`.
- **Top-Level Level Flag**: `is_game` (`null` on `start`/`retry` and unplayed `quit`, `true` on real player input, `false` on `win` without input).
- **37 Result Snapshot Keys (Schema D55)** inside `level_track` `result` (including `newton_B_mm` and `newton_b_mm`).

## 3. Core Findings Summary
- **Instrumentation Coverage**: All `24` required contract event types (`4` envelope types + `20` sub-events) have C# code mappings in `ContrastTelemetryObserver` (`13` cleanly mapped, `11` partially mapped / conditional defects, `0` uninstrumented event types).
- **Newly Discovered Gameplay-to-Log Defects**:
  - **`NEW-01` (Missing `jump_land` Path)**: On a buffered consecutive jump (`PlayerController.cs:378,402-415`), landing and immediately jumping again in one physics tick leaves `LateUpdate()` seeing `newJumps == 1` and `IsGrounded == false`, causing `ContrastTelemetryObserver.cs:588-607` to overwrite `ActiveJumpId` without emitting `jump_land`.
  - **`NEW-02` (Spurious `newton_shot` Trigger)**: `EasyNewtonFinaleController.AttemptCapture()` (`1710-1728`) increments `markEventSequence++` before checking `CurrentStep >= Reveal` or `PlayerState.Dead`, causing `ContrastTelemetryObserver.cs:961-1037` to log bogus `newton_shot` / `wrong_shot` records if `X` is pressed during `Reveal` or death.
  - **`NEW-03` (Host `user_id` Overwrite)**: `ContrastTelemetryObserver.EnsureTrackingSdkInitialized()` (`1367-1372`) calls `TrackingLog.SetUserId(effectiveUser)` even when `TrackingLog.IsInitialized` is already `true` (host-initialized), overwriting the host-supplied `user_id` with local `PlayerPrefs` `player_<8hex>`.
- **Confirmed Payload & Cardinality Defects Carried Over**:
  - **`LOG-004`**: `L01.json` (`k=6`) and `L03.json` (`k=7`) are clamped by `EasyNewtonFinaleController.MaxFringeOrderK = 5` (`35,355`), while `LevelSessionMetrics.cs:430` records `6`/`7`.
  - **`LOG-005`**: `LevelTracker.cs:155,169` casts `UtcNowMs / 1000.0` to `float32`, zeroing `resume` `pause_duration` (`"0"` after `4.5s` pause in `12_ACTUAL_LOG.jsonl:6`).
  - **`LOG-007`**: `CloseActiveLevelAttempt()` (`434-438`) calls `ResumeLevel()` when quitting from pause, emitting an unexpected `resume` sub-event (`12_ACTUAL_LOG.jsonl:9`).
  - **`LOG-002`**: `checkpoint_reached`, `player_death`, `respawn`, and `Restart` retry rely on `Debug.Log` string scraping.
- **Revalidated False Positives / Misclassifications**:
  - **`LOG-001` (`user_name`)**: Host integration dependency (optional in `Mọi Event (Metadata)`).
  - **`LOG-006` (`Stuck` -> `crush`)**: Incorrect gameplay assumption in previous audit (`Stuck` is not `Dead`; death is triggered strictly by `y < effectiveDeathY`).
  - **`LOG-009` & `LOG-011`**: Spec-compliant (`collection="B1Quang"` and dual keys `newton_B_mm` / `newton_b_mm` match the Contrast contract; previous issues were SDK unit test drift and PowerShell `ConvertFrom-Json` case-insensitivity).

## 4. Runtime & Host Verification Boundary
- Unity Editor PlayMode execution was **blocked by license** (`UNITY_EXIT_CODE=1` in [unity_editmode.log](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Logging_Audit/evidence/runtime/unity_editmode.log)), and historical `Player.log` files contain `0` SDK telemetry lines.
- Programmatic revalidation of [12_ACTUAL_LOG.jsonl](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Logging_Audit/12_ACTUAL_LOG.jsonl) proves it came from an isolated `.NET 4.8` harness (`15` envelopes, `24` unique sub-events) containing only `5` contract-valid sub-events, `6` with legacy harness values, `3` non-contract invented names (`jump`, `color_switch`, `phase_complete`), and `0` occurrences of `9` PlayMode-dependent D51 sub-events.
