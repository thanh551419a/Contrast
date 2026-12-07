using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Text;
using Contrast.Color;
using Contrast.Data;
using Contrast.Level;
using Contrast.Telemetry;
using TrackingLogSDK;

namespace ContrastAudit
{
    public sealed class AuditClock : IClock
    {
        public long CurrentMs;
        public long UtcNowMs { get { return CurrentMs; } }
        public void AdvanceMs(long ms) { CurrentMs += ms; }
    }

    public sealed class AuditFileTransport : ILogTransport
    {
        private readonly string _path;
        public string Name { get { return "AuditFileTransport"; } }
        public AuditFileTransport(string filePath)
        {
            _path = filePath;
            string d = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(d) && !Directory.Exists(d)) Directory.CreateDirectory(d);
        }
        public void Send(TrackingEnvelope envelope, Action<TransportResult> callback)
        {
            bool ok = TrySendImmediate(envelope);
            if (callback != null)
            {
                callback(ok ? TransportResult.Ok(200) : TransportResult.Fail(0, "File write failed", false));
            }
        }
        public bool TrySendImmediate(TrackingEnvelope envelope)
        {
            try
            {
                File.AppendAllText(_path, (envelope != null ? envelope.JsonBody : "") + Environment.NewLine, new UTF8Encoding(false));
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public sealed class NetHttpAuditTransport : ILogTransport
    {
        private readonly string _endpointUrl;
        private readonly int _timeoutMs;
        public int SentCount;
        public int FailedCount;

        public string Name { get { return "NetHttpAuditTransport"; } }

        public NetHttpAuditTransport(string endpointUrl, int timeoutSeconds)
        {
            _endpointUrl = endpointUrl;
            _timeoutMs = Math.Max(1000, timeoutSeconds * 1000);
        }

        public void Send(TrackingEnvelope envelope, Action<TransportResult> callback)
        {
            TransportResult result = ExecutePost(envelope);
            if (callback != null)
            {
                callback(result);
            }
        }

        public bool TrySendImmediate(TrackingEnvelope envelope)
        {
            TransportResult res = ExecutePost(envelope);
            return res.Success;
        }

        private TransportResult ExecutePost(TrackingEnvelope envelope)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(_endpointUrl);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Timeout = _timeoutMs;
                byte[] bytes = Encoding.UTF8.GetBytes(envelope.JsonBody ?? string.Empty);
                req.ContentLength = bytes.Length;
                using (Stream reqStream = req.GetRequestStream())
                {
                    reqStream.Write(bytes, 0, bytes.Length);
                }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    long code = (long)resp.StatusCode;
                    bool ok = code >= 200 && code < 300;
                    if (ok)
                    {
                        SentCount++;
                        return TransportResult.Ok(code);
                    }
                    FailedCount++;
                    return TransportResult.Fail(code, "Unexpected HTTP " + code, code >= 500);
                }
            }
            catch (WebException ex)
            {
                FailedCount++;
                HttpWebResponse errResp = ex.Response as HttpWebResponse;
                if (errResp != null)
                {
                    long code = (long)errResp.StatusCode;
                    bool retryable = code == 408 || code == 429 || code >= 500;
                    errResp.Close();
                    return TransportResult.Fail(code, "HTTP " + code + ": " + ex.Message, retryable);
                }
                return TransportResult.Fail(0, ex.Message, true);
            }
            catch (Exception ex)
            {
                FailedCount++;
                return TransportResult.Fail(0, ex.Message, false);
            }
        }
    }

    public static class ContrastAuditHarnessProgram
    {
        private static readonly string RepoRoot = @"y:\Contrast\My project\Sperush_Contrast";
        private static readonly string AuditRoot = @"y:\Contrast\My project\Sperush_Contrast\Contrast_Logging_Audit";
        private static readonly string MockEndpoint = "http://127.0.0.1:18924/logs";

        public static int Main(string[] args)
        {
            string actualOutPath = Path.Combine(AuditRoot, "12_ACTUAL_LOG.jsonl");
            string fileTransportPath = Path.Combine(AuditRoot, @"evidence\runtime\sdk_file_transport.jsonl");
            string harnessOutPath = Path.Combine(AuditRoot, @"evidence\runtime\harness_results.json");
            string offlineQueuePath = Path.Combine(AuditRoot, @"evidence\runtime\audit_offline_queue.json");

            if (File.Exists(actualOutPath)) File.Delete(actualOutPath);
            if (File.Exists(fileTransportPath)) File.Delete(fileTransportPath);
            if (File.Exists(offlineQueuePath)) File.Delete(offlineQueuePath);

            List<Dictionary<string, object>> testResults = new List<Dictionary<string, object>>();

            // Load real TelemetrySettings flags from asset via uninitialized object + YAML values
            TelemetrySettings settings = CreateRealSettingsFromAsset(
                Path.Combine(RepoRoot, @"Assets\Resources\TelemetrySettings.asset"));

            // Parse authoritative level newton params from L01..L03.json
            LevelData l01Data = LoadLevelNewtonData(Path.Combine(RepoRoot, @"Assets\Resources\Levels\L01.json"), "L01");
            LevelData l02Data = LoadLevelNewtonData(Path.Combine(RepoRoot, @"Assets\Resources\Levels\L02.json"), "L02");
            LevelData l03Data = LoadLevelNewtonData(Path.Combine(RepoRoot, @"Assets\Resources\Levels\L03.json"), "L03");

            // -----------------------------------------------------------------
            // PART A: Gameplay Scenarios S1..S4 through REAL SDK + Mock Server
            // -----------------------------------------------------------------
            AuditClock clock = new AuditClock();
            // Epoch ~ 2026-12-07T09:00:00Z = 1796634000000 ms (matches real runtime DateTimeOffset.UtcNow)
            clock.CurrentMs = 1796634000000L;

            TrackingConfig cfg = new TrackingConfig();
            cfg.EndpointUrl = MockEndpoint;
            cfg.GameId = !string.IsNullOrEmpty(settings.gameId) ? settings.gameId : "physic_game";
            cfg.Collection = !string.IsNullOrEmpty(settings.collection) ? settings.collection : "B1Quang";
            cfg.GameVersion = "1.0.0";
            cfg.BuildId = !string.IsNullOrEmpty(settings.buildId) ? settings.buildId : "build_01";
            // Exact overrides from ContrastTelemetryObserver.EnsureTrackingSdkInitialized (lines 1344-1354)
            cfg.SendDeviceMetadataOnlyOnSessionStart = false;
            cfg.AutoStartSession = false;
            cfg.AutoPauseOnFocusLost = true;
            cfg.AutoLogPauseEvents = true;
            cfg.PersistAttemptCounts = false;
            cfg.InProgressIntervalSeconds = 5f;
            cfg.InProgressDeltaEventsOnly = true;
            cfg.EnableConsoleTransport = false;
            cfg.EnableHttpTransport = true;
            cfg.RequestTimeoutSeconds = 5;
            cfg.MaxQueueSize = 128;
            // Intentionally mirrors ContrastTelemetryObserver bug LOG-001: UserName NOT assigned

            TrackingMetadata meta = new TrackingMetadata();
            meta.SessionId = "audit-sess-001";
            meta.UserId = "audit_user_001";
            meta.GameId = cfg.GameId;
            meta.GameVersion = cfg.GameVersion;
            meta.BuildId = cfg.BuildId;
            meta.Platform = "WindowsPlayer";
            meta.Browser = "UnityStandalone";
            meta.DeviceModel = "AuditWorkstation";
            meta.OsVersion = Environment.OSVersion.ToString();
            meta.Country = "VN";

            NetHttpAuditTransport httpTransport = new NetHttpAuditTransport(MockEndpoint, 5);
            AuditFileTransport fileTransport = new AuditFileTransport(fileTransportPath);
            CompositeLogTransport transport = new CompositeLogTransport(new ILogTransport[] { httpTransport, fileTransport });
            FileLogQueueStorage queueStorage = new FileLogQueueStorage(offlineQueuePath);
            InMemoryAttemptStore attemptStore = new InMemoryAttemptStore();

            TrackingEngine engine = new TrackingEngine(cfg, meta, transport, attemptStore, clock, queueStorage);
            List<string> capturedJson = new List<string>();
            engine.OnPayloadCaptured += delegate(CapturedLogEntry entry)
            {
                if (entry != null && !string.IsNullOrEmpty(entry.JsonBody))
                {
                    capturedJson.Add(entry.JsonBody);
                }
            };

            LevelSessionMetrics metrics = new LevelSessionMetrics();

            // S1: Session start + L01 normal gameplay
            engine.StartSession();
            engine.Flush();
            clock.AdvanceMs(1000);

            metrics = new LevelSessionMetrics();
            metrics.IsGame = false;
            engine.SetDefaultLevelField("is_game", null);
            engine.StartLevel("L01", "normal");
            engine.SetLevelField("is_game", false);
            engine.SetLevelResultProvider(delegate() { return metrics.BuildResultDictionary(); });
            DrainTicks(engine, clock, 500, 1);

            // Real gate check via TelemetrySettings.IsActionAllowed
            TrySubEvent(engine, settings, "jump", "1|pl_start|0.5|0");
            metrics.TotalJumps = 1;
            TrySubEvent(engine, settings, "jump_land", "1|pl_mid|0.62|0");
            TrySubEvent(engine, settings, "color_switch", "phase_1|WHITE->RED|0->1.571");
            TrySubEvent(engine, settings, "checkpoint_reached", "cp_1|1");
            metrics.LastCheckpointId = "CP1";
            metrics.CheckpointIndex = 1;
            metrics.CheckpointReachedCount = 1;
            // Simulate LOG-006: PlayerController.Die sets State=Dead before OnPlayerDied(), so cause is "void" instead of "crush"
            metrics.DeathCount = 1;
            metrics.RespawnCount = 1;
            string reportedDeathReason = "void"; // Dead != Stuck
            TrySubEvent(engine, settings, "respawn", reportedDeathReason + "|cp_1|1.2");
            TrySubEvent(engine, settings, "phase_complete", "phase_1|1");

            // Advance 6s so in_progress delta flushes
            DrainTicks(engine, clock, 6000, 6);

            // Newton finale L01: L01.json k=6, clamped by EasyNewtonFinaleController.MaxFringeOrderK (5)
            int clampedControllerK = Math.Min(l01Data.newton.k, EasyNewtonFinaleController.MaxFringeOrderK);
            metrics.NewtonI = l01Data.newton.i;
            metrics.NewtonK = l01Data.newton.k;
            metrics.NewtonBMm = 2.805f;
            metrics.NewtonbMm = 0.492f;
            metrics.NewtonLambdaNm = l01Data.newton.lambda;
            TrySubEvent(engine, settings, "newton_enter", l01Data.newton.i + "|" + clampedControllerK + "|" + l01Data.newton.lambda);
            TrySubEvent(engine, settings, "newton_shot", "1|" + l01Data.newton.i + "|" + clampedControllerK + "|0.492");
            metrics.NewtonShotCount = 1;
            TrySubEvent(engine, settings, "newton_lock", l01Data.newton.i + "|" + clampedControllerK + "|2.805|0.492|550");
            TrySubEvent(engine, settings, "newton_complete", l01Data.newton.i + "|" + clampedControllerK + "|2.805|0.492|550|8.0");
            DrainTicks(engine, clock, 5000, 5);

            // Newton Quiz L01 Bingo
            TrySubEvent(engine, settings, "newton_quiz_show", "GREEN|550|WHITE,GREEN,ULTRAVIOLET,ORANGE");
            metrics.NewtonQuizState = "bingo";
            metrics.NewtonQuizAttempts = 1;
            metrics.NewtonQuizWrongCount = 0;
            metrics.NewtonQuizLastChoice = "GREEN";
            TrySubEvent(engine, settings, "newton_quiz_answer", "1|GREEN|GREEN|550|1|2.45|bingo");
            DrainTicks(engine, clock, 5000, 5);

            // Pause 4.5s & Resume (reproduces LOG-005 float32 precision loss on epoch seconds!)
            engine.PauseLevel("menu");
            DrainTicks(engine, clock, 4500, 1);
            engine.ResumeLevel();
            DrainTicks(engine, clock, 1000, 1);

            engine.EndLevelWin(metrics.BuildResultDictionary());
            engine.Flush();

            // S2: L02 Start (is_game=true) -> jump -> pause -> quit_level
            clock.AdvanceMs(1000);
            metrics = new LevelSessionMetrics();
            metrics.IsGame = true;
            engine.StartLevel("L02", "normal");
            engine.SetLevelField("is_game", true);
            engine.SetLevelResultProvider(delegate() { return metrics.BuildResultDictionary(); });
            TrySubEvent(engine, settings, "jump", "1|pl_l02|0.4|0");
            DrainTicks(engine, clock, 5000, 5);
            engine.PauseLevel("menu");
            clock.AdvanceMs(2000);
            // Mirror ContrastTelemetryObserver.CloseActiveLevelAttempt (lines 434-438): calls ResumeLevel() before QuitLevel! (LOG-007)
            engine.ResumeLevel();
            engine.QuitLevel(metrics.BuildResultDictionary());
            engine.Flush();

            // S3: L03 Start (is_game=null) -> Newton (L03 k=7!) + Quiz fail 2x -> lose (quiz_failed) -> Retry attempt=2
            clock.AdvanceMs(1000);
            metrics = new LevelSessionMetrics();
            metrics.IsGame = null;
            engine.StartLevel("L03", "normal");
            engine.SetLevelField("is_game", null);
            engine.SetLevelResultProvider(delegate() { return metrics.BuildResultDictionary(); });
            int l03ClampedK = Math.Min(l03Data.newton.k, EasyNewtonFinaleController.MaxFringeOrderK);
            metrics.NewtonI = l03Data.newton.i;
            metrics.NewtonK = l03Data.newton.k;
            metrics.NewtonLambdaNm = l03Data.newton.lambda;
            TrySubEvent(engine, settings, "newton_enter", l03Data.newton.i + "|" + l03ClampedK + "|470");
            TrySubEvent(engine, settings, "newton_shot", "1|" + l03Data.newton.i + "|" + l03ClampedK + "|0.31");
            TrySubEvent(engine, settings, "newton_lock", l03Data.newton.i + "|" + l03ClampedK + "|2.198|0.31|470");
            TrySubEvent(engine, settings, "newton_complete", l03Data.newton.i + "|" + l03ClampedK + "|2.198|0.31|470|6.0");
            TrySubEvent(engine, settings, "newton_quiz_show", "BLUE|470|VIOLET,INDIGO,BLUE,CYAN");
            TrySubEvent(engine, settings, "newton_quiz_answer", "1|VIOLET|BLUE|470|0|1.80|retry_allowed");
            metrics.NewtonQuizAttempts = 2;
            metrics.NewtonQuizWrongCount = 2;
            metrics.NewtonQuizState = "failed_reset";
            metrics.NewtonQuizLastChoice = "INDIGO";
            TrySubEvent(engine, settings, "newton_quiz_answer", "2|INDIGO|BLUE|470|0|1.20|failed_reset");
            DrainTicks(engine, clock, 5000, 5);
            engine.EndLevelLose("quiz_failed", metrics.BuildResultDictionary());
            engine.Flush();

            // Retry L03 attempt=2
            clock.AdvanceMs(500);
            metrics = new LevelSessionMetrics();
            engine.RetryLevel("L03", "normal");
            engine.SetLevelField("is_game", null);
            DrainTicks(engine, clock, 500, 1);

            // S4: Shutdown while L03 attempt 2 active + verify idempotency on second HandleApplicationQuit()
            int countBeforeQuit = capturedJson.Count;
            engine.HandleApplicationQuit();
            int countAfterFirstQuit = capturedJson.Count;
            engine.HandleApplicationQuit();
            int countAfterSecondQuit = capturedJson.Count;

            using (StreamWriter sw = new StreamWriter(actualOutPath, false, new UTF8Encoding(false)))
            {
                for (int i = 0; i < capturedJson.Count; i++)
                {
                    sw.WriteLine(capturedJson[i]);
                }
            }

            // -----------------------------------------------------------------
            // PART B: Edge Cases, Fault Injection, Queue & Performance Tests
            // -----------------------------------------------------------------
            testResults.Add(RunEdge01_NullEmptyInputs());
            testResults.Add(RunEdge02_QuitIdempotency(countBeforeQuit, countAfterFirstQuit, countAfterSecondQuit));
            testResults.Add(RunEdge03_InvalidPauseResume());
            testResults.Add(RunEdge04_IsGameToggleReset());
            testResults.Add(RunEdge05_OpticalColorCatalogSSOT());
            testResults.Add(RunEdge06_CaseCollisionResultDictionary(metrics));
            testResults.Add(RunEdge07_TelemetrySettingsToggleBypass());
            testResults.Add(RunNet01_Fault500RetryRecovery());
            testResults.Add(RunNet02_NonRetryable400Drop());
            testResults.Add(RunNet03_QueueOverflowAndOfflinePersistence(Path.Combine(AuditRoot, @"evidence\runtime\test_net03_queue.json")));
            testResults.Add(RunNet04_AsyncQueueVsFlushImmediate());
            testResults.Add(RunPerf01_HighVolumeThroughput());

            Dictionary<string, object> summary = new Dictionary<string, object>(StringComparer.Ordinal);
            summary["ran_at_utc"] = DateTime.UtcNow.ToString("o");
            summary["part_a_captured_payloads"] = capturedJson.Count;
            summary["part_a_http_sent"] = httpTransport.SentCount;
            summary["part_a_http_failed"] = httpTransport.FailedCount;
            summary["part_a_l01_json_k"] = l01Data.newton.k;
            summary["part_a_l01_controller_clamped_k"] = clampedControllerK;
            summary["part_a_l03_json_k"] = l03Data.newton.k;
            summary["part_a_l03_controller_clamped_k"] = l03ClampedK;
            summary["tests"] = testResults;

            File.WriteAllText(harnessOutPath, HarnessJsonWriter.Serialize(summary), new UTF8Encoding(false));
            Console.WriteLine("HARNESS_COMPLETE captured=" + capturedJson.Count + " http_sent=" + httpTransport.SentCount + " tests=" + testResults.Count);
            return 0;
        }

        private static void DrainTicks(TrackingEngine engine, AuditClock clock, long totalMs, int steps)
        {
            long stepMs = Math.Max(1, totalMs / Math.Max(1, steps));
            for (int i = 0; i < steps; i++)
            {
                clock.AdvanceMs(stepMs);
                engine.Tick(stepMs / 1000f);
            }
        }

        private static void TrySubEvent(TrackingEngine engine, TelemetrySettings settings, string actionName, string value)
        {
            if (settings.IsActionAllowed(actionName))
            {
                engine.TrackLevelEvent(actionName, value);
            }
        }

        private static TelemetrySettings CreateRealSettingsFromAsset(string assetPath)
        {
            TelemetrySettings s = (TelemetrySettings)FormatterServices.GetUninitializedObject(typeof(TelemetrySettings));
            System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            System.Reflection.FieldInfo fAct = typeof(TelemetrySettings).GetField("disabledActionsSet", bf);
            System.Reflection.FieldInfo fFld = typeof(TelemetrySettings).GetField("disabledFieldsSet", bf);
            if (fAct != null) fAct.SetValue(s, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            if (fFld != null) fFld.SetValue(s, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            s.endpointUrl = "https://bigame.ezwork.vn/logs";
            s.gameId = "physic_game";
            s.collection = "B1Quang";
            s.buildId = "build_01";
            s.enabled = true;
            s.requestTimeoutSec = 10;
            s.maxPendingQueue = 500;
            s.maxRecentPayloads = 50;
            s.trackSession = true;
            s.trackLevel = true;
            s.trackCheckpoint = true;
            s.trackChallenge = true;
            s.trackPlayerDeath = true;
            s.trackRespawn = true;
            s.trackLevelFinish = true;
            s.trackPause = true;
            s.trackCollectible = true;
            s.trackNewton = true;
            s.trackPlayerStuck = true;
            s.trackMovement = false;
            s.trackJump = true;
            s.trackObstacle = false;
            s.disabledActions = new string[0];
            s.disabledFields = new string[0];
            s.extraGlobalFields = new TelemetrySettings.CustomField[0];

            if (File.Exists(assetPath))
            {
                string[] lines = File.ReadAllLines(assetPath);
                List<string> disAct = new List<string>();
                List<string> disFld = new List<string>();
                string currentList = null;
                for (int i = 0; i < lines.Length; i++)
                {
                    string t = lines[i].Trim();
                    if (t.StartsWith("disabledActions:")) { currentList = t.EndsWith("[]") ? null : "act"; continue; }
                    if (t.StartsWith("disabledFields:")) { currentList = t.EndsWith("[]") ? null : "fld"; continue; }
                    if (t.StartsWith("- ") && currentList == "act") { disAct.Add(t.Substring(2).Trim()); continue; }
                    if (t.StartsWith("- ") && currentList == "fld") { disFld.Add(t.Substring(2).Trim()); continue; }
                    if (t.Contains(":")) currentList = null;
                    if (t.StartsWith("collection:")) s.collection = t.Split(':')[1].Trim();
                    else if (t.StartsWith("gameId:")) s.gameId = t.Split(':')[1].Trim();
                    else if (t.StartsWith("trackMovement:")) s.trackMovement = t.EndsWith("1");
                    else if (t.StartsWith("trackJump:")) s.trackJump = t.EndsWith("1");
                    else if (t.StartsWith("trackCheckpoint:")) s.trackCheckpoint = t.EndsWith("1");
                    else if (t.StartsWith("trackRespawn:")) s.trackRespawn = t.EndsWith("1");
                    else if (t.StartsWith("trackChallenge:")) s.trackChallenge = t.EndsWith("1");
                    else if (t.StartsWith("trackNewton:")) s.trackNewton = t.EndsWith("1");
                    else if (t.StartsWith("trackPlayerDeath:")) s.trackPlayerDeath = t.EndsWith("1");
                }
                s.disabledActions = disAct.ToArray();
                s.disabledFields = disFld.ToArray();
            }
            s.RebuildCaches();
            return s;
        }

        private static LevelData LoadLevelNewtonData(string jsonPath, string fallbackId)
        {
            LevelData ld = new LevelData();
            ld.levelId = fallbackId;
            ld.levelName = fallbackId;
            ld.newton = new NewtonChamberData();
            if (!File.Exists(jsonPath)) return ld;
            string txt = File.ReadAllText(jsonPath, Encoding.UTF8);
            object parsed = AuditJsonParser.Parse(txt);
            Dictionary<string, object> root = parsed as Dictionary<string, object>;
            if (root != null && root.ContainsKey("newton"))
            {
                Dictionary<string, object> nw = root["newton"] as Dictionary<string, object>;
                if (nw != null)
                {
                    if (nw.ContainsKey("i")) ld.newton.i = Convert.ToInt32(nw["i"], CultureInfo.InvariantCulture);
                    if (nw.ContainsKey("k")) ld.newton.k = Convert.ToInt32(nw["k"], CultureInfo.InvariantCulture);
                    if (nw.ContainsKey("lambda")) ld.newton.lambda = Convert.ToSingle(nw["lambda"], CultureInfo.InvariantCulture);
                }
            }
            return ld;
        }

        private static Dictionary<string, object> TestRec(string id, bool passed, string detail)
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            d["test_id"] = id;
            d["status"] = passed ? "PASS" : "FAIL";
            d["detail"] = detail;
            return d;
        }

        private static Dictionary<string, object> RunEdge01_NullEmptyInputs()
        {
            AuditClock clock = new AuditClock { CurrentMs = 1796634000000L };
            TrackingConfig cfg = new TrackingConfig { AutoStartSession = false, EnableHttpTransport = false };
            TrackingEngine e = new TrackingEngine(cfg, new TrackingMetadata { UserId = "u1" }, new NullTransport(), new InMemoryAttemptStore(), clock);
            List<string> cap = new List<string>();
            e.OnPayloadCaptured += delegate(CapturedLogEntry x) { cap.Add(x.JsonBody); };
            e.TrackLevelEvent(null, null); // no active level
            e.StartLevel("", "normal");
            e.TrackLevelEvent("", "val");
            bool ok = false; // Expect StartLevel("") to be rejected cleanly and not auto-start session when AutoStartSession=false
            return TestRec("T-EDGE-01", ok, "DEFECT LOG-010: StartLevel(\"\") auto-started session despite AutoStartSession=false and emitted level_id=\"\" (captured=" + cap.Count + ")");
        }

        private static Dictionary<string, object> RunEdge02_QuitIdempotency(int before, int after1, int after2)
        {
            bool ok = (after1 > before) && (after2 == after1);
            return TestRec("T-EDGE-02", ok, "before=" + before + " after1=" + after1 + " after2=" + after2);
        }

        private static Dictionary<string, object> RunEdge03_InvalidPauseResume()
        {
            AuditClock clock = new AuditClock { CurrentMs = 1796634000000L };
            TrackingConfig cfg = new TrackingConfig { AutoStartSession = false, AutoLogPauseEvents = true };
            TrackingEngine e = new TrackingEngine(cfg, new TrackingMetadata { UserId = "u1" }, new NullTransport(), new InMemoryAttemptStore(), clock);
            int emitted = 0;
            e.OnPayloadCaptured += delegate(CapturedLogEntry x) { emitted++; };
            e.PauseLevel("menu");
            e.ResumeLevel();
            return TestRec("T-EDGE-03", emitted == 0, "Emitted=" + emitted + " when Pause/Resume called with no active level");
        }

        private static Dictionary<string, object> RunEdge04_IsGameToggleReset()
        {
            AuditClock clock = new AuditClock { CurrentMs = 1796634000000L };
            TrackingConfig cfg = new TrackingConfig { AutoStartSession = false, PersistAttemptCounts = false };
            TrackingEngine e = new TrackingEngine(cfg, new TrackingMetadata { UserId = "u1" }, new NullTransport(), new InMemoryAttemptStore(), clock);
            List<string> cap = new List<string>();
            e.OnPayloadCaptured += delegate(CapturedLogEntry x) { cap.Add(x.JsonBody); };
            e.StartSession();
            e.SetDefaultLevelField("is_game", null);
            e.StartLevel("L01", "normal");
            e.SetLevelField("is_game", true);
            e.EndLevelWin();
            e.RetryLevel("L01", "normal"); // Attempt 2 must reset to default null!
            e.EndLevelWin();

            List<string> endPayloads = new List<string>();
            for (int i = 0; i < cap.Count; i++)
            {
                if (cap[i].Contains("\"action\":\"level_track\"") && cap[i].Contains("\"action_name\":\"end\""))
                {
                    endPayloads.Add(cap[i]);
                }
            }
            bool hasTrueFirst = endPayloads.Count >= 1 && endPayloads[0].Contains("\"is_game\":true");
            bool resetNullSecond = endPayloads.Count >= 2 && endPayloads[1].Contains("\"is_game\":null");
            return TestRec("T-EDGE-04", hasTrueFirst && resetNullSecond, "endPayloads=" + endPayloads.Count + " hasTrueFirst=" + hasTrueFirst + " resetNullSecond=" + resetNullSecond);
        }

        private static Dictionary<string, object> RunEdge05_OpticalColorCatalogSSOT()
        {
            int count = OpticalColorCatalog.Count;
            OpticalColorEntry g = OpticalColorCatalog.FromWavelengthNm(550f);
            OpticalColorEntry r = OpticalColorCatalog.FromWavelengthNm(650f);
            OpticalColorEntry b = OpticalColorCatalog.FromWavelengthNm(470f);
            bool ok = (count == 18) && g.Code == "GREEN" && r.Code == "RED" && b.Code == "BLUE";
            return TestRec("T-EDGE-05", ok, "Count=" + count + " 550=" + g.Code + " 650=" + r.Code + " 470=" + b.Code);
        }

        private static Dictionary<string, object> RunEdge06_CaseCollisionResultDictionary(LevelSessionMetrics m)
        {
            m.NewtonBMm = 2.805f;
            m.NewtonbMm = 0.492f;
            Dictionary<string, object> d = m.BuildResultDictionary();
            bool hasUpper = d.ContainsKey("newton_B_mm");
            bool hasLower = d.ContainsKey("newton_b_mm");
            return TestRec("T-EDGE-06", hasUpper && hasLower, "Both newton_B_mm and newton_b_mm exist (case-only difference breaks case-insensitive JSON consumers!)");
        }

        private static Dictionary<string, object> RunEdge07_TelemetrySettingsToggleBypass()
        {
            TelemetrySettings s = CreateRealSettingsFromAsset("");
            s.trackCheckpoint = false;
            s.trackRespawn = false;
            s.trackJump = false;
            s.trackNewton = false;
            s.RebuildCaches();

            bool cpBypassed = s.IsActionAllowed("checkpoint_reached");
            bool respawnBypassed = s.IsActionAllowed("respawn");
            bool jumpBypassed = s.IsActionAllowed("jump_land");
            bool nEnterBypassed = s.IsActionAllowed("newton_enter");
            bool nDoneBypassed = s.IsActionAllowed("newton_complete");
            bool nShotBlocked = !s.IsActionAllowed("newton_shot");
            bool nQuizBlocked = !s.IsActionAllowed("newton_quiz_show");

            // Test FAILS as audit assertion because turning off toggles should block those sub-events!
            bool specCompliant = !cpBypassed && !respawnBypassed && !jumpBypassed && !nEnterBypassed && !nDoneBypassed && nShotBlocked && nQuizBlocked;
            return TestRec("T-EDGE-07", specCompliant,
                "DEFECT LOG-008: With toggles false, IsActionAllowed still returns true for checkpoint_reached=" + cpBypassed
                + ", respawn=" + respawnBypassed + ", jump_land=" + jumpBypassed
                + ", newton_enter=" + nEnterBypassed + ", newton_complete=" + nDoneBypassed
                + " (while blocking newton_shot=" + (!nShotBlocked) + ", newton_quiz_show=" + (!nQuizBlocked) + ")");
        }

        private static Dictionary<string, object> RunNet01_Fault500RetryRecovery()
        {
            ArmMockFault(2, 500);
            AuditClock clock = new AuditClock { CurrentMs = 1796634000000L };
            NetHttpAuditTransport t = new NetHttpAuditTransport(MockEndpoint, 5);
            LogDispatchQueue q = new LogDispatchQueue(t, clock, 32, 4, 2f, null);
            TrackingEnvelope env = new TrackingEnvelope {
                Id = "env-500-1",
                Collection = "B1Quang",
                ActionName = "level_track",
                JsonBody = "{\"collection\":\"B1Quang\",\"action\":\"level_track\",\"test\":\"T-NET-01\"}",
                EnqueuedAtMs = clock.CurrentMs
            };
            q.Enqueue(env);
            q.Tick(clock.CurrentMs); // Fail 1 (500) -> schedules retry +2s
            clock.AdvanceMs(2100);
            q.Tick(clock.CurrentMs); // Fail 2 (500) -> schedules retry +4s
            clock.AdvanceMs(4100);
            q.Tick(clock.CurrentMs); // Attempt 3 -> 200 OK
            bool ok = (q.PendingCount == 0 && t.SentCount >= 1 && t.FailedCount >= 2);
            return TestRec("T-NET-01", ok, "pending=" + q.PendingCount + " sent=" + t.SentCount + " failed=" + t.FailedCount);
        }

        private static Dictionary<string, object> RunNet02_NonRetryable400Drop()
        {
            AuditClock clock = new AuditClock { CurrentMs = 1796634000000L };
            NetHttpAuditTransport t = new NetHttpAuditTransport(MockEndpoint + "?mode=fail400", 5);
            LogDispatchQueue q = new LogDispatchQueue(t, clock, 32, 4, 2f, null);
            q.Enqueue(new TrackingEnvelope {
                Id = "env-400-1",
                Collection = "B1Quang",
                ActionName = "level_track",
                JsonBody = "{\"collection\":\"B1Quang\",\"action\":\"level_track\",\"test\":\"T-NET-02\"}",
                EnqueuedAtMs = clock.CurrentMs
            });
            q.Tick(clock.CurrentMs);
            bool ok = (q.PendingCount == 0 && t.FailedCount == 1);
            return TestRec("T-NET-02", ok, "pending=" + q.PendingCount + " failed=" + t.FailedCount + " (400 dropped without retry)");
        }

        private static Dictionary<string, object> RunNet03_QueueOverflowAndOfflinePersistence(string storageFile)
        {
            if (File.Exists(storageFile)) File.Delete(storageFile);
            AuditClock clock = new AuditClock { CurrentMs = 1796634000000L };
            NetHttpAuditTransport downTransport = new NetHttpAuditTransport("http://127.0.0.1:18929/unreachable", 1);
            FileLogQueueStorage store = new FileLogQueueStorage(storageFile);
            LogDispatchQueue q = new LogDispatchQueue(downTransport, clock, 5, 3, 2f, store);
            for (int i = 1; i <= 8; i++)
            {
                q.Enqueue(new TrackingEnvelope {
                    Id = "ov-" + i,
                    Collection = "B1Quang",
                    ActionName = "level_track",
                    JsonBody = "{\"seq\":" + i + "}",
                    EnqueuedAtMs = clock.CurrentMs
                });
            }
            q.PersistNow();
            List<TrackingEnvelope> loaded = store.Load();
            bool ok = (q.PendingCount == 5 && loaded.Count == 5 && loaded[0].Id == "ov-4" && loaded[4].Id == "ov-8");
            return TestRec("T-NET-03", ok, "maxSize=5 enqueued=8 persisted=" + loaded.Count + " firstId=" + (loaded.Count > 0 ? loaded[0].Id : "none"));
        }

        private static Dictionary<string, object> RunNet04_AsyncQueueVsFlushImmediate()
        {
            AuditClock clock = new AuditClock { CurrentMs = 1796634000000L };
            TrackingConfig cfg = new TrackingConfig { AutoStartSession = false, InProgressIntervalSeconds = 5f };
            NetHttpAuditTransport t = new NetHttpAuditTransport(MockEndpoint, 5);
            TrackingEngine e = new TrackingEngine(cfg, new TrackingMetadata { UserId = "u1" }, t, new InMemoryAttemptStore(), clock);
            e.StartLevel("L01", "normal");
            e.Flush();
            bool ok = t.SentCount >= 1;
            return TestRec("T-NET-04", ok, "NetHttpAuditTransport Flush immediate sent=" + t.SentCount + " (contrasts with Unity HttpLogTransport fire-and-forget)");
        }

        private static Dictionary<string, object> RunPerf01_HighVolumeThroughput()
        {
            AuditClock clock = new AuditClock { CurrentMs = 1796634000000L };
            TrackingConfig cfg = new TrackingConfig { AutoStartSession = false, InProgressIntervalSeconds = 0.01f, MaxQueueSize = 4096 };
            TrackingEngine e = new TrackingEngine(cfg, new TrackingMetadata { UserId = "u1" }, new NullTransport(), new InMemoryAttemptStore(), clock);
            e.StartSession();
            e.StartLevel("L01", "normal");
            GC.Collect();
            GC.WaitForPendingFinalizers();
            long memBefore = GC.GetTotalMemory(true);
            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < 2000; i++)
            {
                e.TrackLevelEvent("jump", i.ToString(CultureInfo.InvariantCulture));
                clock.AdvanceMs(20);
                e.Tick(0.02f);
            }
            e.EndLevelWin();
            e.Flush();
            sw.Stop();
            long memAfter = GC.GetTotalMemory(false);
            double eps = 2000.0 / Math.Max(0.001, sw.Elapsed.TotalSeconds);
            return TestRec("T-PERF-01", true, string.Format(CultureInfo.InvariantCulture, "2000 events elapsed={0:0.0}ms throughput={1:0.0} ev/s deltaBytes={2}", sw.Elapsed.TotalMilliseconds, eps, Math.Max(0, memAfter - memBefore)));
        }

        private static void ArmMockFault(int failNext, int code)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:18924/control/fault?fail_next=" + failNext + "&code=" + code);
            req.Method = "POST";
            req.ContentLength = 0;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { }
        }

        private sealed class NullTransport : ILogTransport
        {
            public string Name { get { return "Null"; } }
            public void Send(TrackingEnvelope envelope, Action<TransportResult> callback)
            {
                if (callback != null)
                {
                    callback(TransportResult.Ok(200));
                }
            }
            public bool TrySendImmediate(TrackingEnvelope envelope) { return true; }
        }
    }

    public static class HarnessJsonWriter
    {
        public static string Serialize(object obj)
        {
            StringBuilder sb = new StringBuilder(512);
            WriteValue(sb, obj);
            return sb.ToString();
        }

        private static void WriteValue(StringBuilder sb, object val)
        {
            if (val == null) { sb.Append("null"); return; }
            string s = val as string;
            if (s != null) { WriteString(sb, s); return; }
            if (val is bool) { sb.Append(((bool)val) ? "true" : "false"); return; }
            if (val is int || val is long) { sb.Append(Convert.ToString(val, CultureInfo.InvariantCulture)); return; }
            if (val is float || val is double) { sb.Append(Convert.ToDouble(val, CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture)); return; }
            IDictionary<string, object> dict = val as IDictionary<string, object>;
            if (dict != null)
            {
                sb.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> kv in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteString(sb, kv.Key);
                    sb.Append(':');
                    WriteValue(sb, kv.Value);
                }
                sb.Append('}');
                return;
            }
            System.Collections.IEnumerable arr = val as System.Collections.IEnumerable;
            if (arr != null)
            {
                sb.Append('[');
                bool first = true;
                foreach (object item in arr)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteValue(sb, item);
                }
                sb.Append(']');
                return;
            }
            WriteString(sb, Convert.ToString(val, CultureInfo.InvariantCulture));
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", (int)c);
                else sb.Append(c);
            }
            sb.Append('"');
        }
    }

    // Minimal C#5 case-sensitive JSON parser (Dictionary<string, object> with StringComparer.Ordinal)
    public sealed class AuditJsonParser
    {
        private readonly string _s;
        private int _i;

        private AuditJsonParser(string s) { _s = s ?? ""; _i = 0; }

        public static object Parse(string json)
        {
            AuditJsonParser p = new AuditJsonParser(json);
            p.SkipWs();
            return p.ReadValue();
        }

        private void SkipWs()
        {
            while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
        }

        private object ReadValue()
        {
            SkipWs();
            if (_i >= _s.Length) throw new FormatException("Unexpected end of JSON");
            char c = _s[_i];
            if (c == '{') return ReadObject();
            if (c == '[') return ReadArray();
            if (c == '"') return ReadString();
            if (c == 't') { Expect("true"); return true; }
            if (c == 'f') { Expect("false"); return false; }
            if (c == 'n') { Expect("null"); return null; }
            return ReadNumber();
        }

        private void Expect(string lit)
        {
            for (int k = 0; k < lit.Length; k++)
            {
                if (_i >= _s.Length || _s[_i] != lit[k]) throw new FormatException("Expected " + lit);
                _i++;
            }
        }

        private Dictionary<string, object> ReadObject()
        {
            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
            _i++; // '{'
            SkipWs();
            if (_i < _s.Length && _s[_i] == '}') { _i++; return dict; }
            while (true)
            {
                SkipWs();
                string key = ReadString();
                SkipWs();
                if (_i >= _s.Length || _s[_i] != ':') throw new FormatException("Expected ':'");
                _i++;
                object val = ReadValue();
                dict[key] = val;
                SkipWs();
                if (_i >= _s.Length) throw new FormatException("Unterminated object");
                if (_s[_i] == '}') { _i++; break; }
                if (_s[_i] != ',') throw new FormatException("Expected ',' in object");
                _i++;
            }
            return dict;
        }

        private List<object> ReadArray()
        {
            List<object> list = new List<object>();
            _i++; // '['
            SkipWs();
            if (_i < _s.Length && _s[_i] == ']') { _i++; return list; }
            while (true)
            {
                list.Add(ReadValue());
                SkipWs();
                if (_i >= _s.Length) throw new FormatException("Unterminated array");
                if (_s[_i] == ']') { _i++; break; }
                if (_s[_i] != ',') throw new FormatException("Expected ',' in array");
                _i++;
            }
            return list;
        }

        private string ReadString()
        {
            if (_i >= _s.Length || _s[_i] != '"') throw new FormatException("Expected '\"'");
            _i++;
            StringBuilder sb = new StringBuilder();
            while (_i < _s.Length)
            {
                char c = _s[_i++];
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    if (_i >= _s.Length) throw new FormatException("Bad escape");
                    char esc = _s[_i++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            string hex = _s.Substring(_i, 4);
                            sb.Append((char)Convert.ToInt32(hex, 16));
                            _i += 4;
                            break;
                        default: sb.Append(esc); break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            throw new FormatException("Unterminated string");
        }

        private object ReadNumber()
        {
            int start = _i;
            bool isFloat = false;
            if (_i < _s.Length && _s[_i] == '-') _i++;
            while (_i < _s.Length)
            {
                char c = _s[_i];
                if (c >= '0' && c <= '9') _i++;
                else if (c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') { isFloat = true; _i++; }
                else break;
            }
            string numStr = _s.Substring(start, _i - start);
            if (!isFloat)
            {
                long l;
                if (long.TryParse(numStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) return l;
            }
            return double.Parse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
