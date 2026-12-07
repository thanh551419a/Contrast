# 01 — Architecture and Data Flow Discovery

## 1. Actual Repository Architecture
Static and build inspection confirms `Sperush_Contrast` is a **pure managed C# Unity `2019.4.40f1` 2D puzzle platformer**:
- **C++ ECS Simulation Core**: **NOT APPLICABLE** (none present).
- **Native C++ DLL / ABI Integration**: **NOT APPLICABLE** (no custom native simulation DLLs in repository; standard Unity Engine managed bindings + `WebGL` `.jslib` bridge only).
- **Multiplayer / Replication**: **NOT APPLICABLE** (single-player client).

## 2. Actual Telemetry Pipeline

```mermaid
flowchart LR
    GM["GameManager / LevelLoader / PlayerController / EasyNewtonFinaleController"] -->|"GameState changes, Quiz events, Debug.Log([FLOW]/[CHECKPOINT])"| OBS["ContrastTelemetryObserver (MonoBehaviour Singleton)"]
    OBS -->|"Update/LateUpdate polling + RecordSubEvent"| GATE["TelemetryConfig / TelemetrySettings.IsActionAllowed()"]
    GATE -->|"Metrics + sub-events"| SDK["TrackingLog (Static Facade) -> TrackingEngine"]
    SDK -->|"TrackingPayloadBuilder + TrackingJsonWriter"| Q["LogDispatchQueue (In-Memory + FileLogQueueStorage)"]
    Q -->|"UnityWebRequest POST"| HTTP["HttpLogTransport -> https://bigame.ezwork.vn/logs"]
    HTTP -.->|"Audit Isolation Replacement"| MOCK["NetHttpAuditTransport -> MockTelemetryServer (127.0.0.1:18924)"]
    Q -->|"FileLogTransport (Disabled in Prod Asset)"| FILE["sdk_file_transport.jsonl"]
```

## 3. Component Inventory
1. **Gameplay Producers** (`Assets/Script/Contrast/`):
   - `Core/GameManager.cs`: Drives `GameState` transitions (`Playing`, `Paused`, `Won`, `GameOver`, `MainMenu`, `LevelSelect`, `Editing`) and logs `[FLOW][RESTART]` / `[FLOW][AUTO_RESPAWN]`.
   - `Player/PlayerController.cs`: Movement, jumps, phase tuning, death (`Die()`), `logFlow = true` default.
   - `Player/Input/PlayerInput.cs`: Keyboard + touch adapter input, `logInput = true` default.
   - `Level/EasyNewtonFinaleController.cs`: Orbit ring finale (`MaxFringeOrderK = 5`), `OnQuizShown`, `OnQuizAnswered`.
   - `Color/OpticalColorCatalog.cs`: 18-entry spectral color catalog SSOT (`GREEN` 550nm, `RED` 650nm, `BLUE` 470nm, etc.).
2. **Telemetry Adapter** (`Assets/Script/Contrast/Telemetry/`):
   - `ContrastTelemetryObserver.cs`: Auto-created via `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`; owns `LevelSessionMetrics` (`BuildResultDictionary()`), hooks `Application.logMessageReceived`, subscribes to quiz events, polls player state in `LateUpdate`, initializes `TrackingLog`.
   - `TelemetrySettings.cs` + `Assets/Resources/TelemetrySettings.asset`: Endpoint `https://bigame.ezwork.vn/logs`, `gameId: physic_game`, `collection: B1Quang`, `enabled: 1`.
   - `TelemetryEvent.cs`: `TelemetryConfig` static facade + dead/unused `TelemetryEvent` JSON builder class.
3. **Logging SDK (`Packages/com.trackinglog.sdk` v1.2.0)**:
   - `TrackingLog.cs`, `TrackingEngine.cs`, `SessionTracker.cs`, `LevelTracker.cs`, `TrackingConfig.cs`, `TrackingConfigAsset.cs` (`Assets/Resources/TrackingLogConfig.asset`).
   - Serialization: `TrackingPayloadBuilder.cs`, `TrackingJsonWriter.cs` (ordinal dictionary, invariant floats).
   - Transport & Persistence: `LogDispatchQueue.cs`, `HttpLogTransport.cs`, `FileLogTransport.cs`, `CompositeLogTransport.cs`, `TrackingWebGL.jslib`.
4. **Parallel Parity Diagnostics** (`Assets/Diagnostics/GameplayParity/`):
   - `GameplayParityObserver.cs` (separate from SDK, gated by `CONTRAST_PARITY_LOG` env var or `-contrastParityLog` CLI flag).

## 4. Production Config State (`Assets/Resources/*.asset`)
- `TelemetrySettings.asset`: `endpointUrl=https://bigame.ezwork.vn/logs`, `gameId=physic_game`, `collection=B1Quang`, `enabled=1`, `trackMovement=0`, `trackJump=1`, `trackCheckpoint=1`, `trackRespawn=1`, `trackNewton=1`, `disabledActions=[]`, `disabledFields=[]`.
- `TrackingLogConfig.asset`: `EnableHttpTransport=1`, `EnableConsoleTransport=0`, `EnableFileTransport=0`, empty `ApiKey` and `BearerToken`.
- Runtime code in `ContrastTelemetryObserver.EnsureTrackingSdkInitialized()` (`1344-1354`) overrides several asset settings programmatically (`PersistAttemptCounts=false`, `SendDeviceMetadataOnlyOnSessionStart=false`, `AutoLogPauseEvents=true`).
