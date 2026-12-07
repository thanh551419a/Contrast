using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ContrastAuditComparator
{
    public sealed class ActualEnvelope
    {
        public int Seq;
        public string RawJson;
        public Dictionary<string, object> Doc;
        public string Action;
        public string ActionName;
        public string ActionType;
        public string LoseReason;
        public string LevelId;
        public int Attempt;
        public bool Matched;
    }

    public sealed class ActualSubEvent
    {
        public int FirstEnvelopeSeq;
        public int InProgressOccurrences;
        public string LevelId;
        public int Attempt;
        public string EventName;
        public string Value;
        public bool HasIsGame;
        public bool? IsGame;
        public bool HasUserName;
        public string UserName;
        public bool Matched;
    }

    public static class Program
    {
        public static int Main(string[] args)
        {
            string auditRoot = args.Length > 0
                ? args[0]
                : @"y:\Contrast\My project\Sperush_Contrast\Contrast_Logging_Audit";

            string expectedPath = Path.Combine(auditRoot, "11_EXPECTED_LOG.jsonl");
            string actualPath = Path.Combine(auditRoot, "12_ACTUAL_LOG.jsonl");
            string fileTransportPath = Path.Combine(auditRoot, @"evidence\runtime\sdk_file_transport.jsonl");
            string mockServerPath = Path.Combine(auditRoot, @"evidence\runtime\mock_server_received.jsonl");

            List<Dictionary<string, object>> expectedRows = ReadJsonl(expectedPath);
            List<ActualEnvelope> actualEnvelopes = LoadActualEnvelopes(actualPath);
            List<string> fileTransportLines = ReadNonEmptyLines(fileTransportPath);
            List<Dictionary<string, object>> mockRecords = ReadJsonl(mockServerPath);

            // Build deduplicated sub-event timeline from envelopes (in_progress increments occurrence count; end.events is cumulative)
            List<ActualSubEvent> actualSubs = new List<ActualSubEvent>();
            Dictionary<string, ActualSubEvent> inProgressSubIndex = new Dictionary<string, ActualSubEvent>(StringComparer.Ordinal);
            List<Dictionary<string, string>> duplicates = new List<Dictionary<string, string>>();
            HashSet<string> seenLifecycleKeys = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < actualEnvelopes.Count; i++)
            {
                ActualEnvelope env = actualEnvelopes[i];
                string lcKey = env.Action + "|" + env.ActionName + "|" + (env.ActionType ?? "") + "|" + (env.LevelId ?? "") + "|" + env.Attempt;
                if (env.ActionName != "in_progress")
                {
                    if (!seenLifecycleKeys.Add(lcKey))
                    {
                        Dictionary<string, string> dup = new Dictionary<string, string>(StringComparer.Ordinal);
                        dup["duplicate_scope"] = "lifecycle_envelope";
                        dup["key"] = lcKey;
                        dup["envelope_seq"] = env.Seq.ToString(CultureInfo.InvariantCulture);
                        dup["detail"] = "Duplicate lifecycle envelope emitted";
                        duplicates.Add(dup);
                    }
                }

                if (env.Action == "level_track" && env.Doc.ContainsKey("events"))
                {
                    List<object> evArr = env.Doc["events"] as List<object>;
                    if (evArr != null)
                    {
                        bool isEndSnapshot = (env.ActionName == "end");
                        for (int k = 0; k < evArr.Count; k++)
                        {
                            Dictionary<string, object> subDoc = evArr[k] as Dictionary<string, object>;
                            if (subDoc == null) continue;
                            string sName = GetStr(subDoc, "event_name");
                            string sVal = GetStr(subDoc, "value");
                            string timeTick = subDoc.ContainsKey("time_tick") ? Convert.ToString(subDoc["time_tick"], CultureInfo.InvariantCulture) : "";
                            string subKey = (env.LevelId ?? "") + "|" + env.Attempt + "|" + sName + "|" + sVal + "|" + timeTick;

                            if (isEndSnapshot)
                            {
                                // Only add if not already seen during in_progress (e.g., pause/resume recorded right before EndLevel)
                                if (!inProgressSubIndex.ContainsKey(subKey))
                                {
                                    ActualSubEvent sub = CreateActualSub(env, sName, sVal);
                                    inProgressSubIndex[subKey] = sub;
                                    actualSubs.Add(sub);
                                }
                            }
                            else
                            {
                                ActualSubEvent existing;
                                if (inProgressSubIndex.TryGetValue(subKey, out existing))
                                {
                                    existing.InProgressOccurrences++;
                                    Dictionary<string, string> dup = new Dictionary<string, string>(StringComparer.Ordinal);
                                    dup["duplicate_scope"] = "in_progress_sub_event";
                                    dup["key"] = subKey;
                                    dup["envelope_seq"] = env.Seq.ToString(CultureInfo.InvariantCulture);
                                    dup["detail"] = "Same sub-event emitted in multiple in_progress ticks";
                                    duplicates.Add(dup);
                                }
                                else
                                {
                                    ActualSubEvent sub = CreateActualSub(env, sName, sVal);
                                    inProgressSubIndex[subKey] = sub;
                                    actualSubs.Add(sub);
                                }
                            }
                        }
                    }
                }
            }

            List<string[]> comparisonRows = new List<string[]>();
            List<string[]> missingRows = new List<string[]>();
            List<string[]> invalidRows = new List<string[]>();
            List<string[]> unexpectedRows = new List<string[]>();

            int exactCount = 0;
            int mismatchCount = 0;
            int missingCount = 0;

            for (int i = 0; i < expectedRows.Count; i++)
            {
                Dictionary<string, object> exp = expectedRows[i];
                int expSeq = Convert.ToInt32(exp["expected_seq"], CultureInfo.InvariantCulture);
                string scenario = GetStr(exp, "scenario");
                string specId = GetStr(exp, "spec_id");
                string expAction = GetStr(exp, "action");
                string expActName = GetStr(exp, "action_name");
                string expActType = GetStr(exp, "action_type");
                string expLose = GetStr(exp, "lose_reason");
                string expLevel = GetStr(exp, "level_id");
                int expAttempt = exp.ContainsKey("attemp_id") ? Convert.ToInt32(exp["attemp_id"], CultureInfo.InvariantCulture) : 0;
                string expSubName = GetStr(exp, "sub_event_name");
                string expSubVal = GetStr(exp, "sub_event_value");
                bool expHasIsGame = exp.ContainsKey("is_game");
                object expIsGameObj = expHasIsGame ? exp["is_game"] : null;

                List<string> issues = new List<string>();
                string matchedActualSeq = "";
                string actualValueSummary = "";
                string status = "MISSING";

                if (!string.IsNullOrEmpty(expSubName))
                {
                    // Match sub-event chronologically
                    ActualSubEvent found = null;
                    for (int s = 0; s < actualSubs.Count; s++)
                    {
                        ActualSubEvent cand = actualSubs[s];
                        if (!cand.Matched && cand.LevelId == expLevel && cand.Attempt == expAttempt && cand.EventName == expSubName)
                        {
                            found = cand;
                            cand.Matched = true;
                            break;
                        }
                    }

                    if (found == null)
                    {
                        status = "MISSING";
                        missingCount++;
                        issues.Add("Sub-event not emitted in any envelope for " + expLevel + " attempt " + expAttempt);
                        missingRows.Add(new string[] {
                            expSeq.ToString(CultureInfo.InvariantCulture), scenario, specId,
                            expAction, expActName, expLevel, expAttempt.ToString(CultureInfo.InvariantCulture),
                            expSubName, "Event not emitted by observer/SDK"
                        });
                    }
                    else
                    {
                        matchedActualSeq = "env#" + found.FirstEnvelopeSeq;
                        actualValueSummary = found.Value;

                        if (!found.HasUserName) issues.Add("missing user_name (LOG-001)");
                        if (expSubVal != found.Value) issues.Add("value mismatch: expected='" + expSubVal + "' actual='" + found.Value + "'");
                        if (expHasIsGame)
                        {
                            string expIg = FormatNullableBool(expIsGameObj);
                            string actIg = found.HasIsGame ? FormatNullableBool(found.IsGame.HasValue ? (object)found.IsGame.Value : null) : "ABSENT";
                            if (expIg != actIg) issues.Add("is_game mismatch: expected=" + expIg + " actual=" + actIg);
                        }

                        if (issues.Count == 0)
                        {
                            status = "EXACT_MATCH";
                            exactCount++;
                        }
                        else
                        {
                            status = "FIELD_MISMATCH";
                            mismatchCount++;
                            invalidRows.Add(new string[] {
                                expSeq.ToString(CultureInfo.InvariantCulture), scenario, specId, matchedActualSeq,
                                expAction, expSubName, string.Join("; ", issues.ToArray())
                            });
                        }
                    }
                }
                else
                {
                    // Match lifecycle envelope
                    ActualEnvelope found = null;
                    for (int a = 0; a < actualEnvelopes.Count; a++)
                    {
                        ActualEnvelope cand = actualEnvelopes[a];
                        if (!cand.Matched && cand.Action == expAction && cand.ActionName == expActName
                            && (string.IsNullOrEmpty(expLevel) || cand.LevelId == expLevel)
                            && (expAttempt == 0 || cand.Attempt == expAttempt)
                            && (string.IsNullOrEmpty(expActType) || cand.ActionType == expActType))
                        {
                            found = cand;
                            cand.Matched = true;
                            break;
                        }
                    }

                    if (found == null)
                    {
                        status = "MISSING";
                        missingCount++;
                        issues.Add("Lifecycle envelope not emitted");
                        missingRows.Add(new string[] {
                            expSeq.ToString(CultureInfo.InvariantCulture), scenario, specId,
                            expAction, expActName + "/" + (expActType ?? ""), expLevel ?? "", expAttempt.ToString(CultureInfo.InvariantCulture),
                            "", "Lifecycle envelope missing"
                        });
                    }
                    else
                    {
                        matchedActualSeq = "env#" + found.Seq;
                        actualValueSummary = found.Action + ":" + found.ActionName + (string.IsNullOrEmpty(found.ActionType) ? "" : ":" + found.ActionType);

                        if (!found.Doc.ContainsKey("user_name") || found.Doc["user_name"] == null || string.IsNullOrEmpty(Convert.ToString(found.Doc["user_name"], CultureInfo.InvariantCulture)))
                            issues.Add("missing user_name (LOG-001)");
                        if (GetStr(found.Doc, "collection") != GetStr(exp, "collection"))
                            issues.Add("collection mismatch");
                        if (!string.IsNullOrEmpty(expLose) && found.LoseReason != expLose)
                            issues.Add("lose_reason mismatch: expected=" + expLose + " actual=" + (found.LoseReason ?? "null"));

                        if (expHasIsGame)
                        {
                            string expIg = FormatNullableBool(expIsGameObj);
                            string actIg = found.Doc.ContainsKey("is_game") ? FormatNullableBool(found.Doc["is_game"]) : "ABSENT";
                            if (expIg != actIg) issues.Add("is_game mismatch: expected=" + expIg + " actual=" + actIg);
                        }

                        if (exp.ContainsKey("expected_result"))
                        {
                            Dictionary<string, object> expRes = exp["expected_result"] as Dictionary<string, object>;
                            Dictionary<string, object> actRes = found.Doc.ContainsKey("result") ? found.Doc["result"] as Dictionary<string, object> : null;
                            if (actRes == null)
                            {
                                issues.Add("result object missing");
                            }
                            else
                            {
                                foreach (KeyValuePair<string, object> kv in expRes)
                                {
                                    if (!actRes.ContainsKey(kv.Key))
                                    {
                                        issues.Add("result." + kv.Key + " missing");
                                    }
                                    else
                                    {
                                        string ev = FormatObj(kv.Value);
                                        string av = FormatObj(actRes[kv.Key]);
                                        if (ev != av) issues.Add("result." + kv.Key + " mismatch: expected=" + ev + " actual=" + av);
                                    }
                                }
                                if (actRes.ContainsKey("newton_B_mm") && actRes.ContainsKey("newton_b_mm"))
                                {
                                    issues.Add("case-only result key collision: newton_B_mm and newton_b_mm (LOG-011)");
                                }
                            }
                        }

                        if (issues.Count == 0)
                        {
                            status = "EXACT_MATCH";
                            exactCount++;
                        }
                        else
                        {
                            status = "FIELD_MISMATCH";
                            mismatchCount++;
                            invalidRows.Add(new string[] {
                                expSeq.ToString(CultureInfo.InvariantCulture), scenario, specId, matchedActualSeq,
                                expAction, expActName, string.Join("; ", issues.ToArray())
                            });
                        }
                    }
                }

                comparisonRows.Add(new string[] {
                    expSeq.ToString(CultureInfo.InvariantCulture), scenario, specId,
                    expAction, expActName, expLevel ?? "", expAttempt.ToString(CultureInfo.InvariantCulture),
                    expSubName ?? "", expSubVal ?? "",
                    matchedActualSeq, actualValueSummary, status, string.Join("; ", issues.ToArray())
                });
            }

            // Unexpected lifecycle envelopes (excluding expected in_progress wrappers that carry matched sub-events)
            for (int a = 0; a < actualEnvelopes.Count; a++)
            {
                ActualEnvelope cand = actualEnvelopes[a];
                if (!cand.Matched && cand.ActionName != "in_progress")
                {
                    unexpectedRows.Add(new string[] {
                        "lifecycle_envelope", "env#" + cand.Seq, cand.Action, cand.ActionName,
                        cand.LevelId ?? "", cand.Attempt.ToString(CultureInfo.InvariantCulture),
                        cand.ActionType ?? "", "Unexpected lifecycle envelope not in expected spec"
                    });
                }
            }
            for (int s = 0; s < actualSubs.Count; s++)
            {
                ActualSubEvent sub = actualSubs[s];
                if (!sub.Matched)
                {
                    unexpectedRows.Add(new string[] {
                        "sub_event", "env#" + sub.FirstEnvelopeSeq, "level_track", sub.EventName,
                        sub.LevelId ?? "", sub.Attempt.ToString(CultureInfo.InvariantCulture),
                        sub.Value, "Unexpected sub-event not permitted by spec (e.g., LOG-007 auto-resume on quit_level from pause)"
                    });
                }
            }

            // Pipeline Reconciliation (Stage 1 -> Stage 2 -> Stage 3 -> Stage 4)
            Dictionary<string, int> mockOkByBody = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, int> mockStatusByBody = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int m = 0; m < mockRecords.Count; m++)
            {
                string bodyText = GetStr(mockRecords[m], "body_text");
                int code = mockRecords[m].ContainsKey("status_code") ? Convert.ToInt32(mockRecords[m]["status_code"], CultureInfo.InvariantCulture) : 0;
                if (!string.IsNullOrEmpty(bodyText))
                {
                    if (code >= 200 && code < 300)
                    {
                        int cur;
                        mockOkByBody.TryGetValue(bodyText, out cur);
                        mockOkByBody[bodyText] = cur + 1;
                    }
                    mockStatusByBody[bodyText] = code;
                }
            }

            HashSet<string> fileTransportSet = new HashSet<string>(fileTransportLines, StringComparer.Ordinal);
            List<string[]> reconRows = new List<string[]>();
            int stage2Count = 0;
            int stage3Count = 0;
            for (int a = 0; a < actualEnvelopes.Count; a++)
            {
                ActualEnvelope env = actualEnvelopes[a];
                bool inFile = fileTransportSet.Contains(env.RawJson);
                if (inFile) stage2Count++;
                int okCnt;
                mockOkByBody.TryGetValue(env.RawJson, out okCnt);
                bool inMock = okCnt > 0;
                if (inMock) stage3Count++;
                int lastCode;
                mockStatusByBody.TryGetValue(env.RawJson, out lastCode);
                reconRows.Add(new string[] {
                    env.Seq.ToString(CultureInfo.InvariantCulture),
                    env.Action, env.ActionName, env.LevelId ?? "", env.Attempt.ToString(CultureInfo.InvariantCulture),
                    "CAPTURED",
                    inFile ? "WRITTEN" : "MISSING",
                    inMock ? ("HTTP_" + lastCode) : "MISSING",
                    "NOT_VERIFIED"
                });
            }

            WriteCsv(Path.Combine(auditRoot, "13_LOG_COMPARISON.csv"),
                new string[] { "expected_seq", "scenario", "spec_id", "action", "action_name", "level_id", "attempt", "sub_event_name", "expected_value", "actual_ref", "actual_value", "status", "issues" },
                comparisonRows);

            WriteCsv(Path.Combine(auditRoot, "14_MISSING_EVENTS.csv"),
                new string[] { "expected_seq", "scenario", "spec_id", "action", "action_name", "level_id", "attempt", "sub_event_name", "reason" },
                missingRows);

            WriteCsv(Path.Combine(auditRoot, "15_INVALID_EVENTS.csv"),
                new string[] { "expected_seq", "scenario", "spec_id", "actual_ref", "action", "event_or_action_name", "validation_errors" },
                invalidRows);

            List<string[]> dupRows = new List<string[]>();
            for (int d = 0; d < duplicates.Count; d++)
            {
                dupRows.Add(new string[] {
                    duplicates[d]["duplicate_scope"],
                    duplicates[d]["key"],
                    duplicates[d]["envelope_seq"],
                    duplicates[d]["detail"]
                });
            }
            WriteCsv(Path.Combine(auditRoot, "16_DUPLICATE_EVENTS.csv"),
                new string[] { "duplicate_scope", "key", "envelope_seq", "detail" },
                dupRows);

            WriteCsv(Path.Combine(auditRoot, "17_UNEXPECTED_EVENTS.csv"),
                new string[] { "scope", "actual_ref", "action", "event_or_action_name", "level_id", "attempt", "value", "reason" },
                unexpectedRows);

            WriteCsv(Path.Combine(auditRoot, "18_PIPELINE_RECONCILIATION.csv"),
                new string[] { "envelope_seq", "action", "action_name", "level_id", "attempt", "stage1_sdk_captured", "stage2_file_transport", "stage3_mock_http", "stage4_remote_server" },
                reconRows);

            int presentCount = exactCount + mismatchCount;
            double structuralPct = expectedRows.Count > 0 ? Math.Round(100.0 * presentCount / expectedRows.Count, 2) : 0.0;
            double strictPct = expectedRows.Count > 0 ? Math.Round(100.0 * exactCount / expectedRows.Count, 2) : 0.0;
            double deliveryPct = actualEnvelopes.Count > 0 ? Math.Round(100.0 * stage3Count / actualEnvelopes.Count, 2) : 0.0;

            Dictionary<string, object> metricsOut = new Dictionary<string, object>(StringComparer.Ordinal);
            metricsOut["computed_at_utc"] = DateTime.UtcNow.ToString("o");
            metricsOut["expected_event_count"] = expectedRows.Count;
            metricsOut["actual_captured_envelopes"] = actualEnvelopes.Count;
            metricsOut["actual_unique_sub_events"] = actualSubs.Count;
            metricsOut["present_matched_count"] = presentCount;
            metricsOut["exact_match_count"] = exactCount;
            metricsOut["field_mismatch_count"] = mismatchCount;
            metricsOut["missing_event_count"] = missingCount;
            metricsOut["invalid_event_count"] = invalidRows.Count;
            metricsOut["duplicate_event_count"] = dupRows.Count;
            metricsOut["unexpected_event_count"] = unexpectedRows.Count;
            metricsOut["structural_presence_pct"] = structuralPct;
            metricsOut["strict_field_compliance_pct"] = strictPct;
            metricsOut["pipeline_stage1_captured"] = actualEnvelopes.Count;
            metricsOut["pipeline_stage2_file_transport"] = stage2Count;
            metricsOut["pipeline_stage3_mock_http_200"] = stage3Count;
            metricsOut["pipeline_mock_delivery_pct"] = deliveryPct;
            metricsOut["pipeline_stage4_remote_server"] = "NOT_VERIFIED";

            File.WriteAllText(Path.Combine(auditRoot, "19_COVERAGE_METRICS.json"), JsonSerialize(metricsOut), new UTF8Encoding(false));
            Console.WriteLine("COMPARATOR_COMPLETE expected=" + expectedRows.Count + " exact=" + exactCount + " mismatch=" + mismatchCount + " missing=" + missingCount + " unexpected=" + unexpectedRows.Count);
            return 0;
        }

        private static ActualSubEvent CreateActualSub(ActualEnvelope env, string sName, string sVal)
        {
            ActualSubEvent sub = new ActualSubEvent();
            sub.FirstEnvelopeSeq = env.Seq;
            sub.InProgressOccurrences = 1;
            sub.LevelId = env.LevelId;
            sub.Attempt = env.Attempt;
            sub.EventName = sName;
            sub.Value = sVal;
            sub.HasIsGame = env.Doc.ContainsKey("is_game");
            if (sub.HasIsGame && env.Doc["is_game"] != null) sub.IsGame = Convert.ToBoolean(env.Doc["is_game"], CultureInfo.InvariantCulture);
            sub.HasUserName = env.Doc.ContainsKey("user_name") && env.Doc["user_name"] != null && !string.IsNullOrEmpty(Convert.ToString(env.Doc["user_name"], CultureInfo.InvariantCulture));
            sub.UserName = sub.HasUserName ? Convert.ToString(env.Doc["user_name"], CultureInfo.InvariantCulture) : null;
            return sub;
        }

        private static List<ActualEnvelope> LoadActualEnvelopes(string path)
        {
            List<ActualEnvelope> list = new List<ActualEnvelope>();
            if (!File.Exists(path)) return list;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            int seq = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                seq++;
                Dictionary<string, object> doc = CaseSensitiveJson.Parse(lines[i]) as Dictionary<string, object>;
                if (doc == null) continue;
                ActualEnvelope env = new ActualEnvelope();
                env.Seq = seq;
                env.RawJson = lines[i];
                env.Doc = doc;
                env.Action = GetStr(doc, "action");
                env.ActionName = GetStr(doc, "action_name");
                env.ActionType = GetStr(doc, "action_type");
                env.LoseReason = GetStr(doc, "lose_reason");
                env.LevelId = GetStr(doc, "level_id");
                env.Attempt = doc.ContainsKey("attemp_id") && doc["attemp_id"] != null ? Convert.ToInt32(doc["attemp_id"], CultureInfo.InvariantCulture) : 0;
                list.Add(env);
            }
            return list;
        }

        private static List<Dictionary<string, object>> ReadJsonl(string path)
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            if (!File.Exists(path)) return list;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                Dictionary<string, object> obj = CaseSensitiveJson.Parse(line) as Dictionary<string, object>;
                if (obj != null) list.Add(obj);
            }
            return list;
        }

        private static List<string> ReadNonEmptyLines(string path)
        {
            List<string> list = new List<string>();
            if (!File.Exists(path)) return list;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (!string.IsNullOrWhiteSpace(line)) list.Add(line);
            }
            return list;
        }

        private static string GetStr(Dictionary<string, object> doc, string key)
        {
            object v;
            if (doc != null && doc.TryGetValue(key, out v) && v != null)
            {
                return Convert.ToString(v, CultureInfo.InvariantCulture);
            }
            return null;
        }

        private static string FormatNullableBool(object v)
        {
            if (v == null) return "null";
            return Convert.ToBoolean(v, CultureInfo.InvariantCulture) ? "true" : "false";
        }

        private static string FormatObj(object v)
        {
            if (v == null) return "null";
            if (v is bool) return ((bool)v) ? "true" : "false";
            if (v is double || v is float) return Convert.ToDouble(v, CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture);
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static void WriteCsv(string path, string[] headers, List<string[]> rows)
        {
            using (StreamWriter sw = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                sw.WriteLine(FormatCsvRow(headers));
                for (int i = 0; i < rows.Count; i++)
                {
                    sw.WriteLine(FormatCsvRow(rows[i]));
                }
            }
        }

        private static string FormatCsvRow(string[] cols)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < cols.Length; i++)
            {
                if (i > 0) sb.Append(',');
                string c = cols[i] ?? "";
                bool quote = c.Contains(",") || c.Contains("\"") || c.Contains("\n") || c.Contains("\r");
                if (quote)
                {
                    sb.Append('"').Append(c.Replace("\"", "\"\"")).Append('"');
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static string JsonSerialize(object obj)
        {
            StringBuilder sb = new StringBuilder(512);
            WriteVal(sb, obj);
            return sb.ToString();
        }

        private static void WriteVal(StringBuilder sb, object val)
        {
            if (val == null) { sb.Append("null"); return; }
            string s = val as string;
            if (s != null) { WriteStr(sb, s); return; }
            if (val is bool) { sb.Append(((bool)val) ? "true" : "false"); return; }
            if (val is int || val is long) { sb.Append(Convert.ToString(val, CultureInfo.InvariantCulture)); return; }
            if (val is float || val is double) { sb.Append(Convert.ToDouble(val, CultureInfo.InvariantCulture).ToString("0.##", CultureInfo.InvariantCulture)); return; }
            IDictionary<string, object> d = val as IDictionary<string, object>;
            if (d != null)
            {
                sb.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> kv in d)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteStr(sb, kv.Key);
                    sb.Append(':');
                    WriteVal(sb, kv.Value);
                }
                sb.Append('}');
                return;
            }
            WriteStr(sb, Convert.ToString(val, CultureInfo.InvariantCulture));
        }

        private static void WriteStr(StringBuilder sb, string s)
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
                else sb.Append(c);
            }
            sb.Append('"');
        }
    }

    public sealed class CaseSensitiveJson
    {
        private readonly string _s;
        private int _i;
        private CaseSensitiveJson(string s) { _s = s ?? ""; _i = 0; }
        public static object Parse(string json)
        {
            CaseSensitiveJson p = new CaseSensitiveJson(json);
            p.SkipWs();
            return p.ReadValue();
        }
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
                SkipWs();
                string key = ReadString();
                SkipWs(); _i++; // ':'
                d[key] = ReadValue();
                SkipWs();
                if (_s[_i] == '}') { _i++; break; }
                _i++; // ','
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
                a.Add(ReadValue());
                SkipWs();
                if (_s[_i] == ']') { _i++; break; }
                _i++;
            }
            return a;
        }
        private string ReadString()
        {
            _i++;
            StringBuilder sb = new StringBuilder();
            while (_i < _s.Length)
            {
                char c = _s[_i++];
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    char esc = _s[_i++];
                    if (esc == '"') sb.Append('"');
                    else if (esc == '\\') sb.Append('\\');
                    else if (esc == '/') sb.Append('/');
                    else if (esc == 'b') sb.Append('\b');
                    else if (esc == 'f') sb.Append('\f');
                    else if (esc == 'n') sb.Append('\n');
                    else if (esc == 'r') sb.Append('\r');
                    else if (esc == 't') sb.Append('\t');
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
            string num = _s.Substring(st, _i - st);
            long l;
            if (!flt && long.TryParse(num, NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) return l;
            return double.Parse(num, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
