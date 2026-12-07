# Live Unity MCP PlayMode Telemetry Verification (`physic_game` / `B1Quang`)

- **Môi trường kiểm thử thực tế**: Unity Editor `2019.4.40f1` điều khiển trực tiếp qua `unity-mcp-2019` (`v0.3.1`, `http://127.0.0.1:6500/mcp`).
- **Phiên bản SDK**: OpenUPM `com.trackinglog.sdk@1.4.0` nguyên bản trong `Library/PackageCache/com.trackinglog.sdk@1.4.0` (**không sửa 1 dòng nào trong SDK**).
- **An toàn mạng**: Bật `TelemetryConfig.SuppressNetworkInTests = true` ở `BeforeSceneLoad` -> **0 request** gửi lên production `https://bigame.ezwork.vn/logs`; thu toàn bộ payload JSON thật từ `TrackingLog.Engine.OnPayloadCaptured` vào `Contrast_Log_Mapping_Audit/live_playmode_capture.jsonl`.
- **Unity EditMode Tests (MCP `run_tests`)**: `9/9 Passed`, `0 Failed` (`3.56s`).
- **Unity Console sau khi test & dọn file tạm**: `0 errors`, `0 warnings`.

---

## 1. Tổng hợp Lifecycle Envelopes (4/4 nhóm sự kiện đạt)

Tổng cộng thu được **17 JSON payloads** trong `live_playmode_capture.jsonl` cho kịch bản chơi thử cả 3 màn **L01 → L02 → L03**:

| # | `action` | `action_name` | `level_id` | `attempt_id` | `action_type` / `lose_reason` | `is_game` | `duration` (s) | `events` | `result` keys | Kiểm tra |
|---:|---|---|---:|---|---|---|---:|---:|---:|---|
| 00 | `session_track` | `start` | — | — | `null` / `null` | *(vắng)* | 0 | — | — | PASS |
| 01 | `level_track` | `start` | `L01` | 1 | `null` / `null` | `false` | 0 | 0 | 0 (`{}`) | PASS |
| 02 | `level_track` | `in_progress` | `L01` | 1 | `null` / `null` | `true` | 5.001 | 21 (delta) | 37 | PASS |
| 03 | `level_track` | `in_progress` | `L01` | 1 | `null` / `null` | `true` | 10.003 | 14 (delta) | 37 | PASS |
| 04 | `level_track` | `in_progress` | `L01` | 1 | `null` / `null` | `true` | 15.007 | 5 (delta) | 37 | PASS |
| 05 | `level_track` | `end` | `L01` | 1 | `win` / `null` | `true` | 15.174 | 40 (tổng) | 37 | PASS |
| 06 | `level_track` | `start` | `L02` | 1 | `null` / `null` | `false` | 0 | 0 | 0 (`{}`) | PASS |
| 07 | `level_track` | `end` | `L02` | 1 | `quit_level` / `null` | `false` | 0.563 | 1 | 37 | PASS |
| 08 | `level_track` | `start` | `L03` | 1 | `null` / `null` | `false` | 0 | 0 | 0 (`{}`) | PASS |
| 09–12 | `level_track` | `in_progress` | `L03` | 1 | `null` / `null` | `true` | 5.001 → 20.003 | 8, 3, 0, 3 | 37 | PASS |
| 13 | `level_track` | `end` | `L03` | 1 | `lose` / `quiz_failed` | `true` | 20.991 | 17 (tổng) | 37 | PASS |
| 14 | `level_track` | `retry` | `L03` | 2 | `null` / `null` | `false` | 0 | 0 | 0 (`{}`) | PASS |
| 15 | `level_track` | `end` | `L03` | 2 | `quit_app` / `null` | `false` | 2.777 | 0 | 37 | PASS |
| 16 | `session_track` | `end` | — | — | `null` / `null` | *(vắng)* | 48.125 | — | — | PASS |

- **Metadata chung (10/10 trường bắt buộc theo Form)**: Đủ `session_id`, `user_id`, `timestamp`, `game_id="physic_game"`, `collection="B1Quang"`, `game_version`, `build_id`, `platform="Windows"`, `browser`, `device_model`, `os_version` trên tất cả 17/17 payloads (`missing_meta=[]`).

---

## 2. Kiểm tra đầy đủ 20 Sub-Events D51 (`events[]` = 20/20 PASS)

| # | `event_name` | Số lần ghi (trong capture) | Ví dụ `value` thực tế từ PlayMode | Trạng thái |
|---:|---|---:|---|---|
| 1 | `checkpoint_reached` | 2 | `CP1\|CP0\|1` | PASS |
| 2 | `phase_tune` | 12 | `BRIGHT\|DARK\|0\|3.452\|1.26\|right` | PASS |
| 3 | `phase_switch` | 12 | `TUNING\|DARK\|2.174\|0.216\|1` | PASS |
| 4 | `phase_pass` | 4 | `L01_START_FLOOR_BLACK\|BLACK\|DARK\|2.174\|0.216\|-552\|940.1\|down` | PASS |
| 5 | `phase_blocked` | 4 | `...\|phase_mismatch\|y` và `...\|phase_mismatch\|x` | PASS |
| 6 | `jump_land` | 6 | `J2\|L01_MID_FLOOR_BLACK\|L01_MID_FLOOR_BLACK\|0.98\|BRIGHT\|BRIGHT`, `J3\|...\|0.61\|...` | PASS |
| 7 | `jump_fail` | 2 | `J4\|0.14\|void` | PASS |
| 8 | `player_death` | 2 | `D01\|void\|CP1\|649.5\|1589.8\|0\|1\|BRIGHT\|L01_MID_FLOOR_BLACK\|null\|null` | PASS |
| 9 | `respawn` | 2 | `D01\|CP1\|0\|1\|BRIGHT\|null\|0.01` | PASS |
| 10 | `collectible_seen` | 6 | `item_mvnivvcv_2\|CP1`, `item_mvnivkti_1\|CP1` | PASS |
| 11 | `collectible_pickup` | 2 | `item_mvnivvcv_2\|CP1\|1` | PASS |
| 12 | `newton_enter` | 4 | L01: `3\|5\|auto\|CP1\|4.72` ; L03: `2\|5\|auto\|CP0\|0.06` | PASS |
| 13 | `newton_rail_enter` | 12 | `K\|K\|WHITE\|6.222\|1`, `I\|I\|GRAY\|2.99\|1`, `KP\|K\|WHITE\|6.159\|1` | PASS |
| 14 | `newton_shot` | 14 | `K\|null\|K\|null\|null\|null\|not_on_rail`, `K\|K\|K\|6.212\|null\|null\|locked`, `I\|I\|I\|3.04\|11.6\|48\|locked` | PASS |
| 15 | `newton_lock` | 12 | `K\|K\|5625.7\|623.8\|6.212\|null\|null`, `I\|I\|4754.9\|686.2\|6.212\|11.6\|76` | PASS |
| 16 | `newton_complete` | 4 | L01: `3\|5\|2.721\|0.346\|550\|5.42` ; L03: `2\|5\|2.314\|0.521\|470\|16.8` | PASS |
| 17 | `pause` | 3 | `menu` (L01 & L02) | PASS |
| 18 | `resume` | 2 | `2.054` (L01 sau pause `2.05s`) | PASS |
| 19 | `newton_quiz_show` | 3 | L01: `GREEN\|550\|YELLOW,MAGENTA,BROWN,GREEN` ; L03: `BLUE\|470\|BLACK,WHITE,BLUE,ORANGE` | PASS |
| 20 | `newton_quiz_answer` | 4 | L01: `1\|GREEN\|GREEN\|550\|1\|0.46\|bingo` ; L03: `1\|...\|retry_allowed`, `2\|...\|failed_reset` | PASS |

*(Không phát sinh sub-event thừa/sai tên nào; `Extra/unexpected sub-events: []`, `Missing required sub-events: []`.)*

---

## 3. Schema D55 `result` (37/37 trường đầy đủ & phân biệt hoa-thường)

Toàn bộ các gói `in_progress` và `end` đều chứa đủ **37/37 khóa** (`missing=[]`, `extra=[]`), bao gồm cả cặp phân biệt hoa-thường `newton_B_mm` (`2.721`) và `newton_b_mm` (`0.346`).

---

## 4. Kiểm tra Nghiệp vụ & 3 Lỗi Thật Phát Hiện + Đã Sửa Trong Quá Trình PlayMode

### Các kiểm tra hồi quy đạt 100%
- `Stuck != Dead`: `STUCK_OBSERVED=True`, `STUCK_DEATH_DELTA=0` (kẹt pha KHÔNG phát sinh `player_death` / `respawn`).
- `LOG-004`: `newton_i=3`, `newton_k=5` khớp đúng runtime L01 (`FringeOrderK` đã clamp `5`); L03 `newton_i=2`, `newton_k=5`.
- `LOG-005`: `resume` ở L01 ghi `2.054` giây khi pause `2.05s` (SDK 1.4.0 hết lỗi `0.0`).
- `LOG-007`: L02 thoát màn từ Pause (`OpenInGameMenu` → `ReturnFromGameplay`) chỉ ghi `pause` (`1`), **0** `resume`, `action_type="quit_level"`.
- `NEW-01`: Nhảy liên tiếp có jump-buffer (`J2` → `J3`) đều ghi đủ cả `jump_land` cho từng cú nhảy.
- `NEW-02`: Bấm `AttemptCapture()` trong giai đoạn `Reveal` (L01) **không** tạo thêm `newton_shot` hay `newton_wrong_shot_count` (tổng L01: `4` shots = 1 `not_on_rail` + 3 `locked`).

### 3 lỗi thật phát hiện nhờ chạy PlayMode MCP & đã vá sạch (chỉ sửa code game trong `Assets/Script/Contrast/`)
1. **`LOG-NEW-04` — Lỗi `Restart()` tạo attempt ảo & Newton cũ (`ContrastTelemetryObserver.cs`)**: Khi gọi `GameManager.Restart()` ở L03, `HandleLevelRestartRequested()` xóa `observedLevelData = null` ngay trong frame gọi trước khi `RestartRoutine()` chạy xong 1 frame `GameState.Loading` và gọi `BuildRuntimeLevel(newData)`, làm `LateUpdate()` trong lúc `Loading` khởi tạo nhầm `attempt_id=2` trên dữ liệu cũ (gửi kèm `newton_enter`/`newton_complete` ảo) rồi đóng ngay bằng `quit_level` (`0.021s`) và nhảy sang `attempt_id=3`. Đã sửa bằng cách chặn `OnNewLevelObserved` khi `curState == GameState.Loading` và chỉ gọi `ObserveNewtonFinale` khi `curState == GameState.Playing`. Lần chạy lại cho chuỗi sạch `L03 att=1 lose(quiz_failed)` → `L03 att=2 retry` → `L03 att=2 quit_app`.
2. **`LOG-NEW-05` — Lỗi không ghi `phase_blocked` theo trục Y (`PlayerController.cs` & `ContrastTelemetryObserver.cs`)**: `PlayerJumpMotion.NotifyCeilingBlocked()` reset `verticalVelocity = 0f` ngay trong `ProcessUpdate()`, khiến `LateUpdate()` đọc `CurrentVerticalVelocity > 0.05f` luôn sai khi chạm trần. Đã thêm cờ đọc `BlockedXThisFrame` / `CeilingBlockedThisFrame` trên `PlayerController` (reset đầu `ProcessUpdate`, không đụng logic vật lý); lần chạy lại ghi nhận cả `phase_blocked` `...|y` lẫn `...|x`.
3. **`LOG-NEW-06` — Lỗi ghi thừa `newton_rail_enter` sau khi đã `newton_complete` (`ContrastTelemetryObserver.cs`)**: Trong giai đoạn `Reveal`, player vẫn đang đứng trên `PlatformK` nên `SampleActiveGameplayFrame` phát thêm 1 `newton_rail_enter` (`KP`). Đã thêm điều kiện `newton.CurrentStep < NewtonFinaleStep.Reveal`, triệt tiêu hoàn toàn event thừa này.

---

## 5. Điểm khác biệt thuộc về OpenUPM SDK `1.4.0` nguyên bản (so với Excel Form)

Vì giữ nguyên `com.trackinglog.sdk@1.4.0` không chỉnh sửa theo đúng yêu cầu:
1. Tên khóa JSON trong SDK `1.4.0` là **`attempt_id`** (chính tả đúng tiếng Anh), khác với ghi chú `attemp_id` trong sheet Excel.
2. `level_track` (`start` / `retry`) và `quit_level`/`quit_app` khi chưa chơi gửi **`is_game: false`** (kiểu `bool` trong SDK `1.4.0`), thay vì `null` như mô tả bảng Excel; `session_track` vẫn không mang trường `is_game`.
3. `level_track` (`in_progress`) trong SDK `1.4.0` điền **`end_time` là timestamp thời điểm gửi** thay vì `null`.
4. SDK `1.4.0` gửi thêm khóa chuẩn của SDK gồm `type: 0` và `user` (song song `user_id`); `browser` là `""` trên Windows Standalone/Editor.
