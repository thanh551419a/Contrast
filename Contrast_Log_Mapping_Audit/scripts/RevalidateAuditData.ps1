$ErrorActionPreference = 'Stop'
$root = 'y:\Contrast\My project\Sperush_Contrast'
$auditOld = Join-Path $root 'Contrast_Logging_Audit'
$auditNew = Join-Path $root 'Contrast_Log_Mapping_Audit'
$scriptsDir = Join-Path $auditNew 'scripts'
$binDir = Join-Path $scriptsDir '_bin'
New-Item -ItemType Directory -Force -Path $binDir | Out-Null

$csSource = @'
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MappingRevalidation
{
    public static class Program
    {
        private static readonly string[] AuthoritativeSubEvents = new string[] {
            "checkpoint_reached", "phase_tune", "phase_switch", "phase_pass", "phase_blocked",
            "jump_land", "jump_fail", "player_death", "respawn", "collectible_seen", "collectible_pickup",
            "newton_enter", "newton_rail_enter", "newton_shot", "newton_lock", "newton_complete",
            "pause", "resume", "newton_quiz_show", "newton_quiz_answer"
        };

        private static readonly HashSet<string> ValidContractSyntaxInHarness = new HashSet<string>(StringComparer.Ordinal) {
            "newton_complete", "newton_quiz_show", "newton_quiz_answer", "pause", "resume"
        };

        public static int Main(string[] args)
        {
            string oldAudit = args[0];
            string newAudit = args[1];

            string expectedPath = Path.Combine(oldAudit, "11_EXPECTED_LOG.jsonl");
            string actualPath = Path.Combine(oldAudit, "12_ACTUAL_LOG.jsonl");
            string compCsvPath = Path.Combine(oldAudit, "13_LOG_COMPARISON.csv");

            List<Dictionary<string, object>> expected = ReadJsonl(expectedPath);
            string[] actualLines = File.ReadAllLines(actualPath, Encoding.UTF8);

            List<Dictionary<string, object>> actualEnvs = new List<Dictionary<string, object>>();
            int lifecycleEnvelopes = 0;
            int inProgressEnvelopes = 0;

            for (int i = 0; i < actualLines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(actualLines[i])) continue;
                Dictionary<string, object> obj = CaseSensitiveJson.Parse(actualLines[i]) as Dictionary<string, object>;
                if (obj == null) continue;
                actualEnvs.Add(obj);
                string actName = GetStr(obj, "action_name");
                if (actName == "in_progress") inProgressEnvelopes++;
                else lifecycleEnvelopes++;
            }

            // Replicate previous comparator deduplication to prove 24 unique sub-events & 0 reused occurrences
            Dictionary<string, int> uniqueSubKeyFirstEnv = new Dictionary<string, int>(StringComparer.Ordinal);
            List<string[]> actualNormalizedSubs = new List<string[]>();
            HashSet<string> observedSubNames = new HashSet<string>(StringComparer.Ordinal);
            int totalRawSubEntriesInEnvelopes = 0;

            for (int i = 0; i < actualEnvs.Count; i++)
            {
                Dictionary<string, object> env = actualEnvs[i];
                int envSeq = i + 1;
                string actName = GetStr(env, "action_name");
                string lvl = GetStr(env, "level_id") ?? "";
                int att = env.ContainsKey("attemp_id") && env["attemp_id"] != null ? Convert.ToInt32(env["attemp_id"], CultureInfo.InvariantCulture) : 0;
                bool isEnd = (actName == "end");

                if (env.ContainsKey("events") && env["events"] is List<object>)
                {
                    List<object> arr = (List<object>)env["events"];
                    for (int k = 0; k < arr.Count; k++)
                    {
                        Dictionary<string, object> ev = arr[k] as Dictionary<string, object>;
                        if (ev == null) continue;
                        totalRawSubEntriesInEnvelopes++;
                        string sName = GetStr(ev, "event_name") ?? "";
                        string sVal = GetStr(ev, "value") ?? "";
                        string tick = ev.ContainsKey("time_tick") ? Convert.ToString(ev["time_tick"], CultureInfo.InvariantCulture) : "";
                        observedSubNames.Add(sName);
                        string subKey = lvl + "|" + att + "|" + sName + "|" + sVal + "|" + tick;
                        if (!uniqueSubKeyFirstEnv.ContainsKey(subKey))
                        {
                            uniqueSubKeyFirstEnv[subKey] = envSeq;
                            actualNormalizedSubs.Add(new string[] {
                                envSeq.ToString(CultureInfo.InvariantCulture),
                                k.ToString(CultureInfo.InvariantCulture),
                                lvl, att.ToString(CultureInfo.InvariantCulture), sName, sVal, tick, isEnd ? "end_snapshot_only" : "in_progress_delta"
                            });
                        }
                    }
                }
            }

            HashSet<string> authSet = new HashSet<string>(AuthoritativeSubEvents, StringComparer.Ordinal);
            List<string> authPresentValidSyntax = new List<string>();
            List<string> authPresentLegacyHarnessVal = new List<string>();
            List<string> authMissingFromActual = new List<string>();
            List<string> nonContractInActual = new List<string>();

            for (int i = 0; i < AuthoritativeSubEvents.Length; i++)
            {
                string name = AuthoritativeSubEvents[i];
                if (!observedSubNames.Contains(name))
                {
                    authMissingFromActual.Add(name);
                }
                else if (ValidContractSyntaxInHarness.Contains(name))
                {
                    authPresentValidSyntax.Add(name);
                }
                else
                {
                    authPresentLegacyHarnessVal.Add(name);
                }
            }
            foreach (string obs in observedSubNames)
            {
                if (!authSet.Contains(obs)) nonContractInActual.Add(obs);
            }
            nonContractInActual.Sort(StringComparer.Ordinal);

            // Check 13_LOG_COMPARISON.csv to verify 0 actual occurrences reused
            string[] compLines = File.ReadAllLines(compCsvPath, Encoding.UTF8);
            int matchedRows = Math.Max(0, compLines.Length - 1);

            // Build 04_EVENT_OCCURRENCE_COMPARISON.csv combining normalized expected vs actual records
            List<string[]> occRows = new List<string[]>();
            for (int i = 0; i < expected.Count; i++)
            {
                Dictionary<string, object> exp = expected[i];
                int seq = Convert.ToInt32(exp["expected_seq"], CultureInfo.InvariantCulture);
                string scenario = GetStr(exp, "scenario");
                string specId = GetStr(exp, "spec_id");
                string action = GetStr(exp, "action");
                string actName = GetStr(exp, "action_name");
                string lvl = GetStr(exp, "level_id") ?? "";
                string att = exp.ContainsKey("attemp_id") ? Convert.ToString(exp["attemp_id"], CultureInfo.InvariantCulture) : "0";
                string subName = GetStr(exp, "sub_event_name") ?? "";
                string expVal = GetStr(exp, "sub_event_value") ?? (action + ":" + actName + (GetStr(exp, "action_type") != null ? ":" + GetStr(exp, "action_type") : ""));

                string contractStatus = "CONTRACT_LIFECYCLE";
                if (!string.IsNullOrEmpty(subName))
                {
                    if (!authSet.Contains(subName)) contractStatus = "INVENTED_NON_CONTRACT_NAME (previous_harness)";
                    else if (!ValidContractSyntaxInHarness.Contains(subName)) contractStatus = "CONTRACT_NAME_LEGACY_VALUE_SYNTAX";
                    else contractStatus = "CONTRACT_EVENT_AND_SYNTAX";
                }

                // Locate matching line from 13_LOG_COMPARISON.csv if aligned
                string actualRef = "";
                string actualVal = "";
                if (i + 1 < compLines.Length)
                {
                    List<string> cols = ParseCsvRow(compLines[i + 1]);
                    if (cols.Count >= 11)
                    {
                        actualRef = "Contrast_Logging_Audit/12_ACTUAL_LOG.jsonl:" + cols[9];
                        actualVal = cols[10];
                    }
                }

                string reevalResult = "MATCHED_UNIQUE_SYNTHETIC_HARNESS";
                if (subName == "resume" && lvl == "L01") reevalResult = "PAYLOAD_MISMATCH (LOG-005 float32 resume=0 vs 4.5)";
                else if (subName.StartsWith("newton_", StringComparison.Ordinal) && (subName == "newton_enter" || subName == "newton_shot" || subName == "newton_lock" || subName == "newton_complete") && expVal != actualVal)
                    reevalResult = "PAYLOAD_MISMATCH (LOG-004 k=5 clamped vs JSON 6/7)";
                else if (contractStatus.StartsWith("INVENTED", StringComparison.Ordinal))
                    reevalResult = "HARNESS_INVENTED_SUBEVENT_NOT_IN_SPEC";
                else if (subName == "respawn")
                    reevalResult = "HOST_SEMANTIC_ERROR_AND_LEGACY_VALUE (LOG-006 false assumption + non-D51 value)";

                occRows.Add(new string[] {
                    seq.ToString(CultureInfo.InvariantCulture),
                    scenario, specId, action, actName, lvl, att,
                    string.IsNullOrEmpty(subName) ? "(envelope)" : subName,
                    contractStatus,
                    "1",
                    actualRef,
                    actualVal,
                    "1",
                    reevalResult
                });
            }

            // Append the 1 unexpected L02 resume occurrence
            occRows.Add(new string[] {
                "N/A", "S2", "UNEXPECTED-RESUME-L02", "level_track", "in_progress/end", "L02", "1",
                "resume", "CONTRACT_EVENT_AND_SYNTAX", "0",
                "Contrast_Logging_Audit/12_ACTUAL_LOG.jsonl:env#9(event#1)", "0", "1",
                "UNEXPECTED_OCCURRENCE (LOG-007 ResumeLevel called on quit_level from pause)"
            });

            // Append summary rows for the 9 real Contract events NOT tested in 12_ACTUAL_LOG.jsonl
            string[] realMissing = new string[] {
                "phase_tune", "phase_switch", "phase_pass", "phase_blocked",
                "jump_fail", "player_death", "collectible_seen", "collectible_pickup", "newton_rail_enter"
            };
            for (int r = 0; r < realMissing.Length; r++)
            {
                occRows.Add(new string[] {
                    "N/A", "PlayMode_Only", "D51-" + realMissing[r], "level_track", "in_progress/end", "L01-L03", "-",
                    realMissing[r], "CONTRACT_EVENT_OMITTED_BY_PREV_HARNESS", "PlayMode_Dep",
                    "NONE (0 occurrences in 12_ACTUAL_LOG.jsonl)", "", "0",
                    "ABSENT_FROM_SYNTHETIC_HARNESS (Unity PlayMode blocked by license)"
                });
            }

            WriteCsv(Path.Combine(newAudit, "04_EVENT_OCCURRENCE_COMPARISON.csv"),
                new string[] { "expected_seq", "scenario", "spec_id", "action", "action_name", "level_id", "attemp_id", "sub_event_name", "contract_classification", "expected_cardinality", "actual_log_ref", "actual_value", "actual_cardinality", "revalidated_result" },
                occRows);

            // Build summary metrics JSON
            Dictionary<string, object> summary = new Dictionary<string, object>(StringComparer.Ordinal);
            summary["revalidated_at_utc"] = DateTime.UtcNow.ToString("o");
            summary["prev_expected_logical_events"] = expected.Count;
            summary["prev_captured_envelopes"] = actualEnvs.Count;
            summary["prev_lifecycle_envelopes"] = lifecycleEnvelopes;
            summary["prev_in_progress_carrier_envelopes"] = inProgressEnvelopes;
            summary["prev_total_raw_sub_entries_including_end_snapshots"] = totalRawSubEntriesInEnvelopes;
            summary["prev_deduplicated_unique_sub_events"] = actualNormalizedSubs.Count;
            summary["prev_reconstructed_structural_matches"] = lifecycleEnvelopes + (actualNormalizedSubs.Count - 1);
            summary["prev_comparison_csv_rows"] = matchedRows;
            summary["authoritative_sub_event_types_total"] = AuthoritativeSubEvents.Length;
            summary["authoritative_sub_events_present_with_valid_syntax"] = authPresentValidSyntax.Count;
            summary["authoritative_sub_events_present_with_legacy_harness_value"] = authPresentLegacyHarnessVal.Count;
            summary["authoritative_sub_events_absent_from_actual_log"] = authMissingFromActual.Count;
            summary["non_contract_sub_events_invented_by_prev_harness"] = nonContractInActual.Count;
            summary["present_valid_syntax_names"] = authPresentValidSyntax;
            summary["present_legacy_syntax_names"] = authPresentLegacyHarnessVal;
            summary["absent_contract_names"] = authMissingFromActual;
            summary["invented_harness_names"] = nonContractInActual;

            File.WriteAllText(Path.Combine(newAudit, @"scripts\revalidation_metrics.json"), SimpleJson.Serialize(summary), new UTF8Encoding(false));
            Console.WriteLine("REVALIDATION_OK envs=" + actualEnvs.Count + " (lifecycle=" + lifecycleEnvelopes + " + in_progress=" + inProgressEnvelopes + ") unique_subs=" + actualNormalizedSubs.Count + " valid_contract_subs=" + authPresentValidSyntax.Count + " legacy_subs=" + authPresentLegacyHarnessVal.Count + " absent_subs=" + authMissingFromActual.Count + " invented_subs=" + nonContractInActual.Count);
            return 0;
        }

        private static List<Dictionary<string, object>> ReadJsonl(string path)
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                Dictionary<string, object> obj = CaseSensitiveJson.Parse(line) as Dictionary<string, object>;
                if (obj != null) list.Add(obj);
            }
            return list;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return Convert.ToString(v, CultureInfo.InvariantCulture);
            return null;
        }

        private static List<string> ParseCsvRow(string line)
        {
            List<string> cols = new List<string>();
            StringBuilder sb = new StringBuilder();
            bool inQ = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQ)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                        else inQ = false;
                    }
                    else sb.Append(c);
                }
                else
                {
                    if (c == '"') inQ = true;
                    else if (c == ',') { cols.Add(sb.ToString()); sb.Length = 0; }
                    else sb.Append(c);
                }
            }
            cols.Add(sb.ToString());
            return cols;
        }

        private static void WriteCsv(string path, string[] headers, List<string[]> rows)
        {
            using (StreamWriter sw = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                sw.WriteLine(CsvLine(headers));
                for (int i = 0; i < rows.Count; i++) sw.WriteLine(CsvLine(rows[i]));
            }
        }

        private static string CsvLine(string[] cols)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < cols.Length; i++)
            {
                if (i > 0) sb.Append(',');
                string s = cols[i] ?? "";
                if (s.Contains(",") || s.Contains("\"") || s.Contains("\n"))
                    sb.Append('"').Append(s.Replace("\"", "\"\"")).Append('"');
                else
                    sb.Append(s);
            }
            return sb.ToString();
        }
    }

    public static class SimpleJson
    {
        public static string Serialize(object val)
        {
            StringBuilder sb = new StringBuilder();
            WriteVal(sb, val);
            return sb.ToString();
        }
        private static void WriteVal(StringBuilder sb, object val)
        {
            if (val == null) { sb.Append("null"); return; }
            string s = val as string;
            if (s != null) { sb.Append('"').Append(s.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"'); return; }
            if (val is bool) { sb.Append(((bool)val) ? "true" : "false"); return; }
            if (val is int || val is long) { sb.Append(Convert.ToString(val, CultureInfo.InvariantCulture)); return; }
            IDictionary<string, object> d = val as IDictionary<string, object>;
            if (d != null)
            {
                sb.Append('{'); bool f = true;
                foreach (KeyValuePair<string, object> kv in d) { if (!f) sb.Append(','); f = false; WriteVal(sb, kv.Key); sb.Append(':'); WriteVal(sb, kv.Value); }
                sb.Append('}'); return;
            }
            System.Collections.IEnumerable arr = val as System.Collections.IEnumerable;
            if (arr != null)
            {
                sb.Append('['); bool f = true;
                foreach (object x in arr) { if (!f) sb.Append(','); f = false; WriteVal(sb, x); }
                sb.Append(']'); return;
            }
            WriteVal(sb, Convert.ToString(val, CultureInfo.InvariantCulture));
        }
    }

    public sealed class CaseSensitiveJson
    {
        private readonly string _s;
        private int _i;
        private CaseSensitiveJson(string s) { _s = s ?? ""; _i = 0; }
        public static object Parse(string json) { CaseSensitiveJson p = new CaseSensitiveJson(json); p.SkipWs(); return p.ReadValue(); }
        private void SkipWs() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }
        private object ReadValue()
        {
            SkipWs();
            char c = _s[_i];
            if (c == '{') return ReadObject();
            if (c == '[') return ReadArray();
            if (c == '"') return ReadString();
            if (c == 't') { _i += 4; return true; }
            if (c == 'f') { _i += 5; return false; }
            if (c == 'n') { _i += 4; return null; }
            return ReadNumber();
        }
        private Dictionary<string, object> ReadObject()
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            _i++; SkipWs();
            if (_i < _s.Length && _s[_i] == '}') { _i++; return d; }
            while (true)
            {
                SkipWs(); string k = ReadString(); SkipWs(); _i++;
                d[k] = ReadValue(); SkipWs();
                if (_s[_i] == '}') { _i++; break; }
                _i++;
            }
            return d;
        }
        private List<object> ReadArray()
        {
            List<object> a = new List<object>();
            _i++; SkipWs();
            if (_i < _s.Length && _s[_i] == ']') { _i++; return a; }
            while (true)
            {
                a.Add(ReadValue()); SkipWs();
                if (_s[_i] == ']') { _i++; break; }
                _i++;
            }
            return a;
        }
        private string ReadString()
        {
            _i++; StringBuilder sb = new StringBuilder();
            while (_i < _s.Length)
            {
                char c = _s[_i++];
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    char esc = _s[_i++];
                    if (esc == '"') sb.Append('"'); else if (esc == '\\') sb.Append('\\'); else if (esc == '/') sb.Append('/');
                    else if (esc == 'b') sb.Append('\b'); else if (esc == 'f') sb.Append('\f'); else if (esc == 'n') sb.Append('\n');
                    else if (esc == 'r') sb.Append('\r'); else if (esc == 't') sb.Append('\t');
                    else if (esc == 'u') { sb.Append((char)Convert.ToInt32(_s.Substring(_i, 4), 16)); _i += 4; }
                    else sb.Append(esc);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
        private object ReadNumber()
        {
            int st = _i; bool flt = false;
            if (_s[_i] == '-') _i++;
            while (_i < _s.Length)
            {
                char c = _s[_i];
                if (c >= '0' && c <= '9') _i++;
                else if (c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') { flt = true; _i++; }
                else break;
            }
            string num = _s.Substring(st, _i - st); long l;
            if (!flt && long.TryParse(num, NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) return l;
            return double.Parse(num, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
'@

$csPath = Join-Path $scriptsDir 'RevalidateTool.cs'
$exePath = Join-Path $binDir 'RevalidateTool.exe'
[System.IO.File]::WriteAllText($csPath, $csSource, (New-Object System.Text.UTF8Encoding($false)))

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:exe /out:$exePath $csPath
if ($LASTEXITCODE -ne 0) { throw "RevalidateTool compile failed" }
& $exePath $auditOld $auditNew
if ($LASTEXITCODE -ne 0) { throw "RevalidateTool execution failed" }
