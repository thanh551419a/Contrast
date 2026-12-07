using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Contrast.Color;
using Contrast.Core;
using Contrast.Data;
using Contrast.Level;
using Contrast.Player;
using TrackingLogSDK;
using UnityEngine;

namespace Contrast.Telemetry
{
    /// <summary>
    /// Zero-coupling gameplay telemetry observer aligned with "Log_Game Vật Lý Quang - bài 1"
    /// and "Mapping_Contrast - bài 1" (physic_game / B1Quang).
    /// Drives OpenUPM <see cref="TrackingLog"/> (session_track + level_track start/retry/in_progress/end)
    /// and records all component events (D51) and 5-second/end result snapshots (D55).
    /// </summary>
    public sealed class ContrastTelemetryObserver : MonoBehaviour
    {
        public static ContrastTelemetryObserver Instance { get; private set; }

        [SerializeField] private TelemetrySettings settings;

        public TelemetrySettings Settings
        {
            get
            {
                if (settings == null)
                    settings = TelemetrySettings.LoadOrDefault();
                return settings;
            }
        }

        private string userId;
        private string userName;
        private string sessionId;

        private readonly List<string> recentPayloads = new List<string>();
        private readonly Dictionary<string, int> levelAttemptCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, HashSet<string>> persistentOwnedCollectiblesByLevel =
            new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> collectibleOrdinalByRawId =
            new Dictionary<string, int>(StringComparer.Ordinal);

        private readonly LevelSessionMetrics metrics = new LevelSessionMetrics();

        // Observed level state
        private LevelData observedLevelData;
        private GameState prevGameState = GameState.MainMenu;
        private bool prevTestMode;
        private Vector2[] levelCheckpoints = Array.Empty<Vector2>();
        private bool hasActiveLevel;
        private bool levelClosed;
        private string activeLevelId = string.Empty;
        private int currentAttempt;
        private float activeKillY = -50f;
        private float pauseStartRealtime;
        private bool isMenuPaused;

        // Death deduplication
        private int lastDeathFrame = -1;

        // Newton observed state
        private PlayerController subscribedPlayer;
        private EasyNewtonFinaleController observedNewton;
        private int prevNewtonMarkSeq;
        private NewtonFinaleStep prevNewtonStep = NewtonFinaleStep.CaptureK;

        public string UserId => userId;
        public string UserName => userName;
        public string SessionId => sessionId;
        public bool? ActiveIsGame => metrics.IsGame;
        public IReadOnlyList<string> RecentPayloads => recentPayloads;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!Application.isPlaying)
                return;

            EnsureInstance();
        }

        public static ContrastTelemetryObserver EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindObjectOfType<ContrastTelemetryObserver>();
            if (Instance == null)
            {
                GameObject host = new GameObject("ContrastTelemetryObserver");
                DontDestroyOnLoad(host);
                Instance = host.AddComponent<ContrastTelemetryObserver>();
            }
            return Instance;
        }

        public void SetUserId(string newUserId)
        {
            if (string.IsNullOrEmpty(newUserId))
                return;

            userId = newUserId.Trim();
            string prefKey = !string.IsNullOrEmpty(Settings.playerPrefsUserKey)
                ? Settings.playerPrefsUserKey
                : "Contrast_Telemetry_UserId";
            PlayerPrefs.SetString(prefKey, userId);
            PlayerPrefs.Save();

            if (TrackingLog.IsInitialized)
                TrackingLog.SetUserId(userId);
        }

        public void SetUserName(string newUserName)
        {
            if (string.IsNullOrEmpty(newUserName))
                return;

            userName = newUserName.Trim();
            string prefKey = !string.IsNullOrEmpty(Settings.playerPrefsUserNameKey)
                ? Settings.playerPrefsUserNameKey
                : "Contrast_Telemetry_UserName";
            PlayerPrefs.SetString(prefKey, userName);
            PlayerPrefs.Save();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (settings == null)
                settings = TelemetrySettings.LoadOrDefault();
            TelemetryConfig.ApplySettings(settings);

            InitializeIdentityAndSdk();
            GameManager.OnPlayerAutoRespawned += HandlePlayerAutoRespawned;
            GameManager.OnLevelRestartRequested += HandleLevelRestartRequested;
            LevelLoader.OnCheckpointReached += HandleCheckpointReached;
            QuangDiemItem.OnCollected += HandleCollectibleCollected;
            EasyNewtonFinaleController.OnQuizShown += HandleNewtonQuizShown;
            EasyNewtonFinaleController.OnQuizAnswered += HandleNewtonQuizAnswered;
        }

        private void OnDestroy()
        {
            GameManager.OnPlayerAutoRespawned -= HandlePlayerAutoRespawned;
            GameManager.OnLevelRestartRequested -= HandleLevelRestartRequested;
            LevelLoader.OnCheckpointReached -= HandleCheckpointReached;
            QuangDiemItem.OnCollected -= HandleCollectibleCollected;
            EasyNewtonFinaleController.OnQuizShown -= HandleNewtonQuizShown;
            EasyNewtonFinaleController.OnQuizAnswered -= HandleNewtonQuizAnswered;
            if (subscribedPlayer != null)
            {
                subscribedPlayer.OnNewtonMarkRequested -= HandlePlayerNewtonMarkRequested;
                subscribedPlayer = null;
            }
            if (TrackingLog.IsInitialized && TrackingLog.Engine != null)
            {
                TrackingLog.Engine.OnPayloadCaptured -= HandleSdkPayloadCaptured;
            }
        }

        private void OnApplicationQuit()
        {
            if (hasActiveLevel && !levelClosed)
            {
                FlushOpenPhaseTune();
                if (TrackingLog.IsInitialized && TrackingLog.Engine != null && TrackingLog.Engine.Level.IsActive)
                {
                    SyncIsGameFieldToSdk();
                    TrackingLog.EndLevel("quit_app", null, metrics.BuildResultDictionary());
                }
                levelClosed = true;
                hasActiveLevel = false;
            }

            if (TrackingLog.IsInitialized)
            {
                TrackingLog.EndSession();
                TrackingLog.Flush();
            }
        }

        private void LateUpdate()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null)
            {
                if (hasActiveLevel && !levelClosed)
                {
                    OnGameStateChanged(prevGameState, GameState.MainMenu);
                    prevGameState = GameState.MainMenu;
                }
                return;
            }

            PlayerController pc = gm.Player;
            if (!ReferenceEquals(pc, subscribedPlayer))
            {
                if (subscribedPlayer != null)
                    subscribedPlayer.OnNewtonMarkRequested -= HandlePlayerNewtonMarkRequested;
                subscribedPlayer = pc;
                if (subscribedPlayer != null)
                    subscribedPlayer.OnNewtonMarkRequested += HandlePlayerNewtonMarkRequested;
            }

            LevelLoader loader = gm.LevelLoader;
            LevelData currentData = loader != null ? loader.CurrentLevelData : null;
            GameState curState = gm.State;

            // 1. Detect level load / fresh attempt (start or retry), excluding stale pre-rebuild data during GameState.Loading
            if (curState != GameState.Loading && currentData != null && !ReferenceEquals(currentData, observedLevelData))
            {
                observedLevelData = currentData;
                OnNewLevelObserved(gm, pc, currentData);
            }

            // 2. Detect GameState transitions (Pause, Resume, Win, Exit)
            if (curState != prevGameState)
            {
                OnGameStateChanged(prevGameState, curState);
                prevGameState = curState;
            }

            // 3. Detect Test Mode (exclude test/free-move from real player analytics per spec)
            bool curTestMode = pc != null && pc.IsTestModeActive;
            if (curTestMode != prevTestMode)
            {
                if (curTestMode)
                {
                    FlushOpenPhaseTune();
                }
                else
                {
                    metrics.SyncAfterTestModeExit(pc);
                    if (observedNewton != null)
                    {
                        prevNewtonMarkSeq = observedNewton.MarkEventSequence;
                        prevNewtonStep = observedNewton.CurrentStep;
                    }
                }
                prevTestMode = curTestMode;
            }

            // 4. Sample active gameplay frame
            if (hasActiveLevel && !levelClosed && curState == GameState.Playing && pc != null && pc.gameObject.activeInHierarchy && !curTestMode)
            {
                float dt = Mathf.Min(Time.deltaTime, Settings.maxFrameDeltaTime);

                // Detect respawn completion after death
                if (metrics.WaitingForRespawn && pc.State != PlayerState.Dead)
                {
                    OnPlayerRespawnedObserved(pc);
                }

                if (pc.State != PlayerState.Dead)
                {
                    SampleActiveGameplayFrame(pc, dt);
                }

                if (pc.State == PlayerState.Dead && lastDeathFrame != Time.frameCount)
                {
                    lastDeathFrame = Time.frameCount;
                    OnPlayerDiedObserved(pc);
                }

                ObserveCollectibles(pc);
            }

            // 5. Observe Newton Finale progression (including reveal -> complete)
            if (hasActiveLevel && !levelClosed && curState == GameState.Playing && !curTestMode)
            {
                ObserveNewtonFinale(pc);
            }
        }

        // ──────────────────────────────────────────────────────────────
        // Level & State Lifecycle
        // ──────────────────────────────────────────────────────────────

        private void OnNewLevelObserved(GameManager gm, PlayerController pc, LevelData data)
        {
            EnsureTrackingSdkInitialized();

            if (hasActiveLevel && !levelClosed)
            {
                FlushOpenPhaseTune();
                CloseActiveLevelAttempt("quit_level");
            }

            activeLevelId = ResolveNormalizedLevelId(gm, data);

            int prevAttempts = 0;
            levelAttemptCounts.TryGetValue(activeLevelId, out prevAttempts);
            currentAttempt = prevAttempts + 1;
            levelAttemptCounts[activeLevelId] = currentAttempt;
            bool isRetry = currentAttempt > 1;

            hasActiveLevel = true;
            levelClosed = false;
            isMenuPaused = false;

            int cpCount = data.checkPoint != null ? data.checkPoint.Length : 0;
            activeKillY = LevelLoader.ComputeKillY(data);

            levelCheckpoints = new Vector2[cpCount];
            for (int i = 0; i < cpCount; i++)
            {
                CheckPointData cp = data.checkPoint[i];
                levelCheckpoints[i] = (cp != null && cp.position != null) ? cp.position.ToVector2() : Vector2.zero;
            }

            collectibleOrdinalByRawId.Clear();
            if (data.collectibles != null)
            {
                for (int i = 0; i < data.collectibles.Length; i++)
                {
                    CollectibleData cd = data.collectibles[i];
                    if (cd != null && !string.IsNullOrEmpty(cd.id) && !collectibleOrdinalByRawId.ContainsKey(cd.id))
                        collectibleOrdinalByRawId[cd.id] = i + 1;
                }
            }

            if (!persistentOwnedCollectiblesByLevel.TryGetValue(activeLevelId, out HashSet<string> ownedSet))
            {
                ownedSet = new HashSet<string>(StringComparer.Ordinal);
                persistentOwnedCollectiblesByLevel[activeLevelId] = ownedSet;
            }

            var ownedAtStart = new List<string>(ownedSet);
            metrics.ResetAttempt(activeLevelId, data, pc, ownedAtStart, NowUnixMs());

            observedNewton = null;
            prevNewtonMarkSeq = 0;
            prevNewtonStep = NewtonFinaleStep.CaptureK;

            if (TrackingLog.IsInitialized && TrackingLog.Engine != null)
            {
                if (isRetry)
                    TrackingLog.RetryLevel(activeLevelId, "normal", false);
                else
                    TrackingLog.StartLevel(activeLevelId, "normal", false);

                TrackingLog.SetLevelResultProvider(() => metrics.BuildResultDictionary());
            }
        }

        private void OnGameStateChanged(GameState from, GameState to)
        {
            if (!hasActiveLevel || levelClosed)
                return;

            if (from == GameState.Playing && to == GameState.Paused)
            {
                FlushOpenPhaseTune();
                pauseStartRealtime = Time.realtimeSinceStartup;
                isMenuPaused = true;
                if (TrackingLog.IsInitialized)
                    TrackingLog.PauseLevel("menu");
            }
            else if (from == GameState.Paused && to == GameState.Playing)
            {
                isMenuPaused = false;
                if (TrackingLog.IsInitialized)
                    TrackingLog.ResumeLevel();
            }
            else if (to == GameState.Won)
            {
                OnLevelWonObserved();
            }
            else if ((from == GameState.Playing || from == GameState.Paused || from == GameState.GameOver) &&
                     (to == GameState.MainMenu || to == GameState.LevelSelect || to == GameState.Editing))
            {
                FlushOpenPhaseTune();
                CloseActiveLevelAttempt("quit_level");
            }
        }

        private void HandlePlayerAutoRespawned()
        {
            if (lastDeathFrame == Time.frameCount)
                return;

            lastDeathFrame = Time.frameCount;
            PlayerController pc = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (pc == null || !pc.IsTestModeActive)
                OnPlayerDiedObserved(pc);
        }

        private void HandleLevelRestartRequested()
        {
            if (hasActiveLevel && !levelClosed)
            {
                FlushOpenPhaseTune();
                CloseActiveLevelAttempt("quit_level");
            }
            observedLevelData = null; // Force fresh attempt_id++ & level_track retry on reload
        }

        private void HandleCheckpointReached(Vector2 cpPos)
        {
            PlayerController pc = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (pc == null || !pc.IsTestModeActive)
                OnCheckpointReachedObserved(cpPos);
        }

        private void CloseActiveLevelAttempt(string actionType, string loseReason = null)
        {
            if (!hasActiveLevel || levelClosed)
                return;

            // LevelTracker.End resets IsPaused cleanly without emitting a spurious resume sub-event on quit
            isMenuPaused = false;

            if (string.Equals(actionType, "win", StringComparison.Ordinal) && !metrics.IsGame.HasValue)
            {
                metrics.IsGame = false;
            }

            if (TrackingLog.IsInitialized && TrackingLog.Engine != null && TrackingLog.Engine.Level.IsActive)
            {
                SyncIsGameFieldToSdk();
                TrackingLog.EndLevel(actionType, loseReason, metrics.BuildResultDictionary());
            }

            levelClosed = true;
            hasActiveLevel = false;
        }

        private void OnLevelWonObserved()
        {
            if (!hasActiveLevel || levelClosed)
                return;

            FlushOpenPhaseTune();
            if (metrics.NewtonState == "reveal" || metrics.NewtonState == "in_progress")
            {
                metrics.NewtonState = "completed";
                metrics.NewtonStep = null;
            }

            if (string.Equals(metrics.NewtonQuizState, "not_reached", StringComparison.Ordinal) &&
                EasyNewtonFinaleController.Instance != null &&
                EasyNewtonFinaleController.Instance.WasLevelAlreadyCompletedOnStart)
            {
                metrics.NewtonQuizState = "skipped";
            }

            CloseActiveLevelAttempt("win");
        }

        // ──────────────────────────────────────────────────────────────
        // Frame Sampling: Phase, Jump, Pass, Blocked, Checkpoint, Death
        // ──────────────────────────────────────────────────────────────

        private void SampleActiveGameplayFrame(PlayerController pc, float dt)
        {
            Vector2 prevPos = metrics.LastUnityPos;
            Vector2 curPos = pc.transform.position;
            Vector2 moveDelta = curPos - prevPos;

            float prevPhase = metrics.PhaseRad;
            string prevState = metrics.PhaseState;

            float curPhase = PlayerController.WrapPhase(pc.CurrentPhase);
            float curIntensity = pc.CurrentIntensity;
            string curState = ContrastSpecMapping.FormatPhaseState(curIntensity);

            metrics.AdvanceTime(dt);
            metrics.LastUnityPos = curPos;
            metrics.WorldXHtml = ContrastSpecMapping.ToHtmlWorldX(curPos.x);
            metrics.WorldYHtml = ContrastSpecMapping.ToHtmlWorldY(curPos.y);
            metrics.PhaseRad = curPhase;
            metrics.Intensity = curIntensity;
            metrics.PhaseState = curState;

            // 1. Continuous phase_tune & phase_switch detection
            float signedDeltaDeg = Mathf.DeltaAngle(prevPhase * Mathf.Rad2Deg, curPhase * Mathf.Rad2Deg);
            float signedDeltaRad = signedDeltaDeg * Mathf.Deg2Rad;
            int tuneDir = 0;
            if (Mathf.Abs(signedDeltaRad) > Settings.phaseTuneEpsilon)
            {
                tuneDir = signedDeltaRad > 0f ? 1 : -1;
            }

            if (tuneDir != 0)
            {
                if (!metrics.IsTuningPhase)
                {
                    metrics.IsTuningPhase = true;
                    metrics.CurrentTuneDir = tuneDir;
                    metrics.TuneStartState = prevState;
                    metrics.TuneStartPhaseRad = prevPhase;
                    metrics.TuneDurationSec = dt;
                    metrics.TuneCount++;
                }
                else if (metrics.CurrentTuneDir != tuneDir)
                {
                    FlushPhaseTuneSegment(prevState, prevPhase);
                    metrics.IsTuningPhase = true;
                    metrics.CurrentTuneDir = tuneDir;
                    metrics.TuneStartState = prevState;
                    metrics.TuneStartPhaseRad = prevPhase;
                    metrics.TuneDurationSec = dt;
                    metrics.TuneCount++;
                }

                if (!string.Equals(prevState, curState, StringComparison.Ordinal))
                {
                    metrics.PhaseSwitchCount++;
                    int airborne = pc.IsGrounded ? 0 : 1;
                    RecordSubEvent(
                        "phase_switch",
                        $"{prevState}|{curState}|{ContrastSpecMapping.FormatFloat(curPhase, 3)}|{ContrastSpecMapping.FormatFloat(curIntensity, 3)}|{airborne}");
                }
            }
            else if (metrics.IsTuningPhase)
            {
                FlushPhaseTuneSegment(curState, curPhase);
            }

            // 2. Grounded platform tracking & newton_rail_enter
            if (pc.IsGrounded && pc.GroundedPlatform != null)
            {
                string groundedId = ContrastSpecMapping.ResolveHtmlObjectId(activeLevelId, pc.GroundedPlatform);
                metrics.LastGroundedObjectId = groundedId;

                EasyNewtonFinaleController newton = EasyNewtonFinaleController.Instance;
                if (newton != null && newton.CurrentStep < NewtonFinaleStep.Reveal &&
                    (pc.GroundedPlatform == newton.PlatformK || pc.GroundedPlatform == newton.PlatformI))
                {
                    string railRole = pc.GroundedPlatform == newton.PlatformK ? "K" : "I";
                    if (!string.Equals(metrics.LastGroundedNewtonRailRole, railRole, StringComparison.Ordinal))
                    {
                        metrics.LastGroundedNewtonRailRole = railRole;
                        string stepStr = ContrastSpecMapping.FormatNewtonStep(newton.CurrentStep) ?? "KP";
                        string matStr = railRole == "K" ? "WHITE" : "GRAY";
                        float angleRad = ComputeOrbitAngleRad(newton, pc.GroundedPlatform);
                        int dock01 = newton.DockActive ? 1 : 0;
                        RecordSubEvent(
                            "newton_rail_enter",
                            $"{stepStr}|{railRole}|{matStr}|{ContrastSpecMapping.FormatFloat(angleRad, 3)}|{dock01}");
                    }
                }
                else
                {
                    metrics.LastGroundedNewtonRailRole = null;
                }
            }
            else if (!pc.IsGrounded)
            {
                metrics.LastGroundedNewtonRailRole = null;
            }

            // 3. Jump start & jump_land
            int newJumps = metrics.ConsumeNewJumps(pc);
            int newJumpRequests = metrics.ConsumeNewJumpRequests(pc);
            if (metrics.IsGame != true &&
                (Mathf.Abs(pc.LastMoveInputX) > 0.01f || newJumps > 0 || newJumpRequests > 0 || tuneDir != 0))
            {
                MarkPlayerGameActive();
            }

            if (newJumps > 0)
            {
                // Flush prior jump_land if player executed a buffered consecutive jump on the exact landing tick
                if (metrics.HasActiveJump && metrics.JumpAirTimeSec > 0.01f)
                {
                    string prevLandingId = pc.GroundedPlatform != null
                        ? ContrastSpecMapping.ResolveHtmlObjectId(activeLevelId, pc.GroundedPlatform)
                        : (metrics.LastGroundedObjectId ?? "null");
                    RecordSubEvent(
                        "jump_land",
                        $"{metrics.ActiveJumpId}|{metrics.JumpTakeoffObjectId ?? "null"}|{prevLandingId}|{ContrastSpecMapping.FormatFloat(metrics.JumpAirTimeSec, 2)}|{metrics.JumpTakeoffState}|{curState}");
                    metrics.HasActiveJump = false;
                }

                metrics.TotalJumps += newJumps;
                metrics.HasActiveJump = true;
                metrics.ActiveJumpNumber = metrics.TotalJumps;
                metrics.ActiveJumpId = $"J{metrics.ActiveJumpNumber}";
                metrics.JumpTakeoffObjectId = metrics.LastGroundedObjectId ?? "null";
                metrics.JumpTakeoffState = curState;
                metrics.JumpAirTimeSec = 0f;
            }
            else if (metrics.HasActiveJump && pc.IsGrounded && metrics.JumpAirTimeSec > 0.01f)
            {
                string landingId = pc.GroundedPlatform != null
                    ? ContrastSpecMapping.ResolveHtmlObjectId(activeLevelId, pc.GroundedPlatform)
                    : (metrics.LastGroundedObjectId ?? "null");
                RecordSubEvent(
                    "jump_land",
                    $"{metrics.ActiveJumpId}|{metrics.JumpTakeoffObjectId ?? "null"}|{landingId}|{ContrastSpecMapping.FormatFloat(metrics.JumpAirTimeSec, 2)}|{metrics.JumpTakeoffState}|{curState}");
                metrics.HasActiveJump = false;
            }

            // 4. phase_pass & phase_blocked
            ObservePhasePassAndBlocked(pc, curPos, moveDelta, curPhase, curIntensity, curState);
        }

        private void FlushOpenPhaseTune()
        {
            if (!metrics.IsTuningPhase)
                return;
            FlushPhaseTuneSegment(metrics.PhaseState, metrics.PhaseRad);
        }

        private void FlushPhaseTuneSegment(string endState, float endPhaseRad)
        {
            if (!metrics.IsTuningPhase)
                return;

            string dirStr = metrics.CurrentTuneDir < 0 ? "left" : "right";
            float dur = Mathf.Max(0.01f, metrics.TuneDurationSec);
            RecordSubEvent(
                "phase_tune",
                $"{metrics.TuneStartState}|{endState}|{ContrastSpecMapping.FormatFloat(metrics.TuneStartPhaseRad, 3)}|{ContrastSpecMapping.FormatFloat(endPhaseRad, 3)}|{ContrastSpecMapping.FormatFloat(dur, 2)}|{dirStr}");

            metrics.IsTuningPhase = false;
            metrics.CurrentTuneDir = 0;
            metrics.TuneDurationSec = 0f;
        }

        private void ObservePhasePassAndBlocked(
            PlayerController pc,
            Vector2 playerPos,
            Vector2 moveDelta,
            float phaseRad,
            float intensity,
            string phaseState)
        {
            if (ColorPlatform.All.Count == 0)
                return;

            Vector2 pSize = new Vector2(
                Mathf.Max(0.01f, Mathf.Abs(pc.PlayerSize.x)),
                Mathf.Max(0.01f, Mathf.Abs(pc.PlayerSize.y)));
            Vector2 pCenter = playerPos + pc.PlayerOffset;
            Rect playerRect = new Rect(pCenter.x - pSize.x * 0.5f, pCenter.y - pSize.y * 0.5f, pSize.x, pSize.y);

            float moveInputX = pc.LastMoveInputX;
            bool tryingMoveX = pc.BlockedXThisFrame || (Mathf.Abs(moveInputX) > 0.1f && Mathf.Abs(moveDelta.x) < 0.002f);
            bool tryingMoveUp = pc.CeilingBlockedThisFrame || (pc.IsJumping && pc.CurrentVerticalVelocity > 0.05f && moveDelta.y <= 0.001f);

            string blockedXNow = null;
            string blockedYNow = null;

            for (int i = 0; i < ColorPlatform.All.Count; i++)
            {
                ColorPlatform plat = ColorPlatform.All[i];
                if (plat == null)
                    continue;

                string objId = ContrastSpecMapping.ResolveHtmlObjectId(activeLevelId, plat);
                Rect platRect = plat.GetAabb();
                bool isPassable = !plat.IsUniversal && plat.Logical == pc.CurrentColor;

                // phase_pass: entry overlap with a passable non-FIXED platform
                if (isPassable)
                {
                    if (playerRect.Overlaps(platRect))
                    {
                        if (metrics.ActivePassOverlaps.Add(objId))
                        {
                            metrics.PhasePassCount++;
                            string mat = ContrastSpecMapping.FormatMaterial(plat);
                            string dir = ClassifyMoveDirection(moveDelta, moveInputX);
                            RecordSubEvent(
                                "phase_pass",
                                $"{objId}|{mat}|{phaseState}|{ContrastSpecMapping.FormatFloat(phaseRad, 3)}|{ContrastSpecMapping.FormatFloat(intensity, 3)}|{ContrastSpecMapping.FormatFloat(metrics.WorldXHtml, 1)}|{ContrastSpecMapping.FormatFloat(metrics.WorldYHtml, 1)}|{dir}");
                        }
                    }
                    else
                    {
                        metrics.ActivePassOverlaps.Remove(objId);
                    }
                    continue;
                }
                else
                {
                    metrics.ActivePassOverlaps.Remove(objId);
                }

                // Solid platform: check phase_blocked along X (wall/door) or Y (ceiling hit)
                if (tryingMoveX && blockedXNow == null)
                {
                    bool verticalOverlap = playerRect.yMax > platRect.yMin + 0.05f && playerRect.yMin < platRect.yMax - 0.05f;
                    if (verticalOverlap)
                    {
                        bool touchRight = moveInputX > 0f && Mathf.Abs(playerRect.xMax - platRect.xMin) <= 0.12f;
                        bool touchLeft = moveInputX < 0f && Mathf.Abs(playerRect.xMin - platRect.xMax) <= 0.12f;
                        if (touchRight || touchLeft)
                        {
                            blockedXNow = objId;
                            if (!string.Equals(metrics.LastBlockedXObjectId, objId, StringComparison.Ordinal))
                            {
                                metrics.LastBlockedXObjectId = objId;
                                string mat = ContrastSpecMapping.FormatMaterial(plat);
                                string reason = plat.IsUniversal ? "fixed" : "phase_mismatch";
                                RecordSubEvent(
                                    "phase_blocked",
                                    $"{objId}|{mat}|{phaseState}|{ContrastSpecMapping.FormatFloat(phaseRad, 3)}|{ContrastSpecMapping.FormatFloat(intensity, 3)}|{reason}|x");
                            }
                        }
                    }
                }

                if (tryingMoveUp && blockedYNow == null)
                {
                    bool horizontalOverlap = playerRect.xMax > platRect.xMin + 0.05f && playerRect.xMin < platRect.xMax - 0.05f;
                    if (horizontalOverlap && Mathf.Abs(playerRect.yMax - platRect.yMin) <= 0.15f)
                    {
                        blockedYNow = objId;
                        if (!string.Equals(metrics.LastBlockedYObjectId, objId, StringComparison.Ordinal))
                        {
                            metrics.LastBlockedYObjectId = objId;
                            string mat = ContrastSpecMapping.FormatMaterial(plat);
                            string reason = plat.IsUniversal ? "fixed" : "phase_mismatch";
                            RecordSubEvent(
                                "phase_blocked",
                                $"{objId}|{mat}|{phaseState}|{ContrastSpecMapping.FormatFloat(phaseRad, 3)}|{ContrastSpecMapping.FormatFloat(intensity, 3)}|{reason}|y");
                        }
                    }
                }
            }

            if (blockedXNow == null && Mathf.Abs(moveDelta.x) > 0.02f)
                metrics.LastBlockedXObjectId = null;
            if (blockedYNow == null && pc.IsGrounded)
                metrics.LastBlockedYObjectId = null;
        }

        private static string ClassifyMoveDirection(Vector2 moveDelta, float moveInputX)
        {
            if (Mathf.Abs(moveDelta.x) >= Mathf.Abs(moveDelta.y) && Mathf.Abs(moveDelta.x) > 0.001f)
                return moveDelta.x > 0f ? "right" : "left";
            if (Mathf.Abs(moveDelta.y) > 0.001f)
                return moveDelta.y > 0f ? "up" : "down";
            if (Mathf.Abs(moveInputX) > 0.1f)
                return moveInputX > 0f ? "right" : "left";
            return "unknown";
        }

        private void OnCheckpointReachedObserved(Vector2? explicitCpPos = null)
        {
            if (!hasActiveLevel || levelClosed)
                return;

            GameManager gm = GameManager.Instance;
            LevelLoader loader = gm != null ? gm.LevelLoader : null;
            Vector2 cpPos = explicitCpPos ?? (loader != null ? loader.CurrentSpawnPosition : metrics.LastUnityPos);

            int cpIndex = ResolveCheckpointIndex(cpPos);
            // In L02, checkPoint[4] is an auxiliary pre-Newton spawn; design checkpoint_total for L02 is 4 (CP1..CP4)
            if (activeLevelId == "L02" && cpIndex > 4)
                return;

            if (cpIndex <= metrics.CheckpointIndex)
                return;

            string prevCpId = metrics.LastCheckpointId ?? "CP0";
            string newCpId = ContrastSpecMapping.FormatCheckpointId(cpIndex);

            metrics.CheckpointIndex = cpIndex;
            metrics.LastCheckpointId = newCpId;
            metrics.CheckpointReachedCount++;

            RecordSubEvent("checkpoint_reached", $"{newCpId}|{prevCpId}|{cpIndex}");
        }

        private void OnPlayerDiedObserved(PlayerController pc)
        {
            if (!hasActiveLevel || levelClosed)
                return;

            FlushOpenPhaseTune();

            Vector2 pos = pc != null ? (Vector2)pc.transform.position : metrics.LastUnityPos;
            metrics.LastUnityPos = pos;
            metrics.WorldXHtml = ContrastSpecMapping.ToHtmlWorldX(pos.x);
            metrics.WorldYHtml = ContrastSpecMapping.ToHtmlWorldY(pos.y);
            if (pc != null)
            {
                metrics.PhaseRad = PlayerController.WrapPhase(pc.CurrentPhase);
                metrics.Intensity = pc.CurrentIntensity;
                metrics.PhaseState = ContrastSpecMapping.FormatPhaseState(metrics.Intensity);
            }

            // PlayerState.Stuck is distinct from Dead; Unity Contrast only triggers Die() on void kill-Y
            string cause = "void";

            if (metrics.HasActiveJump)
            {
                RecordSubEvent(
                    "jump_fail",
                    $"{metrics.ActiveJumpId}|{ContrastSpecMapping.FormatFloat(metrics.JumpAirTimeSec, 2)}|{cause}");
                metrics.HasActiveJump = false;
            }

            metrics.DeathCount++;
            string deathId = $"D{metrics.DeathCount:D2}";
            metrics.PendingDeathId = deathId;
            metrics.DeathRealtime = Time.realtimeSinceStartup;
            metrics.WaitingForRespawn = true;

            string causeObjectId = cause == "crush" ? FindOverlappingSolidObjectId(pc, pos) : "null";
            string newtonStepStr = GetNewtonStepOrNullString();

            RecordSubEvent(
                "player_death",
                $"{deathId}|{cause}|{metrics.LastCheckpointId}|{ContrastSpecMapping.FormatFloat(metrics.WorldXHtml, 1)}|{ContrastSpecMapping.FormatFloat(metrics.WorldYHtml, 1)}|{ContrastSpecMapping.FormatFloat(metrics.PhaseRad, 3)}|{ContrastSpecMapping.FormatFloat(metrics.Intensity, 3)}|{metrics.PhaseState}|{metrics.LastGroundedObjectId ?? "null"}|{causeObjectId}|{newtonStepStr}");
        }

        private void OnPlayerRespawnedObserved(PlayerController pc)
        {
            metrics.WaitingForRespawn = false;
            metrics.RespawnCount++;
            float respawnDelay = Mathf.Max(0.01f, Time.realtimeSinceStartup - metrics.DeathRealtime);

            if (pc != null)
            {
                Vector2 pos = pc.transform.position;
                metrics.LastUnityPos = pos;
                metrics.WorldXHtml = ContrastSpecMapping.ToHtmlWorldX(pos.x);
                metrics.WorldYHtml = ContrastSpecMapping.ToHtmlWorldY(pos.y);
                metrics.PhaseRad = PlayerController.WrapPhase(pc.CurrentPhase);
                metrics.Intensity = pc.CurrentIntensity;
                metrics.PhaseState = ContrastSpecMapping.FormatPhaseState(metrics.Intensity);
            }

            metrics.SyncJumpsCounterAfterRespawn(pc);
            string deathId = metrics.PendingDeathId ?? $"D{metrics.DeathCount:D2}";
            string newtonStepStr = GetNewtonStepOrNullString();

            RecordSubEvent(
                "respawn",
                $"{deathId}|{metrics.LastCheckpointId}|{ContrastSpecMapping.FormatFloat(metrics.PhaseRad, 3)}|{ContrastSpecMapping.FormatFloat(metrics.Intensity, 3)}|{metrics.PhaseState}|{newtonStepStr}|{ContrastSpecMapping.FormatFloat(respawnDelay, 2)}");
        }

        private string FindOverlappingSolidObjectId(PlayerController pc, Vector2 pos)
        {
            Vector2 pSize = pc != null ? pc.PlayerSize : Vector2.one;
            Rect pRect = new Rect(pos.x - pSize.x * 0.5f, pos.y - pSize.y * 0.5f, pSize.x, pSize.y);
            for (int i = 0; i < ColorPlatform.All.Count; i++)
            {
                ColorPlatform plat = ColorPlatform.All[i];
                if (plat != null && pRect.Overlaps(plat.GetAabb()))
                    return ContrastSpecMapping.ResolveHtmlObjectId(activeLevelId, plat);
            }
            return "null";
        }

        // ──────────────────────────────────────────────────────────────
        // Collectibles (collectible_seen, collectible_pickup)
        // ──────────────────────────────────────────────────────────────

        private void ObserveCollectibles(PlayerController pc)
        {
            if (!hasActiveLevel || levelClosed || QuangDiemItem.All.Count == 0)
                return;

            UnityEngine.Camera cam = UnityEngine.Camera.main;
            if (cam == null)
                return;

            for (int i = 0; i < QuangDiemItem.All.Count; i++)
            {
                QuangDiemItem item = QuangDiemItem.All[i];
                if (item == null || item.IsCollected)
                    continue;

                string colId = ResolveCollectibleConfigId(item, i + 1);
                if (metrics.CollectibleOwnedStartIds.Contains(colId) || metrics.CollectibleOwnedIds.Contains(colId))
                    continue;

                if (!metrics.SeenCollectiblesInAttempt.Contains(colId))
                {
                    Vector3 vp = cam.WorldToViewportPoint(item.Position);
                    if (vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f)
                    {
                        metrics.SeenCollectiblesInAttempt.Add(colId);
                        RecordSubEvent("collectible_seen", $"{colId}|{metrics.LastCheckpointId}");
                    }
                }
            }
        }

        private void HandleCollectibleCollected(QuangDiemItem item)
        {
            if (item == null || !hasActiveLevel || levelClosed)
                return;

            PlayerController pc = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (pc != null && pc.IsTestModeActive)
                return;

            string colId = ResolveCollectibleConfigId(item, QuangDiemItem.CollectedCount);
            if (!metrics.CollectibleNewIds.Contains(colId) && !metrics.CollectibleOwnedStartIds.Contains(colId))
                metrics.CollectibleNewIds.Add(colId);
            if (!metrics.CollectibleOwnedIds.Contains(colId))
                metrics.CollectibleOwnedIds.Add(colId);

            if (!persistentOwnedCollectiblesByLevel.TryGetValue(activeLevelId, out HashSet<string> ownedSet))
            {
                ownedSet = new HashSet<string>(StringComparer.Ordinal);
                persistentOwnedCollectiblesByLevel[activeLevelId] = ownedSet;
            }
            ownedSet.Add(colId);

            RecordSubEvent("collectible_pickup", $"{colId}|{metrics.LastCheckpointId}|{metrics.CollectibleOwnedIds.Count}");
        }

        // ──────────────────────────────────────────────────────────────
        // Newton Measurement (newton_enter, newton_shot, newton_lock, newton_complete)
        // ──────────────────────────────────────────────────────────────

        private void ObserveNewtonFinale(PlayerController pc)
        {
            EasyNewtonFinaleController newton = EasyNewtonFinaleController.Instance;
            if (newton == null)
            {
                observedNewton = null;
                return;
            }

            if (!ReferenceEquals(newton, observedNewton))
            {
                observedNewton = newton;
                prevNewtonMarkSeq = newton.MarkEventSequence;
                prevNewtonStep = newton.CurrentStep;
            }

            metrics.NewtonDockActive = newton.DockActive;
            metrics.NewtonI = newton.FringeOrderI;
            metrics.NewtonK = newton.FringeOrderK;
            metrics.NewtonStep = ContrastSpecMapping.FormatNewtonStep(newton.CurrentStep);

            // 1. newton_enter
            if (newton.IsZoneActive && !metrics.NewtonEnterLogged)
            {
                metrics.NewtonEnterLogged = true;
                metrics.NewtonEnterTimeSec = metrics.LevelElapsedSec;
                metrics.NewtonState = "in_progress";
                RecordSubEvent(
                    "newton_enter",
                    $"{metrics.NewtonI}|{metrics.NewtonK}|{metrics.NewtonOrbitStart}|{metrics.LastCheckpointId}|{ContrastSpecMapping.FormatFloat(metrics.LevelElapsedSec, 2)}");
            }

            // 2. newton_shot & newton_lock
            if (newton.MarkEventSequence != prevNewtonMarkSeq)
            {
                prevNewtonMarkSeq = newton.MarkEventSequence;
                if (prevNewtonStep < NewtonFinaleStep.Reveal && (pc == null || pc.State != PlayerState.Dead))
                {
                    MarkPlayerGameActive();
                    bool locked = newton.CurrentStep != prevNewtonStep;
                    NewtonFinaleStep attemptedStep = prevNewtonStep;
                    string stepStr = ContrastSpecMapping.FormatNewtonStep(attemptedStep) ?? "KP";
                    string expectedRail = attemptedStep == NewtonFinaleStep.CaptureI ? "I" : "K";

                    string currentRail = "null";
                    string railAngleStr = "null";
                    if (pc != null && pc.IsGrounded && pc.GroundedPlatform != null)
                    {
                        if (pc.GroundedPlatform == newton.PlatformK)
                        {
                            currentRail = "K";
                            railAngleStr = ContrastSpecMapping.FormatFloat(ComputeOrbitAngleRad(newton, newton.PlatformK), 3);
                        }
                        else if (pc.GroundedPlatform == newton.PlatformI)
                        {
                            currentRail = "I";
                            railAngleStr = ContrastSpecMapping.FormatFloat(ComputeOrbitAngleRad(newton, newton.PlatformI), 3);
                        }
                    }
                    else if (locked)
                    {
                        currentRail = expectedRail;
                        ColorPlatform railPlat = expectedRail == "K" ? newton.PlatformK : newton.PlatformI;
                        railAngleStr = ContrastSpecMapping.FormatFloat(ComputeOrbitAngleRad(newton, railPlat), 3);
                    }

                    string errorPxStr = "null";
                    string tolPxStr = "null";
                    int accuracyPct = 100;

                    if (attemptedStep == NewtonFinaleStep.CaptureI && currentRail == "I" && newton.PlatformI != null)
                    {
                        float rI = newton.GetRadiusForOrder(newton.FringeOrderI);
                        Vector2 targetI = newton.CenterO - newton.AxisU * rI;
                        float distUnits = Vector2.Distance(newton.PlatformI.transform.position, targetI);
                        float errPx = distUnits * ContrastSpecMapping.HtmlPixelsPerUnityUnit;
                        float tolPx = newton.ToleranceI * ContrastSpecMapping.HtmlPixelsPerUnityUnit;
                        errorPxStr = ContrastSpecMapping.FormatFloat(errPx, 1);
                        tolPxStr = ContrastSpecMapping.FormatFloat(tolPx, 0);
                        if (newton.ToleranceI > 0f)
                            accuracyPct = Mathf.Max(0, Mathf.RoundToInt(100f * (1f - Mathf.Clamp01(distUnits / newton.ToleranceI))));
                    }
                    else if (attemptedStep == NewtonFinaleStep.CaptureKp && currentRail == "K" && newton.PlatformK != null)
                    {
                        float rK = newton.GetRadiusForOrder(newton.FringeOrderK);
                        Vector2 targetKp = newton.CenterO - newton.AxisU * rK;
                        float distUnits = Vector2.Distance(newton.PlatformK.transform.position, targetKp);
                        float errPx = distUnits * ContrastSpecMapping.HtmlPixelsPerUnityUnit;
                        float tolPx = newton.ToleranceKp * ContrastSpecMapping.HtmlPixelsPerUnityUnit;
                        errorPxStr = ContrastSpecMapping.FormatFloat(errPx, 1);
                        tolPxStr = ContrastSpecMapping.FormatFloat(tolPx, 0);
                        if (newton.ToleranceKp > 0f)
                            accuracyPct = Mathf.Max(0, Mathf.RoundToInt(100f * (1f - Mathf.Clamp01(distUnits / newton.ToleranceKp))));
                    }

                    string outcome;
                    if (locked)
                        outcome = "locked";
                    else if (currentRail == "null")
                        outcome = "not_on_rail";
                    else if (!string.Equals(currentRail, expectedRail, StringComparison.Ordinal))
                        outcome = "wrong_rail";
                    else
                        outcome = "misaligned";

                    metrics.NewtonShotCount++;
                    if (!locked)
                        metrics.NewtonWrongShotCount++;

                    RecordSubEvent(
                        "newton_shot",
                        $"{stepStr}|{currentRail}|{expectedRail}|{railAngleStr}|{errorPxStr}|{tolPxStr}|{outcome}");

                    if (locked)
                    {
                        if (!metrics.NewtonLockedSteps.Contains(stepStr))
                            metrics.NewtonLockedSteps.Add(stepStr);

                        float axisAngleRad = ComputeAxisAngleRad(newton.AxisU);
                        metrics.NewtonAxisAngleRad = axisAngleRad;

                        Vector2 lockedPointUnity = attemptedStep == NewtonFinaleStep.CaptureK
                            ? newton.PointK
                            : (attemptedStep == NewtonFinaleStep.CaptureI ? newton.PointI : newton.PointKp);
                        float targetXHtml = ContrastSpecMapping.ToHtmlWorldX(lockedPointUnity.x);
                        float targetYHtml = ContrastSpecMapping.ToHtmlWorldY(lockedPointUnity.y);

                        string lockErrStr = attemptedStep == NewtonFinaleStep.CaptureK ? "null" : errorPxStr;
                        string lockAccStr = attemptedStep == NewtonFinaleStep.CaptureK ? "null" : accuracyPct.ToString(CultureInfo.InvariantCulture);

                        RecordSubEvent(
                            "newton_lock",
                            $"{stepStr}|{expectedRail}|{ContrastSpecMapping.FormatFloat(targetXHtml, 1)}|{ContrastSpecMapping.FormatFloat(targetYHtml, 1)}|{ContrastSpecMapping.FormatFloat(axisAngleRad, 3)}|{lockErrStr}|{lockAccStr}");
                    }
                }
            }

            // 3. newton_complete (when all 3 markers are locked and reveal begins)
            if (newton.CurrentStep >= NewtonFinaleStep.Reveal && !metrics.NewtonCompleteLogged)
            {
                metrics.NewtonCompleteLogged = true;
                metrics.NewtonState = newton.CurrentStep == NewtonFinaleStep.Complete ? "completed" : "reveal";
                metrics.NewtonStep = null;
                metrics.NewtonBMm = newton.MeasuredB_mm;
                metrics.NewtonbMm = newton.Measuredb_mm;
                metrics.NewtonLambdaNm = newton.CalculatedLambda_nm;

                if (newton.WasLevelAlreadyCompletedOnStart &&
                    string.Equals(metrics.NewtonQuizState, "not_reached", StringComparison.Ordinal))
                {
                    metrics.NewtonQuizState = "skipped";
                }

                float newtonDurationS = Mathf.Max(0.01f, metrics.LevelElapsedSec - metrics.NewtonEnterTimeSec);
                RecordSubEvent(
                    "newton_complete",
                    $"{metrics.NewtonI}|{metrics.NewtonK}|{ContrastSpecMapping.FormatFloat(newton.MeasuredB_mm, 3)}|{ContrastSpecMapping.FormatFloat(newton.Measuredb_mm, 3)}|{ContrastSpecMapping.FormatFloat(newton.CalculatedLambda_nm, 1)}|{ContrastSpecMapping.FormatFloat(newtonDurationS, 2)}");
            }
            else if (newton.CurrentStep == NewtonFinaleStep.Complete)
            {
                metrics.NewtonState = "completed";
                metrics.NewtonStep = null;
            }

            prevNewtonStep = newton.CurrentStep;
        }

        private static float ComputeOrbitAngleRad(EasyNewtonFinaleController newton, ColorPlatform railPlat)
        {
            if (newton == null || railPlat == null)
                return 0f;
            Vector2 d = (Vector2)railPlat.transform.position - newton.CenterO;
            // Convert Unity (x, y) to HTML canvas angle (x right, y down) in [0, 2pi)
            float angle = Mathf.Atan2(-d.y, d.x);
            if (angle < 0f)
                angle += Mathf.PI * 2f;
            return angle;
        }

        private static float ComputeAxisAngleRad(Vector2 axisU)
        {
            float angle = Mathf.Atan2(-axisU.y, axisU.x);
            if (angle < 0f)
                angle += Mathf.PI * 2f;
            return angle;
        }

        private string GetNewtonStepOrNullString()
        {
            if (metrics.NewtonState == "in_progress" && !string.IsNullOrEmpty(metrics.NewtonStep))
                return metrics.NewtonStep;
            return "null";
        }

        // ──────────────────────────────────────────────────────────────
        // Newton Wavelength Quiz (newton_quiz_show, newton_quiz_answer, lose: quiz_failed)
        // ──────────────────────────────────────────────────────────────

        private void HandleNewtonQuizShown(EasyNewtonFinaleController newton)
        {
            if (newton == null || !hasActiveLevel || levelClosed)
                return;

            PlayerController pc = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (pc != null && pc.IsTestModeActive)
                return;

            metrics.NewtonQuizState = "shown";
            metrics.QuizLastPromptTimeSec = metrics.LevelElapsedSec;

            string expectedCode = OpticalColorCatalog.FromWavelengthNm(newton.CalculatedLambda_nm).Code;
            string lambdaStr = ContrastSpecMapping.FormatFloat(newton.CalculatedLambda_nm, 1);
            string optionsCsv = newton.CurrentQuizOptionCodes != null
                ? string.Join(",", newton.CurrentQuizOptionCodes)
                : string.Empty;

            RecordSubEvent("newton_quiz_show", $"{expectedCode}|{lambdaStr}|{optionsCsv}");
        }

        private void HandleNewtonQuizAnswered(
            EasyNewtonFinaleController newton,
            int attemptNo,
            string chosenCode,
            string expectedCode,
            bool isCorrect)
        {
            if (newton == null || !hasActiveLevel || levelClosed)
                return;

            PlayerController pc = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (pc != null && pc.IsTestModeActive)
                return;

            MarkPlayerGameActive();

            float thinkTimeSec = Mathf.Max(0.01f, metrics.LevelElapsedSec - metrics.QuizLastPromptTimeSec);
            metrics.QuizLastPromptTimeSec = metrics.LevelElapsedSec;

            metrics.NewtonQuizAttempts = attemptNo;
            metrics.NewtonQuizLastChoice = chosenCode;

            string outcome;
            if (isCorrect)
            {
                metrics.NewtonQuizState = "passed";
                outcome = "bingo";
            }
            else
            {
                metrics.NewtonQuizWrongCount = newton.WrongQuizAttemptsCount;
                if (newton.WrongQuizAttemptsCount >= 2)
                {
                    metrics.NewtonQuizState = "failed";
                    outcome = "failed_reset";
                }
                else
                {
                    metrics.NewtonQuizState = "shown";
                    outcome = "retry_allowed";
                }
            }

            string lambdaStr = ContrastSpecMapping.FormatFloat(newton.CalculatedLambda_nm, 1);
            string thinkStr = ContrastSpecMapping.FormatFloat(thinkTimeSec, 2);
            RecordSubEvent(
                "newton_quiz_answer",
                $"{attemptNo}|{chosenCode ?? "null"}|{expectedCode ?? "null"}|{lambdaStr}|{(isCorrect ? 1 : 0)}|{thinkStr}|{outcome}");

            if (!isCorrect && newton.WrongQuizAttemptsCount >= 2)
            {
                FlushOpenPhaseTune();
                CloseActiveLevelAttempt("lose", "quiz_failed");
            }
        }

        // ──────────────────────────────────────────────────────────────
        // TrackingLog SDK Wiring & Helpers
        // ──────────────────────────────────────────────────────────────

        private void HandlePlayerNewtonMarkRequested()
        {
            if (!hasActiveLevel || levelClosed)
                return;

            GameManager gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing)
                return;

            PlayerController pc = gm.Player;
            if (pc != null && pc.IsTestModeActive)
                return;

            MarkPlayerGameActive();
        }

        private void MarkPlayerGameActive()
        {
            if (metrics.IsGame == true)
                return;

            metrics.IsGame = true;
            SyncIsGameFieldToSdk();
        }

        private void SyncIsGameFieldToSdk()
        {
            if (!TrackingLog.IsInitialized || TrackingLog.Engine == null || !TrackingLog.Engine.Level.IsActive)
                return;

            if (!TelemetryConfig.IsFieldEnabled("is_game"))
                return;

            TrackingLog.SetIsGame(metrics.IsGame == true);
        }

        private void RecordSubEvent(string eventName, string value)
        {
            if (string.IsNullOrEmpty(eventName) || !TelemetryConfig.IsActionEnabled(eventName))
                return;

            EnsureTrackingSdkInitialized();
            if (TrackingLog.IsInitialized && TrackingLog.Engine != null && TrackingLog.Engine.Level.IsActive)
            {
                TrackingLog.TrackLevelEvent(eventName, value ?? string.Empty);
            }
        }

        private void HandleSdkPayloadCaptured(CapturedLogEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.JsonBody))
                return;

            recentPayloads.Add(entry.JsonBody);
            int maxRecent = Mathf.Max(8, Settings.maxRecentPayloads);
            while (recentPayloads.Count > maxRecent)
                recentPayloads.RemoveAt(0);

            if (TelemetryConfig.LogToConsole)
                Debug.Log($"[TELEMETRY] {entry.JsonBody}");
        }

        private static long NowUnixMs()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        private void InitializeIdentityAndSdk()
        {
            TelemetrySettings s = Settings;
            if (string.IsNullOrEmpty(userId))
            {
                string prefKey = !string.IsNullOrEmpty(s.playerPrefsUserKey)
                    ? s.playerPrefsUserKey
                    : "Contrast_Telemetry_UserId";

                string saved = PlayerPrefs.GetString(prefKey, string.Empty);
                if (string.IsNullOrEmpty(saved))
                {
                    string prefix = s.userIdPrefix ?? "player_";
                    saved = prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
                    PlayerPrefs.SetString(prefKey, saved);
                    PlayerPrefs.Save();
                }
                userId = saved;
            }

            if (string.IsNullOrEmpty(userName))
            {
                string nameKey = !string.IsNullOrEmpty(s.playerPrefsUserNameKey)
                    ? s.playerPrefsUserNameKey
                    : "Contrast_Telemetry_UserName";
                string savedName = PlayerPrefs.GetString(nameKey, string.Empty);
                if (string.IsNullOrEmpty(savedName))
                {
                    savedName = !string.IsNullOrEmpty(s.userName) ? s.userName : userId;
                    PlayerPrefs.SetString(nameKey, savedName);
                    PlayerPrefs.Save();
                }
                userName = savedName;
            }

            EnsureTrackingSdkInitialized();
        }

        private void EnsureTrackingSdkInitialized()
        {
            if (!Application.isPlaying)
                return;

            TelemetrySettings s = Settings;
            string effectiveUser = !string.IsNullOrEmpty(s.overrideUserId)
                ? s.overrideUserId
                : (!string.IsNullOrEmpty(userId) ? userId : s.defaultUserFallback);

            if (!TrackingLog.IsInitialized)
            {
                TrackingConfigAsset asset = Resources.Load<TrackingConfigAsset>("TrackingLogConfig");
                TrackingConfig cfg = asset != null ? asset.ToConfig() : new TrackingConfig();
                cfg.EndpointUrl = !string.IsNullOrEmpty(s.endpointUrl) ? s.endpointUrl : TrackingConfig.DefaultEndpointUrl;
                cfg.GameId = !string.IsNullOrEmpty(s.gameId) ? s.gameId : "physic_game";
                cfg.Collection = !string.IsNullOrEmpty(s.collection) ? s.collection : "B1Quang";
                cfg.GameVersion = !string.IsNullOrEmpty(Application.version) ? Application.version : "1.0.0";
                cfg.BuildId = !string.IsNullOrEmpty(s.buildId) ? s.buildId : "build_01";
                cfg.IsGame = false;
                cfg.AutoStartSession = false;
                cfg.AutoPauseOnFocusLost = false;
                cfg.AutoLogPauseEvents = true;
                cfg.PersistAttemptCounts = false;
                cfg.InProgressIntervalSeconds = 5f;
                cfg.InProgressDeltaEventsOnly = true;
                cfg.EnableConsoleTransport = false;
                cfg.EnableHttpTransport = s.enabled && !TelemetryConfig.SuppressNetworkInTests;
                cfg.RequestTimeoutSeconds = Mathf.Max(1, s.requestTimeoutSec);
                cfg.MaxQueueSize = Mathf.Max(16, s.maxPendingQueue);

                TrackingLog.Initialize(cfg);
                if (TrackingLog.Engine != null)
                {
                    TrackingLog.Engine.OnPayloadCaptured -= HandleSdkPayloadCaptured;
                    TrackingLog.Engine.OnPayloadCaptured += HandleSdkPayloadCaptured;
                }
                TrackingLog.SetUserId(effectiveUser);
                TrackingLog.StartSession();
                sessionId = TrackingLog.SessionId;
            }
            else if (TrackingLog.Engine != null)
            {
                if (string.IsNullOrEmpty(TrackingLog.Engine.Metadata.UserId))
                {
                    TrackingLog.SetUserId(effectiveUser);
                }
                else
                {
                    userId = TrackingLog.Engine.Metadata.UserId;
                }
                sessionId = TrackingLog.SessionId;
            }
        }

        private string ResolveCollectibleConfigId(QuangDiemItem item, int fallbackOrdinal)
        {
            int ord = fallbackOrdinal;
            if (!string.IsNullOrEmpty(item.ItemId) && collectibleOrdinalByRawId.TryGetValue(item.ItemId, out int idx))
                ord = idx;
            return ContrastSpecMapping.ResolveCollectibleConfigId(activeLevelId, item.ItemId, ord);
        }

        private int ResolveCheckpointIndex(Vector2 cpPos)
        {
            float matchRadius = Settings.checkpointMatchRadius;
            int bestIndex = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < levelCheckpoints.Length; i++)
            {
                float d = Vector2.Distance(cpPos, levelCheckpoints[i]);
                if (d < matchRadius && d < bestDist)
                {
                    bestDist = d;
                    bestIndex = i + 1;
                }
            }
            return bestIndex > 0 ? bestIndex : (metrics.CheckpointIndex + 1);
        }

        private static string ResolveNormalizedLevelId(GameManager gm, LevelData data)
        {
            if (data != null && !string.IsNullOrEmpty(data.levelId))
                return ContrastSpecMapping.NormalizeLevelId(data.levelId);

            if (gm != null && gm.CurrentLevelSource != null)
            {
                string path = gm.CurrentLevelSource.ResourcePath ?? gm.CurrentLevelSource.FilePath;
                if (!string.IsNullOrEmpty(path))
                    return ContrastSpecMapping.NormalizeLevelId(Path.GetFileNameWithoutExtension(path));
            }

            if (gm != null && gm.CurrentCampaignIndex >= 0)
                return ContrastSpecMapping.NormalizeLevelId($"L{(gm.CurrentCampaignIndex + 1):D2}");

            return "L01";
        }
    }
}
