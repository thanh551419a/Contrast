using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ContrastAuditParser
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            string repoRoot = @"y:\Contrast\My project\Sperush_Contrast";
            string auditRoot = Path.Combine(repoRoot, "Contrast_Logging_Audit");
            string outPath = Path.Combine(auditRoot, @"evidence\runtime\parse_summary.json");

            List<Dictionary<string, object>> fileSummaries = new List<Dictionary<string, object>>();

            string[] jsonlTargets = new string[] {
                Path.Combine(auditRoot, "11_EXPECTED_LOG.jsonl"),
                Path.Combine(auditRoot, "12_ACTUAL_LOG.jsonl"),
                Path.Combine(auditRoot, @"evidence\runtime\mock_server_received.jsonl"),
                Path.Combine(auditRoot, @"evidence\runtime\sdk_file_transport.jsonl"),
                Path.Combine(repoRoot, @"Reports\JumpBug\JUMP_FAILURE_TRACE.jsonl"),
                Path.Combine(repoRoot, @"Reports\PlatformJitter\MOVEMENT_TRACE.jsonl")
            };

            for (int f = 0; f < jsonlTargets.Length; f++)
            {
                fileSummaries.Add(InspectJsonlFile(jsonlTargets[f], repoRoot));
            }

            // Also record CSV line count for CAMERA_REVERSAL_TRACE.csv
            string camCsv = Path.Combine(repoRoot, @"Reports\NewtonCamera\CAMERA_REVERSAL_TRACE.csv");
            if (File.Exists(camCsv))
            {
                Dictionary<string, object> csvInfo = new Dictionary<string, object>(StringComparer.Ordinal);
                csvInfo["file"] = camCsv.Replace('\\', '/');
                csvInfo["format"] = "csv";
                int lines = File.ReadAllLines(camCsv).Length;
                csvInfo["total_lines"] = lines;
                csvInfo["data_rows"] = Math.Max(0, lines - 1);
                csvInfo["parse_errors"] = 0;
                fileSummaries.Add(csvInfo);
            }

            Dictionary<string, object> summary = new Dictionary<string, object>(StringComparer.Ordinal);
            summary["parsed_at_utc"] = DateTime.UtcNow.ToString("o");
            summary["files"] = fileSummaries;

            File.WriteAllText(outPath, JsonSerialize(summary), new UTF8Encoding(false));
            Console.WriteLine("PARSE_SUMMARY_WRITTEN=" + fileSummaries.Count + " -> " + outPath);
            return 0;
        }

        private static Dictionary<string, object> InspectJsonlFile(string path, string repoRoot)
        {
            Dictionary<string, object> info = new Dictionary<string, object>(StringComparer.Ordinal);
            info["file"] = path.Replace('\\', '/');
            info["format"] = "jsonl";
            info["exists"] = File.Exists(path);
            if (!File.Exists(path))
            {
                info["total_lines"] = 0;
                info["valid_records"] = 0;
                info["parse_errors"] = 0;
                return info;
            }

            int total = 0;
            int valid = 0;
            int errs = 0;
            HashSet<string> actions = new HashSet<string>(StringComparer.Ordinal);
            List<string> errorSamples = new List<string>();

            using (StreamReader sr = new StreamReader(path, Encoding.UTF8))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    total++;
                    try
                    {
                        object parsed = CaseSensitiveJson.Parse(line);
                        Dictionary<string, object> obj = parsed as Dictionary<string, object>;
                        if (obj != null)
                        {
                            valid++;
                            object actObj;
                            if (obj.TryGetValue("action", out actObj) && actObj != null)
                            {
                                actions.Add(Convert.ToString(actObj, CultureInfo.InvariantCulture));
                            }
                            if (obj.TryGetValue("action_type", out actObj) && actObj != null)
                            {
                                actions.Add("action_type:" + Convert.ToString(actObj, CultureInfo.InvariantCulture));
                            }
                        }
                        else
                        {
                            errs++;
                            if (errorSamples.Count < 5) errorSamples.Add("Line " + total + ": not a JSON object");
                        }
                    }
                    catch (Exception ex)
                    {
                        errs++;
                        if (errorSamples.Count < 5) errorSamples.Add("Line " + total + ": " + ex.Message);
                    }
                }
            }

            List<string> actList = new List<string>(actions);
            actList.Sort(StringComparer.Ordinal);
            info["total_lines"] = total;
            info["valid_records"] = valid;
            info["parse_errors"] = errs;
            info["distinct_actions"] = actList;
            if (errorSamples.Count > 0) info["error_samples"] = errorSamples;
            return info;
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
            if (val is float || val is double) { sb.Append(Convert.ToDouble(val, CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture)); return; }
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
            System.Collections.IEnumerable arr = val as System.Collections.IEnumerable;
            if (arr != null)
            {
                sb.Append('[');
                bool first = true;
                foreach (object item in arr)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteVal(sb, item);
                }
                sb.Append(']');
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
                else if (c < 32) sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", (int)c);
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
            if (_i >= _s.Length) throw new FormatException("EOF");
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
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            _i++;
            SkipWs();
            if (_i < _s.Length && _s[_i] == '}') { _i++; return d; }
            while (true)
            {
                SkipWs();
                string key = ReadString();
                SkipWs();
                if (_i >= _s.Length || _s[_i] != ':') throw new FormatException("Expected :");
                _i++;
                d[key] = ReadValue();
                SkipWs();
                if (_i >= _s.Length) throw new FormatException("Unterminated {");
                if (_s[_i] == '}') { _i++; break; }
                if (_s[_i] != ',') throw new FormatException("Expected ,");
                _i++;
            }
            return d;
        }

        private List<object> ReadArray()
        {
            List<object> a = new List<object>();
            _i++;
            SkipWs();
            if (_i < _s.Length && _s[_i] == ']') { _i++; return a; }
            while (true)
            {
                a.Add(ReadValue());
                SkipWs();
                if (_i >= _s.Length) throw new FormatException("Unterminated [");
                if (_s[_i] == ']') { _i++; break; }
                if (_s[_i] != ',') throw new FormatException("Expected ,");
                _i++;
            }
            return a;
        }

        private string ReadString()
        {
            if (_i >= _s.Length || _s[_i] != '"') throw new FormatException("Expected \"");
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
            throw new FormatException("Unterminated \"");
        }

        private object ReadNumber()
        {
            int st = _i;
            bool flt = false;
            if (_i < _s.Length && _s[_i] == '-') _i++;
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
