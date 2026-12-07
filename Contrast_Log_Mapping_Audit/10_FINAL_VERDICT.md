# 10 — Final Verdict & Mandatory Mapping Audit Report

## A. Overall Gameplay-to-Log Mapping

| Event | Required | Code Mapping | Actual Log Found | Cardinality Correct | Payload Correct | Final Result |
|---|---|---|---|---|---|---|
| `session_track` (`start`/`end`) | Yes | Yes (`Observer:155,193-197,1325-1373`) | Yes (`env#1`, `env#15`) | Yes (`1` start + `1` end) | Partial (`NEW-03`: overwrites host `user_id`) | **PARTIAL PASS** |
| `level_track` (`start`/`retry`) | Yes | Yes (`Observer:227-231,353-364,412-420`) | Yes (`env#2,7,10,13`) | Yes (`1` per load/restart) | Yes (`is_game=null`, `attemp_id`, `level_id`) | **PARTIAL PASS** (`LOG-002` `Debug.Log` restart) |
| `level_track` (`in_progress`) | Yes | Yes (`TrackingRunner:34-36`) | Yes (`env#3,4,5,8,11`) | Yes (5s interval) | `NOT VERIFIED` (live PlayMode D55 counters) | **PARTIAL PASS** |
| `level_track` (`end`: win/lose/quit) | Yes | Yes (`Observer:179-191,429-475,1193-1197`) | Yes (`env#6,9,12,14`) | Yes (`1` per closed attempt) | Partial (`LOG-004` `newton_k=6/7`; `LOG-007` L02 quit emits `resume`) | **FAIL** |
| `checkpoint_reached` | Yes | Partial (`Debug.Log` `[CHECKPOINT] reached`) | Harness string only (`env#3`) | `NOT VERIFIED` (PlayMode) | Harness string mismatch (`cp_1\|1`) | **PARTIAL PASS** (`LOG-002`) |
| `phase_tune` | Yes | Yes (`Observer:502-545,613-634`) | No (`0` records) | `NOT VERIFIED` (PlayMode) | `NOT VERIFIED` (PlayMode) | **NOT VERIFIED** |
| `phase_switch` | Yes | Yes (`Observer:533-540`) | No (`0` records) | `NOT VERIFIED` (PlayMode) | `NOT VERIFIED` (PlayMode) | **NOT VERIFIED** |
| `phase_pass` | Yes | Yes (`Observer:668-689`) | No (`0` records) | `NOT VERIFIED` (PlayMode) | `NOT VERIFIED` (PlayMode) | **NOT VERIFIED** |
| `phase_blocked` | Yes | Yes (`Observer:697-737`) | No (`0` records) | `NOT VERIFIED` (PlayMode) | `NOT VERIFIED` (PlayMode) | **NOT VERIFIED** |
| `jump_land` | Yes | Partial (`NEW-01` buffered jump gap) | Harness string only (`env#3`) | **No** (`NEW-01` drops on same-tick re-jump) | Harness string mismatch (`1\|pl_mid\|0.62\|0`) | **FAIL** |
| `jump_fail` | Yes | Partial (`LOG-002` `Debug.Log` dep) | No (`0` records) | `NOT VERIFIED` (PlayMode) | `NOT VERIFIED` (PlayMode) | **NOT VERIFIED** |
| `player_death` | Yes | Partial (`LOG-002` + dead `Stuck` branch) | No (`0` records) | `NOT VERIFIED` (PlayMode) | `NOT VERIFIED` (PlayMode; `Stuck != Dead`) | **PARTIAL PASS** |
| `respawn` | Yes | Partial (`LOG-002` death pairing) | Harness string only (`env#3`) | `NOT VERIFIED` (PlayMode) | Harness string mismatch (`void\|cp_1\|1.2`) | **NOT VERIFIED** |
| `collectible_seen` | Yes | Yes (`Observer:870-899`) | No (`0` records) | `NOT VERIFIED` (PlayMode) | `NOT VERIFIED` (PlayMode) | **NOT VERIFIED** |
| `collectible_pickup` | Yes | Yes (`LevelMarker:248`, `Observer:901-924`) | No (`0` records) | `NOT VERIFIED` (PlayMode) | `NOT VERIFIED` (PlayMode) | **NOT VERIFIED** |
| `newton_enter` | Yes | Partial (`LOG-004` `NewtonK` 6/7 vs 5) | Harness string only (`env#4,11`) | `NOT VERIFIED` (PlayMode) | **No** (`LOG-004` `k=5` vs `6/7`) | **FAIL** |
| `newton_rail_enter` | Yes | Yes (`Observer:548-577`) | No (`0` records) | `NOT VERIFIED` (PlayMode) | `NOT VERIFIED` (PlayMode) | **NOT VERIFIED** |
| `newton_shot` | Yes | Partial (`NEW-02` fires during Reveal/Dead) | Harness string only (`env#4,11`) | **No** (`NEW-02` extra shots on Reveal/Dead) | Partial (`LOG-004` + harness legacy string) | **FAIL** |
| `newton_lock` | Yes | Yes (`Observer:1039-1059`) | Harness string only (`env#4,11`) | `NOT VERIFIED` (PlayMode) | Harness string mismatch | **NOT VERIFIED** |
| `newton_complete` | Yes | Partial (`LOG-004` `NewtonK` 6/7 vs `k=5`) | Yes (`env#4,11`) | Yes | **No** (`LOG-004`: L01 `k=5` in `newton_complete` vs `6` in `result`) | **FAIL** |
| `pause` | Yes | Yes (`Observer:371-378`, `TrackingRunner:151`) | Yes (`env#6,9`) | Yes | Yes (`menu`; focus_lost caveat) | **PASS** |
| `resume` | Yes | Partial (`LOG-007` quit from pause) | Yes (`env#6,9`) | **No** (`LOG-007` unexpected on `L02` quit) | **No** (`LOG-005` `4.5s` -> `"0"`) | **FAIL** |
| `newton_quiz_show` | Yes | Yes (`Observer:1123-1142`) | Yes (`env#5,11`) | Yes | Yes (`GREEN\|550\|...`, `BLUE\|470\|...`) | **PASS** |
| `newton_quiz_answer` | Yes | Yes (`Observer:1144-1198`) | Yes (`env#5,11`) | Yes | Yes (`bingo`, `retry_allowed`, `failed_reset`) | **PASS** |
| *`PlayerState.Stuck` (Non-Event)* | No | None (Intentionally excluded; `Stuck != Dead`) | None | Yes (`0`) | N/A | **PASS** |

---

## B. Missing Instrumentation

| Required Event | Gameplay Execution Path | Source Location | Missing Logging Operation | Evidence |
|---|---|---|---|---|
| `jump_land` | Buffered consecutive jump (`jumpBufferTimer > 0` triggers next `canExecuteJump` on landing tick before `LateUpdate()`) | `PlayerController.cs:378,402-415`; `ContrastTelemetryObserver.cs:588-607` | Observer overwrites `HasActiveJump` / `ActiveJumpId` on `newJumps > 0` without flushing `jump_land` for prior jump | **`NEW-01`**: `if (newJumps > 0)` unconditionally overwrites line `593`; `jump_land` is inside `else if` at line `598` |
| `checkpoint_reached`, `player_death`, `respawn`, `level_track (retry)` | Host or build disabling `Debug.unityLogger.logEnabled` (silences `Debug.Log` prefixes) | `LevelLoader.cs:500`; `GameManager.cs:743,813`; `ContrastTelemetryObserver.cs:397-427` | Direct C# event (`Action`) instead of `Application.logMessageReceived` text scraping | **`LOG-002`**: `ObserveRuntimeLog` parses `"[FLOW][AUTO_RESPAWN]"`, `"[FLOW][RESTART]"`, `"[CHECKPOINT] reached"` |

---

## C. Missing Actual Records

| Expected Occurrence | Expected Record | Actual Record | Independent Evidence | Result |
|---|---|---|---|---|
| `phase_tune`, `phase_switch`, `phase_pass`, `phase_blocked`, `jump_fail`, `player_death`, `collectible_seen`, `collectible_pickup`, `newton_rail_enter` (`9` contract sub-event types) | Valid D51 `events[]` records during real gameplay | **`NONE` (`0` occurrences in `12_ACTUAL_LOG.jsonl`; `0` SDK lines in historical `Player.log`)** | [unity_editmode.log](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Logging_Audit/evidence/runtime/unity_editmode.log) (`UNITY_EXIT_CODE=1` license error); [revalidation_metrics.json](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Log_Mapping_Audit/scripts/revalidation_metrics.json) | **NOT VERIFIED (Live PlayMode Blocked)** |
| Authentic D51 payloads for `checkpoint_reached`, `jump_land`, `respawn`, `newton_enter`, `newton_shot`, `newton_lock` (`6` contract sub-event types) | Contract pipe-syntax computed from Unity physics/markers | Legacy synthetic harness strings (`cp_1\|1`, `1\|pl_mid\|0.62\|0`, `void\|cp_1\|1.2`, etc.) | [04_EVENT_OCCURRENCE_COMPARISON.csv](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Log_Mapping_Audit/04_EVENT_OCCURRENCE_COMPARISON.csv) | **NOT VERIFIED IN UNITY PLAYMODE** |

---

## D. Incorrect Actual Records

| Event | Field | Expected | Actual | Source Location | Log Reference |
|---|---|---|---|---|---|
| `resume` (S1 L01) | `value` (`pause_duration`) | `"4.5"` | `"0"` | `LevelTracker.cs:155,169` (`float` cast on `UtcNowMs/1000.0`) | `12_ACTUAL_LOG.jsonl:env#6` |
| `resume` (S2 L02) | `events[]` on `quit_level` | `0` `resume` events when quitting from pause | Unexpected `{"event_name":"resume","value":"0"}` emitted | `ContrastTelemetryObserver.cs:434-438` | `12_ACTUAL_LOG.jsonl:env#9` |
| `newton_enter` / `newton_complete` / `result.newton_k` | `newton_k` (`L01`, `L03`) | Consistent `k` (`6` for L01, `7` for L03) across controller and D55 result | Controller sub-events report `k=5`; `result.newton_k` reports `6` (L01) and `7` (L03) | `EasyNewtonFinaleController.cs:35,355` vs `LevelSessionMetrics.cs:430` | `12_ACTUAL_LOG.jsonl:env#4,6,11,12` |
| `newton_shot` | Trigger cardinality | `0` shots emitted during `Reveal` or `Dead` | `markEventSequence++` increments before `Reveal`/`Dead` return guards (`NEW-02`) | `EasyNewtonFinaleController.cs:1710-1728`; `ContrastTelemetryObserver.cs:961` | Static code defect (`PlayMode NOT VERIFIED`) |
| `session_track` / `level_track` (Host Mode) | `user_id` | Preserve host-initialized `Metadata.UserId` | `TrackingLog.SetUserId(effectiveUser)` unconditionally overwrites pre-initialized host `UserId` (`NEW-03`) | `ContrastTelemetryObserver.cs:1367-1372` | Static code defect (`Host NOT VERIFIED`) |

---

## E. Host-Provided Fields

| Field | Ownership Evidence | Expected Source | Standalone Status | Integrated Status |
|---|---|---|---|---|
| `user_id` / `user` | `ContrastTelemetryObserver.cs:1290-1305,1362,1369`; `TrackingPayloadBuilder.cs:231,238` | Host SDK initialization or local `PlayerPrefs` (`player_<8hex>`) | `PASS` (generated locally) | **FAIL (`NEW-03` overwritten at line `1369`)** |
| `user_name` | Optional (absent from `Mọi Event (Metadata)` contract); `TrackingPayloadBuilder.cs:239-242` | Host `cfg.UserName` / `SetUserName()` | Omitted (not required) | Preserved if host pre-initializes SDK (`Host NOT VERIFIED`) |
| `session_id` | `Observer.cs:1365,1371`; `SessionTracker` | Host pre-initialized session or SDK UUID | `PASS` (`a58e67f3731b`) | Preserved at `Observer:1371` (`Host NOT VERIFIED`) |
| `collection` (`"B1Quang"`), `game_id` (`"physic_game"`), `game_version`, `build_id` | `TelemetrySettings.asset`; `Observer.cs:1338-1356` | Host/Asset config | `PASS` (`collection="B1Quang"`, `game_id="physic_game"`) | Preserved if host initializes first (`Host NOT VERIFIED`) |
| `country`, `CustomMetadata` | `TrackingEngine.cs:82-100`; `TrackingPayloadBuilder.cs:254-263` | Host `SetCountry` / `SetCustomMetadata` | Empty by default | Preserved (`Host NOT VERIFIED`) |

---

## F. Final Statistics

| Metric | Value | Numerator / Denominator | Scope & Evidence Source |
|---|---|---|---|
| Total required gameplay event types | `24` | `4` envelopes + `20` nested sub-events | `Form_Log_game_hóa_(2).xlsx` & `Mapping_Contrast - bài 1` |
| Total correctly mapped event types (static) | `12` | `12 / 24` (`50.0%`) | `02_GAMEPLAY_TO_LOG_MAPPING.md` (`PASS` rows) |
| Total partially mapped event types (static) | `12` | `12 / 24` (`50.0%`) | `02_GAMEPLAY_TO_LOG_MAPPING.md` (`NEW-01`, `NEW-02`, `NEW-03`, `LOG-002`, `LOG-004`, `LOG-005`, `LOG-007`) |
| Total missing required event types | `0` | `0 / 24` (`0.0%`) | All `24` contract types have code hooks |
| Total expected logical event occurrences (prev harness timeline) | `33` | `33` items (`10` lifecycle + `23` sub-events) | `Contrast_Logging_Audit/11_EXPECTED_LOG.jsonl` |
| Total actual logical event occurrences (`12_ACTUAL_LOG.jsonl`) | `34` | `10` lifecycle + `24` deduplicated sub-events (`15` envelopes total) | [revalidation_metrics.json](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Log_Mapping_Audit/scripts/revalidation_metrics.json) |
| Total uniquely matched occurrences (prev timeline) | `33` | `33 / 33` (`0` occurrences reused; `5` valid contract subs, `6` legacy harness subs, `3` non-contract names) | [04_EVENT_OCCURRENCE_COMPARISON.csv](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Log_Mapping_Audit/04_EVENT_OCCURRENCE_COMPARISON.csv) |
| Total missing occurrences (`12_ACTUAL_LOG.jsonl` vs 20-sub-event contract) | `9` event types absent | `9 / 20` real contract sub-events have `0` runtime records | [revalidation_metrics.json](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Log_Mapping_Audit/scripts/revalidation_metrics.json) (`PlayMode` blocked) |
| Total incorrect occurrences (`12_ACTUAL_LOG.jsonl` contract-syntax records) | `4` (plus `6` legacy harness subs) | `4 / 11` valid-syntax sub-events + `1 / 10` lifecycle (`newton_k=6` vs `5` in `result`) | `env#4,6,9,11,12` (`LOG-004`, `LOG-005`, `LOG-007`) |
| Total duplicate occurrences | `0` | `0 / 34` (`end.events` snapshot is valid contract behavior) | `Contrast_Logging_Audit/16_DUPLICATE_EVENTS.csv` |
| Total unexpected occurrences | `1` (plus `4` invented harness sub-events) | `1` (`L02` `resume` at `env#9`) + `4` non-contract harness (`jump` x2, `color_switch`, `phase_complete`) | [04_EVENT_OCCURRENCE_COMPARISON.csv](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Log_Mapping_Audit/04_EVENT_OCCURRENCE_COMPARISON.csv) |
| Gameplay payload accuracy (valid-syntax sub-events in `12_ACTUAL_LOG.jsonl`) | `63.6%` (`7 / 11`) | `7 / 11` (`newton_quiz_show` x2, `newton_quiz_answer` x3, `pause` x2) | Excludes synthetic harness strings & `user_name` |
| Gameplay field accuracy (`05_FIELD_LEVEL_COMPARISON.csv`) | `45.5%` overall (`60.0%` tested) | `15 / 33` Contrast fields `PASS` (`8` `NOT VERIFIED` PlayMode; `10` Fail/Mismatch/HarnessGap) | [05_FIELD_LEVEL_COMPARISON.csv](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Log_Mapping_Audit/05_FIELD_LEVEL_COMPARISON.csv) |
| Event occurrence completeness (20 Contract sub-events tested in `12_ACTUAL_LOG.jsonl`) | `25.0%` strict / `55.0%` named | `5 / 20` valid syntax; `11 / 20` named in `12_ACTUAL_LOG.jsonl` (`PlayMode = NOT VERIFIED`) | [revalidation_metrics.json](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Log_Mapping_Audit/scripts/revalidation_metrics.json) |
| Full schema compliance | `NOT VERIFIED` | Live PlayMode + Host Container + Prod Server blocked/unavailable | `unity_editmode.log` (`UNITY_EXIT_CODE=1`) |
| Host metadata verification status | `PARTIAL PASS` | `5 / 6` host groups preserved; `user_id` overwritten (`NEW-03`) | [08_HOST_PROVIDED_FIELDS.md](file:///y:/Contrast/My%20project/Sperush_Contrast/Contrast_Log_Mapping_Audit/08_HOST_PROVIDED_FIELDS.md) |

---

## G. Final Verdict

1. **Are all required gameplay events mapped to logging operations?** — **PARTIAL PASS** *(All `24` contract types have source mappings, but `12 / 24` suffer conditional defects: `NEW-01` drops `jump_land` on buffered re-jump, `NEW-02` fires false `newton_shot`, `LOG-002` depends on `Debug.Log`, `LOG-007` emits `resume` on quit from pause).*
2. **Does every actual log record correspond to valid gameplay logic?** — **FAIL** *(`L02` quit from pause emits an invalid `resume` record [`LOG-007`]; `AttemptCapture` increments sequence on `Reveal`/`Dead` [`NEW-02`]; previous harness injected 3 non-contract sub-events).*
3. **Does the logical event mapping satisfy the required one-to-one cardinality or documented aggregation contract?** — **FAIL** *(`0` duplicates and legitimate `end.events` aggregation, **but** `NEW-01` drops `jump_land` [1:0], `NEW-02` over-emits `newton_shot` [0:1], and `LOG-007` emits spurious `resume` [0:1]).*
4. **Are the actual gameplay log payloads correct?** — **FAIL** *(`LOG-005` truncates `4.5s` `resume` duration to `"0"`; `LOG-004` clamps Newton `k=6/7` to `5` in physics while `result.newton_k` records `6/7`; `6` sub-event types only have synthetic harness values in `12_ACTUAL_LOG.jsonl`).*
5. **Are any required logs missing?** — **PARTIAL PASS / NOT VERIFIED** *(`0` uninstrumented event types statically, `NEW-01` drops `jump_land` conditionally, and `9` of `20` D51 sub-event types have `0` runtime log records because live Unity PlayMode is unverified).*
6. **Are any actual logs duplicated or incorrectly generated?** — **FAIL** *(`0` duplicates, **but** incorrectly generated records confirmed: `LOG-005`, `LOG-007`, `LOG-004`, and static `NEW-02`).*
7. **Which fields are inherited from the host game?** — **PARTIAL PASS (`user_id`, `user`, `user_name` [optional], `game_id`, `collection`, `game_version`, `build_id`, `country`, `CustomMetadata`, plus optional pre-existing `session_id`)** *(Preserved if host initializes first, EXCEPT `ContrastTelemetryObserver.cs:1369` overwrites host `user_id` [`NEW-03`]).*
8. **Which conclusions remain unverified due to missing runtime or host integration evidence?** — **NOT VERIFIED** *(1. Live Unity PlayMode runtime triggers across `9` D51 sub-events + physics/collider state transitions (`UNITY_EXIT_CODE=1` unactivated license); 2. Actual integrated host container initialization/preservation at runtime; 3. Downstream server reception at `https://bigame.ezwork.vn/logs`).*
