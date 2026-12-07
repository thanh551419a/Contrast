using System;
using System.Collections.Generic;
using System.Globalization;
using Contrast.Color;
using Contrast.Data;
using Contrast.Level;
using Contrast.Player;
using UnityEngine;

namespace Contrast.Telemetry
{
    /// <summary>
    /// Lookup and conversion helpers aligned with "Log_Game Vật Lý Quang - bài 1"
    /// and "Mapping_Contrast - bài 1" (L01, L02, L03, CP0..CP8, HTML object IDs, Quang Điểm, Newton).
    /// </summary>
    public static class ContrastSpecMapping
    {
        public const float HtmlPixelsPerUnityUnit = 64f;

        private static readonly string[] L01PlatformHtmlIds =
        {
            "L01_START_FLOOR_BLACK", // 0
            "item_mvhsvutn_1",       // 1: Cửa trắng đầu (WHITE)
            "L01_CP1_FLOOR_GRAY",    // 2
            "L01_MID_FLOOR_BLACK",   // 3
            "item_mvhsx75h_4",       // 4: Cửa đen (BLACK)
            "item_mvhsyr8t_7",       // 5: Bệ GRAY thấp (CP2)
            "item_mvhszcke_8",       // 6: Bệ rời đi lên 1 (WHITE)
            "item_mvhszkrh_9",       // 7: Bệ rời đi lên 2 (WHITE, CP3)
            "item_mvhszos4_a",       // 8: Cửa đen cao (BLACK)
            "item_mvht1ljj_c",       // 9: Bệ WHITE kế tiếp (CP4)
            "item_mvht241o_d",       // 10: Bệ BLACK dải cuối
            "item_mvht2hrm_e",       // 11: Cửa trắng cuối (WHITE)
            "item_mvht2mhk_f",       // 12: Bệ WHITE trước FIXED
            "item_mvhtci4u_g",       // 13: Bệ GRAY dải cuối
            "item_mvhtg97m_h",       // 14: Bệ FIXED cuối (CP5)
            "item_mvhtkgzc_i"        // 15: Cửa xám sau CP1 (GRAY)
        };

        private static readonly string[] L02PlatformHtmlIds =
        {
            "L02_A_START_BLACK",      // 0: Bệ BLACK đầu
            "L02_A_EXIT_BLACK",       // 1: Bệ BLACK phía trên
            "L02_B_GHOST_WHITE",      // 2: Bệ WHITE phía dưới (CP1)
            "L02_B_EXIT_BLACK",       // 3: Bệ BLACK cao hơn (CP2)
            "L02_C_GHOST_WHITE",      // 4: Bệ sau vách FIXED (material BLACK)
            "item_mvjq7ws3_1",        // 5: Bệ cầu thang WHITE (CP3)
            "item_mvjqox0s_2",        // 6: Vách cố định FIXED
            "L02_STAIR_GRAY",         // 7: Bệ cầu thang GRAY
            "L02_STAIR_BLACK",        // 8: Bệ cầu thang BLACK
            "L02_TOP_BLACK_RUN",      // 9: Bệ BLACK dài trên (CP4)
            "L02_SECRET_UNDER_WHITE", // 10: Bệ nhánh dưới
            "L02_SAME_COLOR_WALL",    // 11: Cửa BLACK sau CP4
            "L02_DESCEND_BLACK_1",    // 12
            "L02_DESCEND_BLACK_2",    // 13
            "item_mvnkc26j_1",        // 14: Bệ FIXED trước Newton
            "L02_STAIR_UPPER_GRAY"    // 15
        };

        private static readonly string[] L03PlatformHtmlIds =
        {
            "L03_A_START_WHITE",      // 0: Sàn WHITE đầu
            "L03_A_LAND_GRAY",        // 1: Sàn GRAY tầng 2
            "L03_B_GRAY_ALCOVE",      // 2: Sàn GRAY dưới ngách
            "L03_B_ALCOVE_FLOOR",     // 3: Sàn ngách FIXED (CP2)
            "L03_B_ALCOVE_CEILING",   // 4: Trần ngách FIXED
            "L03_B_ALCOVE_WALL",      // 5: Tường ngách FIXED
            "item_mvnnogav_3",        // 6: Bệ BLACK ở y=787 (CP1)
            "L03_A_LEFT_WALL_FIXED",  // 7
            "L03_A_RIGHT_WALL_FIXED", // 8
            "item_mvnnvh3q_6",        // 9: Bệ rời WHITE trên
            "item_mvnnwc4e_7",        // 10: Bệ rời GRAY giữa
            "item_mvnocock_8",        // 11: Bệ rời WHITE dưới (CP3)
            "item_mvnodpwx_a",        // 12: Bệ BLACK di chuyển dọc
            "item_mvnon53h_c",        // 13: Bệ GRAY giữa hai vách FIXED
            "item_mvnongn3_d",        // 14: Vách FIXED phải
            "item_mvnoma2x_b",        // 15: Vách FIXED trái (CP4)
            "item_mvnoplkv_f",        // 16: Bệ GRAY cao sau CP4
            "item_mvnoqbwi_g",        // 17: Bệ WHITE vận chuyển chéo lên FIXED
            "item_mvnoyg6s_i",        // 18: Bệ WHITE thấp (CP5)
            "item_mvnp04d2_k",        // 19: Bệ GRAY dải 3 màu
            "item_mvnp1axm_m",        // 20: Bệ BLACK dải 3 màu (CP6)
            "item_mvnozyzu_j",        // 21: Cửa GRAY dải 3 màu
            "item_mvnp12mm_l",        // 22: Cửa BLACK dải 3 màu
            "item_mvnp9eab_n",        // 23: Vách FIXED cuối dải 3 màu
            "item_mvnp9r6r_o",        // 24: Bệ BLACK chuyển động chéo
            "item_mvnpcctq_p",        // 25: Bệ GRAY thấp đích (CP7)
            "item_mvnpp93j_q"         // 26: Bệ FIXED cuối trước Newton (CP8)
        };

        public static string NormalizeLevelId(string rawLevelId)
        {
            if (string.IsNullOrEmpty(rawLevelId))
                return "L01";

            switch (rawLevelId.Trim().ToUpperInvariant())
            {
                case "L01":
                case "L1":
                case "LEVEL_01":
                case "LEVEL1":
                    return "L01";
                case "L02":
                case "L2":
                case "LEVEL_02":
                case "LEVEL2":
                case "MAP2":
                case "EASY_LEVEL":
                    return "L02";
                case "L03":
                case "L3":
                case "LEVEL_03":
                case "LEVEL3":
                    return "L03";
                default:
                    return rawLevelId.Trim();
            }
        }

        public static string FormatCheckpointId(int checkpointIndex)
        {
            return $"CP{Mathf.Max(0, checkpointIndex)}";
        }

        public static int GetDesignCheckpointTotal(string levelId, int fallbackCount)
        {
            switch (NormalizeLevelId(levelId))
            {
                case "L01": return 5;
                case "L02": return 4;
                case "L03": return 8;
                default: return Mathf.Max(0, fallbackCount);
            }
        }

        public static int GetDesignCollectibleTotal(string levelId, int fallbackCount)
        {
            switch (NormalizeLevelId(levelId))
            {
                case "L01": return 2;
                case "L02": return 2;
                case "L03": return 3;
                default: return Mathf.Max(0, fallbackCount);
            }
        }

        public static string FormatPhaseState(float intensity)
        {
            if (intensity >= 0.78f)
                return "BRIGHT";
            if (intensity <= 0.22f)
                return "DARK";
            return "TUNING";
        }

        public static string FormatMaterial(ColorPlatform plat)
        {
            if (plat == null)
                return "null";
            if (plat.IsUniversal)
                return "FIXED";
            switch (plat.Logical)
            {
                case LogicalColor.White: return "WHITE";
                case LogicalColor.Gray: return "GRAY";
                case LogicalColor.Black: return "BLACK";
                default: return "FIXED";
            }
        }

        public static string ResolveHtmlObjectId(string levelId, ColorPlatform plat)
        {
            if (plat == null)
                return "null";

            string rawName = plat.name ?? string.Empty;
            if (rawName.IndexOf("OrbitPlatform_K", StringComparison.OrdinalIgnoreCase) >= 0)
                return "E_ORBIT_K";
            if (rawName.IndexOf("OrbitPlatform_I", StringComparison.OrdinalIgnoreCase) >= 0)
                return "E_ORBIT_I";

            if (rawName.StartsWith("ColorPlatform_", StringComparison.Ordinal))
            {
                string idxPart = rawName.Substring("ColorPlatform_".Length);
                if (int.TryParse(idxPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) && idx >= 0)
                {
                    string normLvl = NormalizeLevelId(levelId);
                    if (normLvl == "L01" && idx < L01PlatformHtmlIds.Length)
                        return L01PlatformHtmlIds[idx];
                    if (normLvl == "L02" && idx < L02PlatformHtmlIds.Length)
                        return L02PlatformHtmlIds[idx];
                    if (normLvl == "L03" && idx < L03PlatformHtmlIds.Length)
                        return L03PlatformHtmlIds[idx];
                }
            }

            return rawName.Replace('|', '_');
        }

        public static string ResolveCollectibleConfigId(string levelId, string rawId, int ordinal1Based)
        {
            if (!string.IsNullOrEmpty(rawId))
                return rawId.Replace('|', '_');

            string normLvl = NormalizeLevelId(levelId);
            if (normLvl == "L01")
                return ordinal1Based == 1 ? "item_mvnivkti_1" : "item_mvnivvcv_2";
            if (normLvl == "L02")
                return ordinal1Based == 1 ? "item_mvni3tly_1" : "L02_QD02_SECRET_UNDER_BLACK";
            if (normLvl == "L03")
            {
                if (ordinal1Based == 1) return "L03_QD01_NGACH_GRAY";
                if (ordinal1Based == 2) return "item_mvnod5fd_9";
                return "item_mvnopbeo_e";
            }
            return $"{normLvl}_QD{ordinal1Based:D2}";
        }

        public static float ToHtmlWorldX(float unityX)
        {
            return (float)Math.Round(unityX * HtmlPixelsPerUnityUnit, 1, MidpointRounding.AwayFromZero);
        }

        public static float ToHtmlWorldY(float unityY)
        {
            return (float)Math.Round(-unityY * HtmlPixelsPerUnityUnit, 1, MidpointRounding.AwayFromZero);
        }

        public static string FormatFloat(float value, int maxDecimals = 3)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return "0";
            double rounded = Math.Round(value, maxDecimals, MidpointRounding.AwayFromZero);
            return rounded.ToString("0." + new string('#', Mathf.Max(1, maxDecimals)), CultureInfo.InvariantCulture);
        }

        public static string FormatNewtonStep(NewtonFinaleStep step)
        {
            switch (step)
            {
                case NewtonFinaleStep.CaptureK: return "K";
                case NewtonFinaleStep.CaptureI: return "I";
                case NewtonFinaleStep.CaptureKp: return "KP";
                default: return null;
            }
        }
    }

    /// <summary>
    /// Per-attempt state and counters aligned with "Log_Game Vật Lý Quang - bài 1" (Schema D51 &amp; D55).
    /// Accumulates across deaths/respawns within a single level attempt and resets on start/retry.
    /// </summary>
    public sealed class LevelSessionMetrics
    {
        // Timing
        public long LevelStartUnixMs { get; private set; }
        public float LevelElapsedSec { get; private set; }
        public float NewtonEnterTimeSec { get; set; }

        // Checkpoints (CP0 = spawn, CP1..CP8 = checkpoints)
        public string LastCheckpointId { get; set; } = "CP0";
        public int CheckpointIndex { get; set; }
        public int CheckpointReachedCount { get; set; }
        public int CheckpointTotal { get; set; }

        // Player state snapshot
        public Vector2 LastUnityPos { get; set; }
        public float WorldXHtml { get; set; }
        public float WorldYHtml { get; set; }
        public float PhaseRad { get; set; }
        public float Intensity { get; set; } = 1f;
        public string PhaseState { get; set; } = "BRIGHT";
        public string LastGroundedObjectId { get; set; }

        // Counters (D55)
        public int DeathCount { get; set; }
        public int RespawnCount { get; set; }
        public int TotalJumps { get; set; }
        public int TuneCount { get; set; }
        public int PhaseSwitchCount { get; set; }
        public int PhasePassCount { get; set; }

        // Continuous phase_tune state
        public bool IsTuningPhase { get; set; }
        public int CurrentTuneDir { get; set; }
        public string TuneStartState { get; set; }
        public float TuneStartPhaseRad { get; set; }
        public float TuneDurationSec { get; set; }

        // Active jump state (jump_land / jump_fail)
        public bool HasActiveJump { get; set; }
        public int ActiveJumpNumber { get; set; }
        public string ActiveJumpId { get; set; }
        public string JumpTakeoffObjectId { get; set; }
        public string JumpTakeoffState { get; set; }
        public float JumpAirTimeSec { get; set; }

        // Death / Respawn pairing
        public bool WaitingForRespawn { get; set; }
        public string PendingDeathId { get; set; }
        public float DeathRealtime { get; set; }

        // Collectibles (D55)
        public int CollectibleTotal { get; set; }
        public readonly List<string> CollectibleOwnedStartIds = new List<string>();
        public readonly List<string> CollectibleNewIds = new List<string>();
        public readonly List<string> CollectibleOwnedIds = new List<string>();
        public readonly HashSet<string> SeenCollectiblesInAttempt = new HashSet<string>(StringComparer.Ordinal);

        // Phase pass & phase blocked deduplication sets
        public readonly HashSet<string> ActivePassOverlaps = new HashSet<string>(StringComparer.Ordinal);
        public string LastBlockedXObjectId { get; set; }
        public string LastBlockedYObjectId { get; set; }

        // Newton state (D55)
        public string NewtonState { get; set; } = "not_entered";
        public string NewtonStep { get; set; } = "K";
        public int NewtonI { get; set; }
        public int NewtonK { get; set; }
        public string NewtonOrbitStart { get; set; } = "auto";
        public bool NewtonDockActive { get; set; }
        public readonly List<string> NewtonLockedSteps = new List<string>();
        public int NewtonShotCount { get; set; }
        public int NewtonWrongShotCount { get; set; }
        public float? NewtonAxisAngleRad { get; set; }
        public float? NewtonBMm { get; set; }
        public float? NewtonbMm { get; set; }
        public float? NewtonLambdaNm { get; set; }
        public bool NewtonEnterLogged { get; set; }
        public bool NewtonCompleteLogged { get; set; }
        public string LastGroundedNewtonRailRole { get; set; }

        // Newton wavelength quiz state (not_reached | skipped | shown | passed | failed) & counters
        public string NewtonQuizState { get; set; } = "not_reached";
        public int NewtonQuizAttempts { get; set; }
        public int NewtonQuizWrongCount { get; set; }
        public string NewtonQuizLastChoice { get; set; }
        public float QuizLastPromptTimeSec { get; set; }

        // Top-level level_track engagement flag: null by default, true on real play input, false if completed while still null
        public bool? IsGame { get; set; }

        private int prevJumpsExecuted;
        private int prevJumpRequests;

        public void ResetAttempt(
            string levelId,
            LevelData data,
            PlayerController pc,
            IReadOnlyList<string> ownedAtStartIds,
            long nowMs)
        {
            LevelStartUnixMs = nowMs;
            LevelElapsedSec = 0f;
            NewtonEnterTimeSec = 0f;

            LastCheckpointId = "CP0";
            CheckpointIndex = 0;
            CheckpointReachedCount = 0;
            int rawCpCount = data != null && data.checkPoint != null ? data.checkPoint.Length : 0;
            CheckpointTotal = ContrastSpecMapping.GetDesignCheckpointTotal(levelId, rawCpCount);

            Vector2 spawnPos = (data != null && data.startPos != null && data.startPos.position != null)
                ? data.startPos.position.ToVector2()
                : (pc != null ? (Vector2)pc.transform.position : Vector2.zero);

            LastUnityPos = spawnPos;
            WorldXHtml = ContrastSpecMapping.ToHtmlWorldX(spawnPos.x);
            WorldYHtml = ContrastSpecMapping.ToHtmlWorldY(spawnPos.y);

            PhaseRad = pc != null ? PlayerController.WrapPhase(pc.CurrentPhase) : 0f;
            Intensity = pc != null ? pc.CurrentIntensity : 1f;
            PhaseState = ContrastSpecMapping.FormatPhaseState(Intensity);
            LastGroundedObjectId = null;

            DeathCount = 0;
            RespawnCount = 0;
            TotalJumps = 0;
            TuneCount = 0;
            PhaseSwitchCount = 0;
            PhasePassCount = 0;

            IsTuningPhase = false;
            CurrentTuneDir = 0;
            TuneStartState = PhaseState;
            TuneStartPhaseRad = PhaseRad;
            TuneDurationSec = 0f;

            HasActiveJump = false;
            ActiveJumpNumber = 0;
            ActiveJumpId = null;
            JumpTakeoffObjectId = null;
            JumpTakeoffState = PhaseState;
            JumpAirTimeSec = 0f;
            prevJumpsExecuted = pc != null ? pc.TotalJumpsExecuted : 0;
            prevJumpRequests = pc != null ? pc.TotalJumpRequests : 0;
            IsGame = null;

            WaitingForRespawn = false;
            PendingDeathId = null;
            DeathRealtime = 0f;

            int rawColCount = data != null && data.collectibles != null ? data.collectibles.Length : 0;
            CollectibleTotal = ContrastSpecMapping.GetDesignCollectibleTotal(levelId, rawColCount);
            CollectibleOwnedStartIds.Clear();
            CollectibleNewIds.Clear();
            CollectibleOwnedIds.Clear();
            SeenCollectiblesInAttempt.Clear();

            if (ownedAtStartIds != null)
            {
                for (int i = 0; i < ownedAtStartIds.Count; i++)
                {
                    string id = ownedAtStartIds[i];
                    if (!string.IsNullOrEmpty(id) && !CollectibleOwnedStartIds.Contains(id))
                    {
                        CollectibleOwnedStartIds.Add(id);
                        CollectibleOwnedIds.Add(id);
                    }
                }
            }

            ActivePassOverlaps.Clear();
            LastBlockedXObjectId = null;
            LastBlockedYObjectId = null;

            NewtonState = "not_entered";
            NewtonStep = "K";
            NewtonI = (data != null && data.newton != null && data.newton.i > 0) ? data.newton.i : 2;
            NewtonK = (data != null && data.newton != null && data.newton.k > 0) ? data.newton.k : 4;
            string normLvl = ContrastSpecMapping.NormalizeLevelId(levelId);
            NewtonOrbitStart = normLvl == "L02"
                ? "dock"
                : ((data != null && data.newton != null && !string.IsNullOrEmpty(data.newton.orbitStart))
                    ? data.newton.orbitStart.ToLowerInvariant()
                    : "auto");
            NewtonDockActive = NewtonOrbitStart != "dock";
            NewtonLockedSteps.Clear();
            NewtonShotCount = 0;
            NewtonWrongShotCount = 0;
            NewtonAxisAngleRad = null;
            NewtonBMm = null;
            NewtonbMm = null;
            NewtonLambdaNm = null;
            NewtonEnterLogged = false;
            NewtonCompleteLogged = false;
            LastGroundedNewtonRailRole = null;

            NewtonQuizState = "not_reached";
            NewtonQuizAttempts = 0;
            NewtonQuizWrongCount = 0;
            NewtonQuizLastChoice = null;
            QuizLastPromptTimeSec = 0f;
        }

        public void SyncJumpsCounterAfterRespawn(PlayerController pc)
        {
            if (pc != null)
            {
                prevJumpsExecuted = pc.TotalJumpsExecuted;
                prevJumpRequests = pc.TotalJumpRequests;
            }
            HasActiveJump = false;
            ActivePassOverlaps.Clear();
            LastBlockedXObjectId = null;
            LastBlockedYObjectId = null;
            LastGroundedNewtonRailRole = null;
        }

        public void SyncAfterTestModeExit(PlayerController pc)
        {
            if (pc != null)
            {
                Vector2 pos = pc.transform.position;
                LastUnityPos = pos;
                WorldXHtml = ContrastSpecMapping.ToHtmlWorldX(pos.x);
                WorldYHtml = ContrastSpecMapping.ToHtmlWorldY(pos.y);
                PhaseRad = PlayerController.WrapPhase(pc.CurrentPhase);
                Intensity = pc.CurrentIntensity;
                PhaseState = ContrastSpecMapping.FormatPhaseState(Intensity);
                prevJumpsExecuted = pc.TotalJumpsExecuted;
                prevJumpRequests = pc.TotalJumpRequests;
            }

            IsTuningPhase = false;
            CurrentTuneDir = 0;
            TuneDurationSec = 0f;
            HasActiveJump = false;
            ActivePassOverlaps.Clear();
            LastBlockedXObjectId = null;
            LastBlockedYObjectId = null;
            LastGroundedNewtonRailRole = null;
        }

        public int ConsumeNewJumps(PlayerController pc)
        {
            if (pc == null)
                return 0;
            int delta = Mathf.Max(0, pc.TotalJumpsExecuted - prevJumpsExecuted);
            prevJumpsExecuted = pc.TotalJumpsExecuted;
            return delta;
        }

        public int ConsumeNewJumpRequests(PlayerController pc)
        {
            if (pc == null)
                return 0;
            int delta = Mathf.Max(0, pc.TotalJumpRequests - prevJumpRequests);
            prevJumpRequests = pc.TotalJumpRequests;
            return delta;
        }

        public void AdvanceTime(float dt)
        {
            if (dt <= 0f)
                return;
            LevelElapsedSec += dt;
            if (IsTuningPhase)
                TuneDurationSec += dt;
            if (HasActiveJump)
                JumpAirTimeSec += dt;
        }

        public Dictionary<string, object> BuildResultDictionary()
        {
            var dict = new Dictionary<string, object>(38, StringComparer.Ordinal)
            {
                { "last_checkpoint_id", LastCheckpointId ?? "CP0" },
                { "checkpoint_index", CheckpointIndex },
                { "checkpoint_reached_count", CheckpointReachedCount },
                { "checkpoint_total", CheckpointTotal },
                { "world_x", WorldXHtml },
                { "world_y", WorldYHtml },
                { "phase_rad", (float)Math.Round(PhaseRad, 3, MidpointRounding.AwayFromZero) },
                { "intensity", (float)Math.Round(Intensity, 3, MidpointRounding.AwayFromZero) },
                { "phase_state", PhaseState ?? "BRIGHT" },
                { "death_count", DeathCount },
                { "respawn_count", RespawnCount },
                { "total_jump", TotalJumps },
                { "tune_count", TuneCount },
                { "phase_switch_count", PhaseSwitchCount },
                { "phase_pass_count", PhasePassCount },
                { "collectible_total", CollectibleTotal },
                { "collectible_owned_start_ids", CollectibleOwnedStartIds.ToArray() },
                { "collectible_new_ids", CollectibleNewIds.ToArray() },
                { "collectible_owned_ids", CollectibleOwnedIds.ToArray() },
                { "collectible_owned_count", CollectibleOwnedIds.Count },
                { "newton_state", NewtonState ?? "not_entered" },
                { "newton_step", NewtonStep },
                { "newton_i", NewtonI },
                { "newton_k", NewtonK },
                { "newton_orbit_start", NewtonOrbitStart ?? "auto" },
                { "newton_dock_active", NewtonDockActive },
                { "newton_locked_steps", NewtonLockedSteps.ToArray() },
                { "newton_shot_count", NewtonShotCount },
                { "newton_wrong_shot_count", NewtonWrongShotCount },
                { "newton_axis_angle_rad", NewtonAxisAngleRad.HasValue ? (object)(float)Math.Round(NewtonAxisAngleRad.Value, 3, MidpointRounding.AwayFromZero) : null },
                { "newton_B_mm", NewtonBMm.HasValue ? (object)(float)Math.Round(NewtonBMm.Value, 3, MidpointRounding.AwayFromZero) : null },
                { "newton_b_mm", NewtonbMm.HasValue ? (object)(float)Math.Round(NewtonbMm.Value, 3, MidpointRounding.AwayFromZero) : null },
                { "newton_lambda_nm", NewtonLambdaNm.HasValue ? (object)(float)Math.Round(NewtonLambdaNm.Value, 1, MidpointRounding.AwayFromZero) : null },
                { "newton_quiz_state", NewtonQuizState ?? "not_reached" },
                { "newton_quiz_attempts", NewtonQuizAttempts },
                { "newton_quiz_wrong_count", NewtonQuizWrongCount },
                { "newton_quiz_last_choice", NewtonQuizLastChoice }
            };
            return dict;
        }
    }
}
