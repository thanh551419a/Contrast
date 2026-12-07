# 07 — Incorrect, Unexpected & Duplicate Logs (Bidirectional Analysis)

## Direction A & B Verification Results

### 1. Confirmed Incorrect Payloads & Wrong Triggers
1. **`LOG-004` — Newton Fringe Order `k` Mismatch (`CONFIRMED PAYLOAD MISMATCH`)**
   - **Code**: `EasyNewtonFinaleController.cs:35,355` defines `MaxFringeOrderK = 5` and executes `fringeOrderK = Mathf.Clamp(rawK, 1, MaxFringeOrderK)`. Yet `LevelSessionMetrics.cs:430` initializes `NewtonK` from raw JSON (`L01.json k=6`, `L03.json k=7`).
   - **Actual Log (`12_ACTUAL_LOG.jsonl`, `env#4` & `env#6`, `env#11` & `env#12`)**: `newton_complete` emits `3|5|2.805|0.492|550|8.0` / `2|5|...`, whereas `result.newton_k` reports `6` (L01) and `7` (L03) alongside `MeasuredB_mm`, `Measuredb_mm`, and `CalculatedLambda_nm` computed with `k=5`.
2. **`LOG-005` — `resume` Pause Duration Zeroed by Float32 Cast (`CONFIRMED PAYLOAD MISMATCH`)**
   - **Code**: `LevelTracker.cs:155,169` stores `(float)(_clock.UtcNowMs / 1000.0)` (~`1.797e9` seconds -> `float32` ULP `128s`).
   - **Actual Log (`12_ACTUAL_LOG.jsonl`, `env#6`)**: A `4.5s` pause emitted `{"event_name":"resume","value":"0","time_tick":16.5}` instead of `"4.5"`.
3. **`LOG-007` — Unexpected `resume` When Quitting From Pause Menu (`CONFIRMED CARDINALITY MISMATCH`)**
   - **Code**: `ContrastTelemetryObserver.cs:434-438` invokes `TrackingLog.ResumeLevel()` inside `CloseActiveLevelAttempt()` whenever `isMenuPaused` is true — including `quit_level`, `Restart`, and `quit_app`.
   - **Actual Log (`12_ACTUAL_LOG.jsonl`, `env#9`)**: `L02` `quit_level` contains `{"event_name":"pause","value":"menu"},{"event_name":"resume","value":"0"}` instead of ending paused cleanly (`0` `resume` expected).
4. **`NEW-02` — Spurious `newton_shot` Triggered During `Reveal` / `Dead` (`CONFIRMED GAMEPLAY LOGGING DEFECT`)**
   - **Code**: `EasyNewtonFinaleController.cs:1710-1728` increments `markEventSequence++` on line `1712` BEFORE early returns for `CurrentStep >= NewtonFinaleStep.Reveal` (`1716-1721`) and `player == null || player.State == PlayerState.Dead` (`1723-1728`). Meanwhile `ContrastTelemetryObserver.cs:961-1037` emits `newton_shot` and increments `NewtonWrongShotCount` on every `MarkEventSequence` change.
   - **Impact**: Pressing `X` during Reveal or death produces a bogus `newton_shot` (`wrong_rail` or `not_on_rail`) that corresponds to no valid capture pulse.
5. **Focus-Loss Pause Mismatch (`SPECIFICATION / SDK CONFIG CAVEAT`)**
   - `ContrastTelemetryObserver.cs:1346` enables `AutoPauseOnFocusLost = true`. `TrackingEngine.cs:148-155` emits `pause|focus_lost` + `resume` on `OnApplicationFocus(false)` even though Unity gameplay itself never enters `GameState.Paused` (`Mapping_Contrast`: *"focus_lost chỉ nếu SDK mới thực sự pause"*).

### 2. Duplicate Verification & Previous Audit Count Revalidation
Revalidated programmatically by [RevalidateAuditData.ps1](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Log_Mapping_Audit/scripts/RevalidateAuditData.ps1) ([revalidation_metrics.json](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Log_Mapping_Audit/scripts/revalidation_metrics.json)):
- **Duplicates Found**: **`0`** unintended duplicate records in `12_ACTUAL_LOG.jsonl`.
- **Why `44` Raw Sub-Entries != Duplicates**: `12_ACTUAL_LOG.jsonl` has `15` envelopes (`10` lifecycle + `5` `in_progress` carriers). Inside `events[]`, `44` sub-event JSON entries appear because `level_track end` legitimately includes the cumulative attempt event list (contract rule: *"Mảng toàn bộ event của lượt (kể cả sự kiện đã gửi trong in_progress)"*). Deduplicating delta `in_progress` vs `end` cumulative snapshots yields **`24` unique sub-events**:
  - `23` matched to `11_EXPECTED_LOG.jsonl` + `1` unexpected (`L02` `resume`) = `24`
  - `10` lifecycle envelopes + `23` matched sub-events = **`33` structural matches**, with **`0` actual occurrences reused** across multiple expected items.
- **Methodological Flaw Identified in Previous Audit Dataset**: Although `0` occurrences were reused, only **`5`** sub-event types in `12_ACTUAL_LOG.jsonl` used authoritative contract syntax (`newton_complete`, `pause`, `resume`, `newton_quiz_show`, `newton_quiz_answer`), **`6`** used simplified harness strings (`checkpoint_reached`, `jump_land`, `respawn`, `newton_enter`, `newton_shot`, `newton_lock`), **`3`** were invented non-contract names (`jump`, `color_switch`, `phase_complete`), and **`9`** required sub-events were never exercised.
