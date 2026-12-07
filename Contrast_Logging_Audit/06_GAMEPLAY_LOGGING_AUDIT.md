# 06 — Gameplay Logging Audit

## Scope
Evaluated gameplay telemetry generation across level lifecycle (`L01`–`L03`), physics actions, pause/resume, `is_game` engagement state, Newton finale (`MaxFringeOrderK`), and Optical Color Quiz (`OpticalColorCatalog` SSOT).

## Verified Observations

### 1. Level Lifecycle & `is_game` Engagement Flag
- `ContrastTelemetryObserver.ConfigureDefaultIsGameField()` (`1229-1238`) registers `"is_game": null` as default level field.
- Real movement/input marks `metrics.IsGame = true` (`MarkPlayerGameActive()` at `1220-1227`); `CloseActiveLevelAttempt("win", ...)` defaults remaining `null` to `false` (`440-443`).
- Runtime test `T-EDGE-04` and Scenario S1–S3 confirmed `is_game` transitions (`null` on `start`, `false` on `L01` completion without play flag, `true` on `L02`, reset to `null` on `L03` `retry`).

### 2. Death, Respawn, and Checkpoint Pipelines
- **Defect (LOG-002)**: Checkpoints and deaths rely on `Application.logMessageReceived` matching `"[CHECKPOINT] reached"` (`421`) and `"[FLOW][AUTO_RESPAWN]"` (`402`).
- **Defect (LOG-006)**: Crushing death resets `PlayerController.State = PlayerState.Dead` (`PlayerController.cs:750`) prior to observer inspection (`ContrastTelemetryObserver.cs:801`), misreporting crush deaths as `"void"`.
- **Defect (LOG-008)**: Turning `trackCheckpoint=false`, `trackRespawn=false`, or `trackJump=false` in `TelemetrySettings` fails to stop `checkpoint_reached`, `respawn`, or `jump_land` (`T-EDGE-07`).

### 3. Pause / Resume Mechanics
- **Defect (LOG-005)**: Pausing `4.5s` in Scenario S1 produced `"event_name":"resume","value":"0"` in `12_ACTUAL_LOG.jsonl` line 6 because `LevelTracker.cs:155,169` stores `(float)(_clock.UtcNowMs / 1000.0)`.
- **Defect (LOG-007)**: Quitting `L02` from pause menu emitted unexpected `{"event_name":"resume","value":"0"}` inside the `quit_level` envelope (`12_ACTUAL_LOG.jsonl` line 9; `17_UNEXPECTED_EVENTS.csv`).

### 4. Newton Chamber & Light-Wave Color Quiz
- `OpticalColorCatalog` (`T-EDGE-05`) correctly resolves 18 SSOT colors (`550nm -> GREEN`, `650nm -> RED`, `470nm -> BLUE`).
- `newton_quiz_show` and `newton_quiz_answer` accurately serialized bingo (`L01`) and 2-fail reset (`lose` / `quiz_failed` on `L03`).
- **Defect (LOG-004)**: `EasyNewtonFinaleController.MaxFringeOrderK = 5` clamps controller `k` to `5` for both `L01` (`k=6`) and `L03` (`k=7`), creating `3|5|550` and `2|5|470` in sub-events while `result.newton_k` records `6` and `7`.
- **Live PlayMode Limitation**: Physics collider triggers, `EasyNewtonFinaleController` UI button callbacks, and real `Update`/`LateUpdate` frame execution inside Unity Player were **NOT VERIFIED** because Unity batchmode failed license check (exit code `1`).
