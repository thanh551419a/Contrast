using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ContrastAudit
{
    public class ExpectedEventRecord
    {
        public int ExpectedSeq;
        public string Scenario;
        public string SpecId;
        public string Collection;
        public string Action;
        public string ActionName;
        public string ActionType;
        public string LoseReason;
        public string GameId;
        public string UserId;
        public string UserName;
        public string SessionId;
        public string LevelId;
        public int Attempt;
        public bool HasIsGame;
        public bool? IsGame;
        public string SubEventName;
        public string SubEventValue;
        public Dictionary<string, object> ExpectedResult;
    }

    public static class SimpleJsonWriter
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
            if (val is float)
            {
                float f = (float)val;
                sb.Append(float.IsNaN(f) || float.IsInfinity(f) ? "0" : f.ToString("0.###", CultureInfo.InvariantCulture));
                return;
            }
            if (val is double)
            {
                double d = (double)val;
                sb.Append(double.IsNaN(d) || double.IsInfinity(d) ? "0" : d.ToString("0.###", CultureInfo.InvariantCulture));
                return;
            }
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
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", (int)c);
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }

    public static class IndependentGameplayObserverProgram
    {
        public static int Main(string[] args)
        {
            string outPath = args.Length > 0
                ? args[0]
                : @"y:\Contrast\My project\Sperush_Contrast\Contrast_Logging_Audit\11_EXPECTED_LOG.jsonl";

            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            List<ExpectedEventRecord> expected = BuildSpecTimeline();
            using (StreamWriter sw = new StreamWriter(outPath, false, new UTF8Encoding(false)))
            {
                for (int i = 0; i < expected.Count; i++)
                {
                    ExpectedEventRecord r = expected[i];
                    Dictionary<string, object> doc = new Dictionary<string, object>(StringComparer.Ordinal);
                    doc["expected_seq"] = r.ExpectedSeq;
                    doc["scenario"] = r.Scenario;
                    doc["spec_id"] = r.SpecId;
                    doc["collection"] = r.Collection;
                    doc["action"] = r.Action;
                    doc["action_name"] = r.ActionName;
                    doc["action_type"] = r.ActionType;
                    doc["lose_reason"] = r.LoseReason;
                    doc["game_id"] = r.GameId;
                    doc["user_id"] = r.UserId;
                    doc["user_name"] = r.UserName;
                    doc["session_id"] = r.SessionId;
                    if (!string.IsNullOrEmpty(r.LevelId))
                    {
                        doc["level_id"] = r.LevelId;
                        doc["attemp_id"] = r.Attempt;
                    }
                    if (r.HasIsGame)
                    {
                        doc["is_game"] = r.IsGame.HasValue ? (object)r.IsGame.Value : null;
                    }
                    if (!string.IsNullOrEmpty(r.SubEventName))
                    {
                        doc["sub_event_name"] = r.SubEventName;
                        doc["sub_event_value"] = r.SubEventValue ?? string.Empty;
                    }
                    if (r.ExpectedResult != null)
                    {
                        doc["expected_result"] = r.ExpectedResult;
                    }
                    sw.WriteLine(SimpleJsonWriter.Serialize(doc));
                }
            }

            Console.WriteLine("INDEPENDENT_OBSERVER_WRITTEN=" + expected.Count + " -> " + outPath);
            return 0;
        }

        private static List<ExpectedEventRecord> BuildSpecTimeline()
        {
            List<ExpectedEventRecord> list = new List<ExpectedEventRecord>();
            int seq = 0;
            const string col = "B1Quang";
            const string gid = "physic_game";
            const string uid = "audit_user_001";
            const string uname = "AuditStudent";
            const string sid = "audit-sess-001";

            // S1: Session start + L01 normal gameplay (is_game null->false, death by crush, newton complete, quiz bingo, pause/resume 4.5s, win)
            list.Add(new ExpectedEventRecord {
                ExpectedSeq = ++seq, Scenario = "S1", SpecId = "SESS-START",
                Collection = col, Action = "session_track", ActionName = "start",
                GameId = gid, UserId = uid, UserName = uname, SessionId = sid
            });
            list.Add(new ExpectedEventRecord {
                ExpectedSeq = ++seq, Scenario = "S1", SpecId = "LVL-START-L01",
                Collection = col, Action = "level_track", ActionName = "start",
                GameId = gid, UserId = uid, UserName = uname, SessionId = sid,
                LevelId = "L01", Attempt = 1, HasIsGame = true, IsGame = null
            });
            list.Add(Sub(++seq, "S1", "SUB-JUMP-1", col, gid, uid, uname, sid, "L01", 1, false, "jump", "1|pl_start|0.5|0"));
            list.Add(Sub(++seq, "S1", "SUB-JUMP-LAND-1", col, gid, uid, uname, sid, "L01", 1, false, "jump_land", "1|pl_mid|0.62|0"));
            list.Add(Sub(++seq, "S1", "SUB-COLOR-SWITCH", col, gid, uid, uname, sid, "L01", 1, false, "color_switch", "phase_1|WHITE->RED|0->1.571"));
            list.Add(Sub(++seq, "S1", "SUB-CHECKPOINT-1", col, gid, uid, uname, sid, "L01", 1, false, "checkpoint_reached", "cp_1|1"));
            list.Add(Sub(++seq, "S1", "SUB-RESPAWN-CRUSH", col, gid, uid, uname, sid, "L01", 1, false, "respawn", "crush|cp_1|1.2"));
            list.Add(Sub(++seq, "S1", "SUB-PHASE-COMPLETE", col, gid, uid, uname, sid, "L01", 1, false, "phase_complete", "phase_1|1"));
            list.Add(Sub(++seq, "S1", "SUB-NEWTON-ENTER", col, gid, uid, uname, sid, "L01", 1, false, "newton_enter", "3|6|550"));
            list.Add(Sub(++seq, "S1", "SUB-NEWTON-SHOT", col, gid, uid, uname, sid, "L01", 1, false, "newton_shot", "1|3|6|0.492"));
            list.Add(Sub(++seq, "S1", "SUB-NEWTON-LOCK", col, gid, uid, uname, sid, "L01", 1, false, "newton_lock", "3|6|2.805|0.492|550"));
            list.Add(Sub(++seq, "S1", "SUB-NEWTON-COMPLETE", col, gid, uid, uname, sid, "L01", 1, false, "newton_complete", "3|6|2.805|0.492|550|8.0"));
            list.Add(Sub(++seq, "S1", "N-QUIZ-L1-SHOW", col, gid, uid, uname, sid, "L01", 1, false, "newton_quiz_show", "GREEN|550|WHITE,GREEN,ULTRAVIOLET,ORANGE"));
            list.Add(Sub(++seq, "S1", "N-QUIZ-L1-ANS", col, gid, uid, uname, sid, "L01", 1, false, "newton_quiz_answer", "1|GREEN|GREEN|550|1|2.45|bingo"));
            list.Add(Sub(++seq, "S1", "LVL-PAUSE-L01", col, gid, uid, uname, sid, "L01", 1, false, "pause", "menu"));
            list.Add(Sub(++seq, "S1", "LVL-RESUME-L01", col, gid, uid, uname, sid, "L01", 1, false, "resume", "4.5"));

            Dictionary<string, object> s1Res = new Dictionary<string, object>(StringComparer.Ordinal);
            s1Res["last_checkpoint_id"] = "CP1";
            s1Res["checkpoint_reached_count"] = 1;
            s1Res["death_count"] = 1;
            s1Res["respawn_count"] = 1;
            s1Res["total_jump"] = 1;
            s1Res["newton_i"] = 3;
            s1Res["newton_k"] = 6;
            s1Res["newton_lambda_nm"] = 550;
            s1Res["newton_B_mm"] = 2.805;
            s1Res["newton_b_mm"] = 0.492;
            s1Res["newton_quiz_state"] = "bingo";
            s1Res["newton_quiz_attempts"] = 1;
            s1Res["newton_quiz_wrong_count"] = 0;
            s1Res["newton_quiz_last_choice"] = "GREEN";
            list.Add(new ExpectedEventRecord {
                ExpectedSeq = ++seq, Scenario = "S1", SpecId = "LVL-END-WIN-L01",
                Collection = col, Action = "level_track", ActionName = "end", ActionType = "win", LoseReason = null,
                GameId = gid, UserId = uid, UserName = uname, SessionId = sid,
                LevelId = "L01", Attempt = 1, HasIsGame = true, IsGame = false,
                ExpectedResult = s1Res
            });

            // S2: L02 Start (is_game null->true) -> jump -> pause -> quit_level via menu (NO resume sub-event expected!)
            list.Add(new ExpectedEventRecord {
                ExpectedSeq = ++seq, Scenario = "S2", SpecId = "LVL-START-L02",
                Collection = col, Action = "level_track", ActionName = "start",
                GameId = gid, UserId = uid, UserName = uname, SessionId = sid,
                LevelId = "L02", Attempt = 1, HasIsGame = true, IsGame = null
            });
            list.Add(Sub(++seq, "S2", "SUB-JUMP-L02", col, gid, uid, uname, sid, "L02", 1, true, "jump", "1|pl_l02|0.4|0"));
            list.Add(Sub(++seq, "S2", "LVL-PAUSE-L02", col, gid, uid, uname, sid, "L02", 1, true, "pause", "menu"));
            list.Add(new ExpectedEventRecord {
                ExpectedSeq = ++seq, Scenario = "S2", SpecId = "LVL-END-QUIT-L02",
                Collection = col, Action = "level_track", ActionName = "end", ActionType = "quit_level", LoseReason = null,
                GameId = gid, UserId = uid, UserName = uname, SessionId = sid,
                LevelId = "L02", Attempt = 1, HasIsGame = true, IsGame = true
            });

            // S3: L03 Start (is_game=null) -> Newton (k=7) + Quiz fail 2x -> lose (quiz_failed) -> retry (attemp_id=2)
            list.Add(new ExpectedEventRecord {
                ExpectedSeq = ++seq, Scenario = "S3", SpecId = "LVL-START-L03",
                Collection = col, Action = "level_track", ActionName = "start",
                GameId = gid, UserId = uid, UserName = uname, SessionId = sid,
                LevelId = "L03", Attempt = 1, HasIsGame = true, IsGame = null
            });
            list.Add(Sub(++seq, "S3", "SUB-NEWTON-ENTER-L03", col, gid, uid, uname, sid, "L03", 1, null, "newton_enter", "2|7|470"));
            list.Add(Sub(++seq, "S3", "SUB-NEWTON-SHOT-L03", col, gid, uid, uname, sid, "L03", 1, null, "newton_shot", "1|2|7|0.31"));
            list.Add(Sub(++seq, "S3", "SUB-NEWTON-LOCK-L03", col, gid, uid, uname, sid, "L03", 1, null, "newton_lock", "2|7|2.198|0.31|470"));
            list.Add(Sub(++seq, "S3", "SUB-NEWTON-COMPLETE-L03", col, gid, uid, uname, sid, "L03", 1, null, "newton_complete", "2|7|2.198|0.31|470|6.0"));
            list.Add(Sub(++seq, "S3", "N-QUIZ-L3-SHOW", col, gid, uid, uname, sid, "L03", 1, null, "newton_quiz_show", "BLUE|470|VIOLET,INDIGO,BLUE,CYAN"));
            list.Add(Sub(++seq, "S3", "N-QUIZ-L3-ANS-1", col, gid, uid, uname, sid, "L03", 1, null, "newton_quiz_answer", "1|VIOLET|BLUE|470|0|1.80|retry_allowed"));
            list.Add(Sub(++seq, "S3", "N-QUIZ-L3-ANS-2", col, gid, uid, uname, sid, "L03", 1, null, "newton_quiz_answer", "2|INDIGO|BLUE|470|0|1.20|failed_reset"));

            Dictionary<string, object> s3Res = new Dictionary<string, object>(StringComparer.Ordinal);
            s3Res["newton_i"] = 2;
            s3Res["newton_k"] = 7;
            s3Res["newton_lambda_nm"] = 470;
            s3Res["newton_quiz_state"] = "failed_reset";
            s3Res["newton_quiz_attempts"] = 2;
            s3Res["newton_quiz_wrong_count"] = 2;
            s3Res["newton_quiz_last_choice"] = "INDIGO";
            list.Add(new ExpectedEventRecord {
                ExpectedSeq = ++seq, Scenario = "S3", SpecId = "LVL-END-LOSE-L03",
                Collection = col, Action = "level_track", ActionName = "end", ActionType = "lose", LoseReason = "quiz_failed",
                GameId = gid, UserId = uid, UserName = uname, SessionId = sid,
                LevelId = "L03", Attempt = 1, HasIsGame = true, IsGame = null,
                ExpectedResult = s3Res
            });
            list.Add(new ExpectedEventRecord {
                ExpectedSeq = ++seq, Scenario = "S3", SpecId = "LVL-RETRY-L03",
                Collection = col, Action = "level_track", ActionName = "retry",
                GameId = gid, UserId = uid, UserName = uname, SessionId = sid,
                LevelId = "L03", Attempt = 2, HasIsGame = true, IsGame = null
            });

            // S4: Shutdown while L03 attempt=2 active -> flush quit_app level end + session end
            list.Add(new ExpectedEventRecord {
                ExpectedSeq = ++seq, Scenario = "S4", SpecId = "LVL-QUIT-ON-EXIT-L03",
                Collection = col, Action = "level_track", ActionName = "end", ActionType = "quit_app", LoseReason = null,
                GameId = gid, UserId = uid, UserName = uname, SessionId = sid,
                LevelId = "L03", Attempt = 2, HasIsGame = true, IsGame = null
            });
            list.Add(new ExpectedEventRecord {
                ExpectedSeq = ++seq, Scenario = "S4", SpecId = "SESS-END",
                Collection = col, Action = "session_track", ActionName = "end",
                GameId = gid, UserId = uid, UserName = uname, SessionId = sid
            });

            return list;
        }

        private static ExpectedEventRecord Sub(
            int seq, string scenario, string specId,
            string col, string gid, string uid, string uname, string sid,
            string levelId, int attempt, bool? isGame,
            string subName, string subVal)
        {
            return new ExpectedEventRecord {
                ExpectedSeq = seq,
                Scenario = scenario,
                SpecId = specId,
                Collection = col,
                Action = "level_track",
                ActionName = "in_progress",
                GameId = gid,
                UserId = uid,
                UserName = uname,
                SessionId = sid,
                LevelId = levelId,
                Attempt = attempt,
                HasIsGame = true,
                IsGame = isGame,
                SubEventName = subName,
                SubEventValue = subVal
            };
        }
    }
}
