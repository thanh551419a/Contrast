# 03 — Source Code & Actual Log Evidence

All source citations and log records below are verbatim from workspace files on branch `Unity2019` (`b4f9bfd`).

---

## 1. Mandatory Semantic Proof: `PlayerState.Stuck` vs `PlayerState.Dead` (`Revalidating LOG-006`)

### Evidence A — Gameplay Logic (`Assets/Script/Contrast/Player/PlayerController.cs:470-497, 740-763`)
```csharp
470:             if (result.IsStuck)
471:             {
472:                 jumpMotion?.ResetMotion();
473:                 coyoteTimer = 0f;
474:                 State = PlayerState.Stuck;
475:             }
...
489:             float effectiveDeathY = GetEffectiveDeathY();
490:             if (!float.IsNaN(effectiveDeathY) && transform.position.y < effectiveDeathY)
491:             {
...
496:                 Die();
497:             }
```
```csharp
740:         private void Die()
741:         {
...
750:             State = PlayerState.Dead;
...
762:             GameManager.Instance?.OnPlayerDied();
763:         }
```
### Evidence E — Conclusion
`PlayerState.Stuck` is an overlapping collision freeze state; there is **no crush kill mechanism** anywhere in `PlayerController.cs` — `Die()` is only triggered at line `496` when `transform.position.y < effectiveDeathY`. The previous audit's `LOG-006` incorrectly assumed `Stuck` should produce `"crush"` deaths.

---

## 2. Session & Host Identity (`session_track`, `NEW-03`)

### Evidence A & B (`ContrastTelemetryObserver.cs:155, 193-197, 1325-1373`)
```csharp
1356:                 TrackingLog.Initialize(cfg);
...
1362:                 TrackingLog.SetUserId(effectiveUser);
1363:                 ConfigureDefaultIsGameField();
1364:                 TrackingLog.StartSession();
1365:                 sessionId = TrackingLog.SessionId;
1366:             }
1367:             else if (TrackingLog.Engine != null)
1368:             {
1369:                 TrackingLog.SetUserId(effectiveUser);
```
### Evidence C (`TrackingPayloadBuilder.cs:238-242`)
```csharp
238:                 writer.WriteProperty("user_id", meta.UserId ?? string.Empty);
239:                 if (!string.IsNullOrEmpty(meta.UserName))
240:                 {
241:                     writer.WriteProperty("user_name", meta.UserName);
242:                 }
```
### Evidence D (`Contrast_Logging_Audit/12_ACTUAL_LOG.jsonl`, lines 1 & 15)
```json
{"collection":"B1Quang","action":"session_track","game_id":"physic_game","user":"audit_user_001","session_id":"a58e67f3731b","timestamp":1796634000000,"user_id":"audit_user_001","game_version":"1.0.0","build_id":"build_01","platform":"WindowsPlayer","browser":"UnityStandalone","device_model":"AuditWorkstation","os_version":"Microsoft Windows NT 6.2.9200.0","action_name":"start","start_time":1796634000000,"end_time":null,"duration":0}
```
```json
{"collection":"B1Quang","action":"session_track","game_id":"physic_game","user":"audit_user_001","session_id":"a58e67f3731b","timestamp":1796634038000,...,"action_name":"end","start_time":1796634000000,"end_time":1796634038000,"duration":32.5}
```
### Evidence E — Conclusion
Session lifecycle maps cleanly when standalone. However, if a host game pre-initializes `TrackingLog` before Contrast loads, `else if` at line `1369` unconditionally overwrites host `UserId` (`NEW-03`).

---

## 3. Level Lifecycle (`level_track` `start`, `retry`, `in_progress`, `end`, `is_game`)

### Evidence A & B (`ContrastTelemetryObserver.cs:227-231, 353-364, 429-452, 1220-1254`)
```csharp
355:                 ConfigureDefaultIsGameField();
356:                 if (isRetry)
358:                     TrackingLog.RetryLevel(activeLevelId, "normal");
359:                 else
360:                     TrackingLog.StartLevel(activeLevelId, "normal");
```
```csharp
440:             if (string.Equals(actionType, "win", StringComparison.Ordinal) && !metrics.IsGame.HasValue)
441:             {
442:                 metrics.IsGame = false;
443:             }
```
### Evidence D (`Contrast_Logging_Audit/12_ACTUAL_LOG.jsonl`, lines 2, 12, 13, 14)
- `start`: `{"action":"level_track",...,"attemp_id":1,"level_id":"L01",...,"action_name":"start","action_type":null,"lose_reason":null,"level_type":"normal","events":[],"result":{},"is_game":null}`
- `end (lose)`: `{"action":"level_track",...,"attemp_id":1,"level_id":"L03",...,"action_name":"end","action_type":"lose","lose_reason":"quiz_failed",...,"is_game":null}`
- `retry`: `{"action":"level_track",...,"attemp_id":2,"level_id":"L03",...,"action_name":"retry",...,"events":[],"result":{},"is_game":null}`
- `end (quit_app)`: `{"action":"level_track",...,"attemp_id":2,"level_id":"L03",...,"action_name":"end","action_type":"quit_app",...}`
### Evidence E — Conclusion
`level_track` envelopes match spec cardinality (`1` start/retry + `N` 5s deltas + `1` end), with `is_game` defaulting `null` -> `true`/`false`. Restart depends on `[FLOW][RESTART]` (`LOG-002`).

---

## 4. Checkpoints, Death, Respawn (`checkpoint_reached`, `player_death`, `respawn`, `jump_fail`)

### Evidence A (`LevelLoader.cs:495-504`; `GameManager.cs:735-745`)
```csharp
500:                     Debug.Log(
501:                         $"[CHECKPOINT] reached position={CurrentSpawnPosition} " +
502:                         $"color={CurrentSpawnColor} " +
503:                         $"rawColor={marker.RawColor:F2}");
```
```csharp
743:                 Debug.Log("[FLOW][AUTO_RESPAWN] Player died -> automatically respawning at latest checkpoint");
744:                 Retry();
```
### Evidence B & C (`ContrastTelemetryObserver.cs:402-426, 756-851`)
```csharp
402:             if (message.StartsWith("[FLOW][AUTO_RESPAWN]", StringComparison.Ordinal))
...
421:             else if (message.StartsWith("[CHECKPOINT] reached", StringComparison.Ordinal))
```
```csharp
780:             RecordSubEvent("checkpoint_reached", $"{newCpId}|{prevCpId}|{cpIndex}");
809:             RecordSubEvent("jump_fail", $"{metrics.ActiveJumpId}|{ContrastSpecMapping.FormatFloat(metrics.JumpAirTimeSec, 2)}|{cause}");
822:             RecordSubEvent("player_death", $"{deathId}|{cause}|{metrics.LastCheckpointId}|...");
848:             RecordSubEvent("respawn", $"{deathId}|{metrics.LastCheckpointId}|...");
```
### Evidence D (`12_ACTUAL_LOG.jsonl`, env#3)
- `checkpoint_reached`: `{"event_name":"checkpoint_reached","value":"cp_1|1","time_tick":0.5}` *(synthetic legacy harness string; Unity PlayMode NOT VERIFIED)*
- `respawn`: `{"event_name":"respawn","value":"void|cp_1|1.2","time_tick":0.5}` *(synthetic legacy harness string)*
- `player_death`, `jump_fail`: **`NOT FOUND IN ACTUAL LOG`** *(0 records in `12_ACTUAL_LOG.jsonl`)*.
### Evidence E — Conclusion
Code value formats match D51, but runtime relies on `Debug.Log` scraping (`LOG-002`) — disabling `Debug.unityLogger.logEnabled` breaks `checkpoint_reached` and death/respawn pairing.

---

## 5. Jump & Platform Phase Mechanics (`jump_land`, `phase_tune`, `phase_switch`, `phase_pass`, `phase_blocked`)

### Evidence A & B (`PlayerController.cs:402-415`; `ContrastTelemetryObserver.cs:502-545, 588-607, 668-737`)
```csharp
406:             if (canExecuteJump)
407:             {
408:                 jumpMotion?.RequestJump();
411:                 isGrounded = false;
414:                 TotalJumpsExecuted++;
417:             }
```
```csharp
588:             if (newJumps > 0)
589:             {
590:                 metrics.TotalJumps += newJumps;
591:                 metrics.HasActiveJump = true;
592:                 metrics.ActiveJumpNumber = metrics.TotalJumps;
593:                 metrics.ActiveJumpId = $"J{metrics.ActiveJumpNumber}";
...
597:             }
598:             else if (metrics.HasActiveJump && pc.IsGrounded && metrics.JumpAirTimeSec > 0.01f)
599:             {
603:                 RecordSubEvent("jump_land", $"{metrics.ActiveJumpId}|...");
606:                 metrics.HasActiveJump = false;
607:             }
```
### Evidence D
- `phase_tune`, `phase_switch`, `phase_pass`, `phase_blocked`: **`NOT FOUND IN ACTUAL LOG`**.
- `jump_land`: `{"event_name":"jump_land","value":"1|pl_mid|0.62|0","time_tick":0.5}` (`env#3`, harness string; PlayMode unverified).
### Evidence E — Conclusion
`NEW-01`: If jump #1 lands and jump #2 fires via `jumpBufferTimer` before `LateUpdate()`, `newJumps == 1` triggers line `588` and overwrites `HasActiveJump`/`ActiveJumpId` without emitting `jump_land` for jump #1.

---

## 6. Collectibles (`collectible_seen`, `collectible_pickup`)

### Evidence A & B (`LevelMarker.cs:243-248`; `ContrastTelemetryObserver.cs:870-924`)
```csharp
243:             collected = true;
244:             CollectedCount++;
248:             OnCollected?.Invoke(this);
```
```csharp
895:             RecordSubEvent("collectible_seen", $"{colId}|{metrics.LastCheckpointId}");
923:             RecordSubEvent("collectible_pickup", $"{colId}|{metrics.LastCheckpointId}|{metrics.CollectibleOwnedIds.Count}");
```
### Evidence D & E
- Both events **`NOT FOUND IN ACTUAL LOG`** (`PlayMode` blocked). Code-to-contract mapping is clean and uses direct `Action<QuangDiemItem>` event (`CollectibleOwnedStartIds` preserved across reload).

---

## 7. Newton Orbit Finale & Color Quiz (`newton_enter`, `newton_rail_enter`, `newton_shot`, `newton_lock`, `newton_complete`, `newton_quiz_show`, `newton_quiz_answer`)

### Evidence A, B & C (`EasyNewtonFinaleController.cs:35,353-356,1710-1728,2101,2308,2368`; `ContrastTelemetryObserver.cs:950-1198`; `LevelSessionMetrics.cs:430`)
```csharp
35:         public const int MaxFringeOrderK = 5;
355:         fringeOrderK = Mathf.Clamp(rawK, 1, MaxFringeOrderK);
```
```csharp
1710:         public void AttemptCapture()
1711:         {
1712:             markEventSequence++;
...
1716:             if (CurrentStep >= NewtonFinaleStep.Reveal) return;
1723:             if (player == null || player.State == PlayerState.Dead) return;
```
### Evidence D (`12_ACTUAL_LOG.jsonl`, env#4, env#5, env#11)
- `newton_complete` (L01): `{"event_name":"newton_complete","value":"3|5|2.805|0.492|550|8.0","time_tick":6.5}` while `result` has `"newton_k":6`!
- `newton_quiz_show` (L01): `{"event_name":"newton_quiz_show","value":"GREEN|550|WHITE,GREEN,ULTRAVIOLET,ORANGE","time_tick":11.5}`
- `newton_quiz_answer` (L03): `{"event_name":"newton_quiz_answer","value":"1|VIOLET|BLUE|470|0|1.80|retry_allowed"}`, `{"event_name":"newton_quiz_answer","value":"2|INDIGO|BLUE|470|0|1.20|failed_reset"}`
- `newton_rail_enter`: **`NOT FOUND IN ACTUAL LOG`**.
### Evidence E — Conclusion
- `newton_quiz_show` & `newton_quiz_answer`: **Exact 1:1 gameplay-to-log match**.
- `LOG-004`: `LevelSessionMetrics` reads unclamped `k=6/7` from JSON while `EasyNewtonFinaleController` computes `B_mm`, `b_mm`, `lambda_nm` with `k=5`.
- `NEW-02`: `AttemptCapture()` increments `markEventSequence++` on line `1712` BEFORE lines `1716`/`1723`, emitting false `newton_shot` records on `X` press during `Reveal` or `Dead`.

---

## 8. Pause & Resume (`pause`, `resume`)

### Evidence A, B & C (`ContrastTelemetryObserver.cs:371-384, 434-438`; `LevelTracker.cs:155, 169`; `TrackingEngine.cs:148-155`)
```csharp
434:             if (isMenuPaused && TrackingLog.IsInitialized)
435:             {
436:                 isMenuPaused = false;
437:                 TrackingLog.ResumeLevel();
438:             }
```
```csharp
155:             _pauseStartedAtActiveSec = (float)(_clock.UtcNowMs / 1000.0);
169:             float pauseDuration = Math.Max(0f, (float)(_clock.UtcNowMs / 1000.0) - _pauseStartedAtActiveSec);
```
### Evidence D (`12_ACTUAL_LOG.jsonl`, env#6 & env#9)
- L01 `env#6`: `{"event_name":"pause","value":"menu","time_tick":16.5}`, `{"event_name":"resume","value":"0","time_tick":16.5}` *(after `4.5s` wait -> `LOG-005`)*
- L02 `env#9` (`quit_level` from pause): `{"event_name":"pause","value":"menu","time_tick":5}`, `{"event_name":"resume","value":"0","time_tick":5}` *(`LOG-007` unexpected resume on quit!)*
### Evidence E — Conclusion
Both `LOG-005` (float32 truncation zeroing `pause_duration`) and `LOG-007` (unwanted `resume` on `quit_level` / `Restart` from pause) are proven verbatim in source code and actual log payloads.
