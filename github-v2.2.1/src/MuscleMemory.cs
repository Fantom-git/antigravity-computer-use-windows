using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ComputerUse
{
    internal static class MuscleMemory
    {
        private static readonly object FileLock = new object();
        private static readonly string[] SecretKeyHints = new string[]
        {
            "password", "passwd", "pass", "secret", "token", "pin", "apikey", "api_key", "credential"
        };

        private static string MemoryDir()
        {
            try
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(exeDir))
                {
                    DirectoryInfo di = new DirectoryInfo(exeDir.TrimEnd('\\', '/'));
                    DirectoryInfo parent = di.Parent;
                    if (parent != null &&
                        (File.Exists(Path.Combine(parent.FullName, "plugin.json")) ||
                         Directory.Exists(Path.Combine(parent.FullName, "skills"))))
                    {
                        string portableDir = Path.Combine(parent.FullName, "muscle-memory");
                        if (!Directory.Exists(portableDir))
                        {
                            Directory.CreateDirectory(portableDir);
                        }
                        return portableDir;
                    }
                }
            }
            catch
            {
            }

            string baseDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini", "config", "plugins", "computer-use", "muscle-memory");
            if (!Directory.Exists(baseDir))
            {
                Directory.CreateDirectory(baseDir);
            }
            return baseDir;
        }

        private static string AuditPath()
        {
            return Path.Combine(MemoryDir(), "audit.jsonl");
        }

        private static string MacrosPath()
        {
            return Path.Combine(MemoryDir(), "macros.json");
        }

        private static bool IsSecretKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            string low = key.ToLowerInvariant();
            foreach (string h in SecretKeyHints)
            {
                if (low.IndexOf(h, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static object SanitizeValue(string key, object val, bool forceRedactText)
        {
            if (val == null) return null;
            if (IsSecretKey(key)) return "***";
            if (forceRedactText && string.Equals(key, "text", StringComparison.OrdinalIgnoreCase)) return "***";

            Dictionary<string, object> dict = val as Dictionary<string, object>;
            if (dict != null)
            {
                return SanitizeDict(dict, forceRedactText);
            }
            IEnumerable seq = val as IEnumerable;
            if (seq != null && !(val is string))
            {
                List<object> arr = new List<object>();
                foreach (object item in seq)
                {
                    arr.Add(SanitizeValue("", item, forceRedactText));
                }
                return arr;
            }
            string s = val as string;
            if (s != null && s.Length > 140)
            {
                return s.Substring(0, 137) + "...";
            }
            return val;
        }

        private static Dictionary<string, object> SanitizeDict(Dictionary<string, object> args, bool forceRedactText)
        {
            Dictionary<string, object> clean = new Dictionary<string, object>();
            if (args == null) return clean;
            bool sensitive = forceRedactText || JsonHelper.GetBool(args, "sensitive", false);
            foreach (KeyValuePair<string, object> kv in args)
            {
                clean[kv.Key] = SanitizeValue(kv.Key, kv.Value, sensitive);
            }
            return clean;
        }

        public static void RecordAudit(string tool, Dictionary<string, object> args, bool ok, long elapsedMs, bool forceRedactText)
        {
            // Skip logging pure read-only meta queries so the Flight Recorder captures real workflow actions
            if (tool == "desktop_info" || tool == "desktop_safety" || tool == "desktop_memory") return;

            IntPtr fg = NativeMethods.GetForegroundWindow();
            WindowInfo win = (fg != IntPtr.Zero && !SafetyOverlayController.IsOverlayHwnd(fg))
                ? WindowManager.GetWindowInfo(fg, fg)
                : null;

            Dictionary<string, object> entry = new Dictionary<string, object>();
            entry["ts"] = DateTime.UtcNow.ToString("o");
            entry["tool"] = tool;
            entry["app"] = win != null ? (win.processName ?? "") : "";
            entry["window"] = win != null ? (win.title ?? "") : "";
            entry["args"] = SanitizeDict(args, forceRedactText);
            entry["ok"] = ok;
            entry["ms"] = elapsedMs;

            string line = JsonHelper.Serialize(entry);

            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (FileLock)
                {
                    try
                    {
                        string path = AuditPath();
                        File.AppendAllText(path, line + "\n", new UTF8Encoding(false));

                        // Keep audit file compact (last 400 lines)
                        FileInfo fi = new FileInfo(path);
                        if (fi.Exists && fi.Length > 200 * 1024)
                        {
                            string[] lines = File.ReadAllLines(path);
                            if (lines.Length > 400)
                            {
                                int start = lines.Length - 400;
                                string[] trimmed = new string[400];
                                Array.Copy(lines, start, trimmed, 0, 400);
                                File.WriteAllLines(path, trimmed, new UTF8Encoding(false));
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            });
        }

        private static List<Dictionary<string, object>> ReadAuditEntries(int limit)
        {
            List<Dictionary<string, object>> entries = new List<Dictionary<string, object>>();
            lock (FileLock)
            {
                try
                {
                    string path = AuditPath();
                    if (!File.Exists(path)) return entries;
                    string[] lines = File.ReadAllLines(path);
                    int start = (limit > 0 && lines.Length > limit) ? (lines.Length - limit) : 0;
                    for (int i = start; i < lines.Length; i++)
                    {
                        string l = lines[i].Trim();
                        if (string.IsNullOrEmpty(l)) continue;
                        try
                        {
                            entries.Add(JsonHelper.DeserializeDict(l));
                        }
                        catch
                        {
                        }
                    }
                }
                catch
                {
                }
            }
            return entries;
        }

        private static Dictionary<string, Dictionary<string, object>> LoadMacrosMap()
        {
            Dictionary<string, Dictionary<string, object>> map =
                new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            lock (FileLock)
            {
                try
                {
                    string path = MacrosPath();
                    if (!File.Exists(path)) return map;
                    string json = File.ReadAllText(path, new UTF8Encoding(false));
                    Dictionary<string, object> root = JsonHelper.DeserializeDict(json);
                    if (root.ContainsKey("macros") && root["macros"] is IEnumerable)
                    {
                        foreach (object obj in (IEnumerable)root["macros"])
                        {
                            Dictionary<string, object> m = obj as Dictionary<string, object>;
                            if (m == null) continue;
                            string name = JsonHelper.GetString(m, "name", "");
                            if (!string.IsNullOrEmpty(name))
                            {
                                map[name] = m;
                            }
                        }
                    }
                }
                catch
                {
                }
            }
            return map;
        }

        private static void SaveMacrosMap(Dictionary<string, Dictionary<string, object>> map)
        {
            lock (FileLock)
            {
                List<object> list = new List<object>();
                foreach (Dictionary<string, object> m in map.Values)
                {
                    list.Add(m);
                }
                Dictionary<string, object> root = new Dictionary<string, object>();
                root["version"] = "2.1.0";
                root["updatedUtc"] = DateTime.UtcNow.ToString("o");
                root["macros"] = list;
                File.WriteAllText(MacrosPath(), JsonHelper.Serialize(root), new UTF8Encoding(false));
            }
        }

        private static object SubstituteTemplates(object value, Dictionary<string, string> vars, out bool usedSecretVar)
        {
            usedSecretVar = false;
            if (value == null) return null;
            string s = value as string;
            if (s != null)
            {
                bool secretHit = false;
                string replaced = Regex.Replace(s, @"\{\{([a-zA-Z0-9_]+)\}\}", delegate(Match m)
                {
                    string varName = m.Groups[1].Value;
                    if (IsSecretKey(varName)) secretHit = true;
                    string v;
                    if (vars.TryGetValue(varName, out v))
                    {
                        return v;
                    }
                    throw new ArgumentException("Missing required macro variable: '" + varName + "'.");
                });
                usedSecretVar = secretHit;
                return replaced;
            }

            Dictionary<string, object> dict = value as Dictionary<string, object>;
            if (dict != null)
            {
                Dictionary<string, object> copy = new Dictionary<string, object>();
                foreach (KeyValuePair<string, object> kv in dict)
                {
                    bool childSecret;
                    copy[kv.Key] = SubstituteTemplates(kv.Value, vars, out childSecret);
                    if (childSecret) usedSecretVar = true;
                }
                return copy;
            }

            IEnumerable seq = value as IEnumerable;
            if (seq != null)
            {
                List<object> copy = new List<object>();
                foreach (object item in seq)
                {
                    bool childSecret;
                    copy.Add(SubstituteTemplates(item, vars, out childSecret));
                    if (childSecret) usedSecretVar = true;
                }
                return copy;
            }

            return value;
        }

        private static string StepFingerprintForTool(string app, string tool, Dictionary<string, object> a)
        {
            string detail = "";
            if (tool == "desktop_launch_and_wait" || tool == "desktop_windows")
            {
                detail = JsonHelper.GetString(a, "windowTitle", JsonHelper.GetString(a, "title", JsonHelper.GetString(a, "program", "")));
            }
            else if (tool == "desktop_click_text")
            {
                detail = JsonHelper.GetString(a, "text", "");
            }
            else if (tool == "desktop_click_element")
            {
                detail = JsonHelper.GetString(a, "name", JsonHelper.GetString(a, "automationId", ""));
            }
            else if (tool == "desktop_hotkey")
            {
                detail = JsonHelper.GetString(a, "keys", "");
            }
            else if (tool == "desktop_clipboard")
            {
                detail = JsonHelper.GetString(a, "action", "");
            }
            return app + "|" + tool + (string.IsNullOrEmpty(detail) ? "" : ":" + detail);
        }

        private static void AppendEntryFingerprints(Dictionary<string, object> entry, List<string> fps, List<string> apps)
        {
            string app = JsonHelper.GetString(entry, "app", "");
            string tool = JsonHelper.GetString(entry, "tool", "");
            Dictionary<string, object> a = JsonHelper.GetDict(entry, "args");

            // Unroll desktop_batch sub-steps so SuggestPatterns discovers semantic workflows inside batches!
            if (tool == "desktop_batch" && a != null && a.ContainsKey("steps") && a["steps"] is IEnumerable)
            {
                string batchHint = JsonHelper.GetString(a, "processName", JsonHelper.GetString(a, "windowTitle", app));
                if (!string.IsNullOrEmpty(batchHint)) app = batchHint;
                foreach (object subObj in (IEnumerable)a["steps"])
                {
                    Dictionary<string, object> sub = subObj as Dictionary<string, object>;
                    if (sub == null) continue;
                    string subTool = JsonHelper.GetString(sub, "tool", "");
                    if (string.IsNullOrEmpty(subTool) || subTool == "desktop_wait" || subTool == "desktop_screenshot") continue;
                    Dictionary<string, object> subArgs = JsonHelper.GetDict(sub, "args");
                    fps.Add(StepFingerprintForTool(app, subTool, subArgs));
                    apps.Add(app);
                }
                return;
            }

            if (tool == "desktop_wait" || tool == "desktop_screenshot") return;
            fps.Add(StepFingerprintForTool(app, tool, a));
            apps.Add(app);
        }

        private static List<object> SuggestPatterns(int minCount)
        {
            if (minCount < 2) minCount = 2;
            List<Dictionary<string, object>> entries = ReadAuditEntries(250);
            List<string> fps = new List<string>();
            List<string> apps = new List<string>();

            foreach (Dictionary<string, object> e in entries)
            {
                if (!JsonHelper.GetBool(e, "ok", true)) continue;
                AppendEntryFingerprints(e, fps, apps);
            }

            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> sampleApp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // Look for repeated 2-step and 3-step sequences
            for (int winLen = 3; winLen >= 2; winLen--)
            {
                for (int i = 0; i <= fps.Count - winLen; i++)
                {
                    StringBuilder sb = new StringBuilder();
                    for (int k = 0; k < winLen; k++)
                    {
                        if (k > 0) sb.Append(" -> ");
                        sb.Append(fps[i + k]);
                    }
                    string sig = sb.ToString();
                    int c;
                    counts[sig] = counts.TryGetValue(sig, out c) ? (c + 1) : 1;
                    if (!sampleApp.ContainsKey(sig)) sampleApp[sig] = apps[i];
                }
            }

            List<KeyValuePair<string, int>> ranked = new List<KeyValuePair<string, int>>();
            foreach (KeyValuePair<string, int> kv in counts)
            {
                if (kv.Value >= minCount)
                {
                    ranked.Add(kv);
                }
            }
            ranked.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b)
            {
                return b.Value.CompareTo(a.Value);
            });

            List<object> suggestions = new List<object>();
            int maxOut = Math.Min(8, ranked.Count);
            for (int i = 0; i < maxOut; i++)
            {
                Dictionary<string, object> s = new Dictionary<string, object>();
                s["pattern"] = ranked[i].Key;
                s["occurrences"] = ranked[i].Value;
                s["app"] = sampleApp[ranked[i].Key];
                s["recommendation"] = "Repeated " + ranked[i].Value + " times — consider saving as a parameterized Muscle Memory macro with desktop_memory(action='save').";
                suggestions.Add(s);
            }
            return suggestions;
        }

        public static Dictionary<string, object> HandleMemoryTool(
            Dictionary<string, object> args,
            Func<string, Dictionary<string, object>, Dictionary<string, object>> executor)
        {
            string action = JsonHelper.GetString(args, "action", "list").Trim().ToLowerInvariant();
            Dictionary<string, object> res = new Dictionary<string, object>();

            if (action == "list")
            {
                Dictionary<string, Dictionary<string, object>> map = LoadMacrosMap();
                List<object> items = new List<object>();
                foreach (Dictionary<string, object> m in map.Values)
                {
                    Dictionary<string, object> summary = new Dictionary<string, object>();
                    summary["name"] = JsonHelper.GetString(m, "name", "");
                    summary["app"] = JsonHelper.GetString(m, "app", "");
                    summary["description"] = JsonHelper.GetString(m, "description", "");
                    summary["params"] = m.ContainsKey("params") ? m["params"] : new object[0];
                    summary["stepCount"] = (m.ContainsKey("steps") && m["steps"] is ICollection) ? ((ICollection)m["steps"]).Count : 0;
                    summary["runCount"] = JsonHelper.GetInt(m, "runCount", 0);
                    summary["avgElapsedMs"] = JsonHelper.GetInt(m, "avgElapsedMs", 0);
                    summary["lastRunUtc"] = JsonHelper.GetString(m, "lastRunUtc", "");
                    items.Add(summary);
                }
                res["ok"] = true;
                res["action"] = "list";
                res["count"] = items.Count;
                res["macros"] = items;
                res["storagePath"] = MacrosPath();
                return res;
            }

            if (action == "save")
            {
                string name = JsonHelper.GetString(args, "name", "").Trim();
                if (string.IsNullOrEmpty(name))
                {
                    throw new ArgumentException("desktop_memory(action='save') requires 'name'.");
                }
                if (!args.ContainsKey("steps") || !(args["steps"] is IEnumerable))
                {
                    throw new ArgumentException("desktop_memory(action='save') requires 'steps' array.");
                }

                List<object> steps = new List<object>();
                foreach (object item in (IEnumerable)args["steps"])
                {
                    Dictionary<string, object> st = item as Dictionary<string, object>;
                    if (st == null) continue;
                    string t = JsonHelper.GetString(st, "tool", "");
                    if (string.IsNullOrEmpty(t) || t == "desktop_memory")
                    {
                        throw new ArgumentException("Invalid or recursive tool inside macro: " + t);
                    }
                    // Safety check: refuse hardcoded literal secrets in desktop_type with sensitive=true
                    Dictionary<string, object> stArgs = JsonHelper.GetDict(st, "args");
                    if (stArgs != null && JsonHelper.GetBool(stArgs, "sensitive", false))
                    {
                        string txt = JsonHelper.GetString(stArgs, "text", "");
                        if (!string.IsNullOrEmpty(txt) && txt.IndexOf("{{", StringComparison.Ordinal) < 0)
                        {
                            throw new ArgumentException("Never store literal passwords/secrets in Muscle Memory macros. Use a placeholder like '{{password}}' and pass it at runtime via variables.");
                        }
                    }
                    steps.Add(st);
                }
                if (steps.Count == 0 || steps.Count > 25)
                {
                    throw new ArgumentException("Macro must contain between 1 and 25 steps.");
                }

                Dictionary<string, Dictionary<string, object>> map = LoadMacrosMap();
                Dictionary<string, object> macro = new Dictionary<string, object>();
                macro["name"] = name;
                macro["description"] = JsonHelper.GetString(args, "description", "");
                macro["app"] = JsonHelper.GetString(args, "app", "");
                macro["params"] = JsonHelper.GetStringList(args, "params");
                macro["steps"] = steps;
                macro["stepDelayMs"] = JsonHelper.GetInt(args, "stepDelayMs", 50);
                macro["createdUtc"] = DateTime.UtcNow.ToString("o");
                macro["runCount"] = map.ContainsKey(name) ? JsonHelper.GetInt(map[name], "runCount", 0) : 0;
                macro["avgElapsedMs"] = map.ContainsKey(name) ? JsonHelper.GetInt(map[name], "avgElapsedMs", 0) : 0;

                map[name] = macro;
                SaveMacrosMap(map);

                res["ok"] = true;
                res["action"] = "save";
                res["name"] = name;
                res["stepCount"] = steps.Count;
                res["storagePath"] = MacrosPath();
                return res;
            }

            if (action == "delete")
            {
                string name = JsonHelper.GetString(args, "name", "").Trim();
                if (string.IsNullOrEmpty(name))
                {
                    throw new ArgumentException("desktop_memory(action='delete') requires 'name'.");
                }
                Dictionary<string, Dictionary<string, object>> map = LoadMacrosMap();
                bool removed = map.Remove(name);
                if (removed) SaveMacrosMap(map);
                res["ok"] = removed;
                res["action"] = "delete";
                res["name"] = name;
                res["deleted"] = removed;
                return res;
            }

            if (action == "suggest")
            {
                int minCount = JsonHelper.GetInt(args, "minOccurrences", 2);
                List<object> suggestions = SuggestPatterns(minCount);
                res["ok"] = true;
                res["action"] = "suggest";
                res["count"] = suggestions.Count;
                res["suggestions"] = suggestions;
                return res;
            }

            if (action == "history")
            {
                int limit = JsonHelper.GetInt(args, "limit", 30);
                if (limit <= 0 || limit > 200) limit = 30;
                List<Dictionary<string, object>> hist = ReadAuditEntries(limit);
                List<object> list = new List<object>();
                foreach (Dictionary<string, object> h in hist) list.Add(h);
                res["ok"] = true;
                res["action"] = "history";
                res["count"] = list.Count;
                res["entries"] = list;
                res["auditPath"] = AuditPath();
                return res;
            }

            if (action == "run")
            {
                string name = JsonHelper.GetString(args, "name", "").Trim();
                if (string.IsNullOrEmpty(name))
                {
                    throw new ArgumentException("desktop_memory(action='run') requires 'name'.");
                }
                Dictionary<string, Dictionary<string, object>> map = LoadMacrosMap();
                if (!map.ContainsKey(name))
                {
                    throw new InvalidOperationException("Muscle Memory macro '" + name + "' not found. Use desktop_memory(action='list') to see available macros.");
                }
                Dictionary<string, object> macro = map[name];
                Dictionary<string, object> rawVars = JsonHelper.GetDict(args, "variables");
                Dictionary<string, string> vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (rawVars != null)
                {
                    foreach (KeyValuePair<string, object> kv in rawVars)
                    {
                        vars[kv.Key] = kv.Value != null ? Convert.ToString(kv.Value) : "";
                    }
                }

                string app = JsonHelper.GetString(macro, "app", "");
                if (!string.IsNullOrEmpty(app))
                {
                    SafetyMonitor.RegisterAllowedApp(app, null);
                }

                int stepDelayMs = JsonHelper.GetInt(macro, "stepDelayMs", 50);
                IEnumerable rawSteps = macro["steps"] as IEnumerable;
                List<Dictionary<string, object>> steps = new List<Dictionary<string, object>>();
                foreach (object s in rawSteps)
                {
                    Dictionary<string, object> d = s as Dictionary<string, object>;
                    if (d != null) steps.Add(d);
                }

                Stopwatch sw = Stopwatch.StartNew();
                List<object> results = new List<object>();
                bool anyErr = false;

                SafetyMonitor.BeginAction("Muscle Memory: " + name, true, false);
                try
                {
                    for (int i = 0; i < steps.Count; i++)
                    {
                        SafetyMonitor.ThrowIfStoppedOrYielded();

                        Dictionary<string, object> spec = steps[i];
                        string subTool = JsonHelper.GetString(spec, "tool", "");
                        bool isOptional = JsonHelper.GetBool(spec, "optional", false);
                        Dictionary<string, object> fallbackSpec = JsonHelper.GetDict(spec, "fallback");
                        Dictionary<string, object> origArgs = JsonHelper.GetDict(spec, "args") ?? new Dictionary<string, object>();
                        bool usedSecret;
                        Dictionary<string, object> subArgs = (Dictionary<string, object>)SubstituteTemplates(origArgs, vars, out usedSecret);

                        Dictionary<string, object> stepOut = new Dictionary<string, object>();
                        stepOut["index"] = i;
                        stepOut["tool"] = subTool;

                        bool stepSucceeded = false;
                        string failReason = "";

                        try
                        {
                            Dictionary<string, object> subRes = executor(subTool, subArgs);
                            bool subErr = JsonHelper.GetBool(subRes, "isError", false);
                            stepSucceeded = !subErr;

                            object[] contentArr = subRes.ContainsKey("content") ? (subRes["content"] as object[]) : null;
                            if (contentArr != null)
                            {
                                for (int ci = 0; ci < contentArr.Length; ci++)
                                {
                                    Dictionary<string, object> cItem = contentArr[ci] as Dictionary<string, object>;
                                    if (cItem != null && JsonHelper.GetString(cItem, "type", "") == "text")
                                    {
                                        stepOut["output"] = JsonHelper.GetString(cItem, "text", "");
                                    }
                                }
                            }
                            if (subErr)
                            {
                                failReason = JsonHelper.GetString(stepOut, "output", "Step returned isError=true");
                            }
                        }
                        catch (SafetyInterruptException)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            stepSucceeded = false;
                            failReason = ex.Message;
                        }

                        // Resilient fallback step if primary step failed
                        if (!stepSucceeded && fallbackSpec != null)
                        {
                            SafetyMonitor.ThrowIfStoppedOrYielded();
                            string fbTool = JsonHelper.GetString(fallbackSpec, "tool", "");
                            if (!string.IsNullOrEmpty(fbTool) && fbTool != "desktop_memory")
                            {
                                try
                                {
                                    Dictionary<string, object> fbOrig = JsonHelper.GetDict(fallbackSpec, "args") ?? new Dictionary<string, object>();
                                    bool fbSecret;
                                    Dictionary<string, object> fbArgs = (Dictionary<string, object>)SubstituteTemplates(fbOrig, vars, out fbSecret);
                                    Dictionary<string, object> fbRes = executor(fbTool, fbArgs);
                                    bool fbErr = JsonHelper.GetBool(fbRes, "isError", false);
                                    if (!fbErr)
                                    {
                                        stepSucceeded = true;
                                        stepOut["usedFallback"] = fbTool;
                                        object[] fbContent = fbRes.ContainsKey("content") ? (fbRes["content"] as object[]) : null;
                                        if (fbContent != null)
                                        {
                                            for (int ci = 0; ci < fbContent.Length; ci++)
                                            {
                                                Dictionary<string, object> cItem = fbContent[ci] as Dictionary<string, object>;
                                                if (cItem != null && JsonHelper.GetString(cItem, "type", "") == "text")
                                                {
                                                    stepOut["output"] = JsonHelper.GetString(cItem, "text", "");
                                                }
                                            }
                                        }
                                    }
                                    else
                                    {
                                        failReason = "Primary and fallback ('" + fbTool + "') both failed.";
                                    }
                                }
                                catch (SafetyInterruptException)
                                {
                                    throw;
                                }
                                catch (Exception fbEx)
                                {
                                    failReason = "Primary failed (" + failReason + "); fallback '" + fbTool + "' failed (" + fbEx.Message + ").";
                                }
                            }
                        }

                        if (stepSucceeded)
                        {
                            stepOut["ok"] = true;
                            results.Add(stepOut);
                        }
                        else if (isOptional)
                        {
                            stepOut["ok"] = true;
                            stepOut["skippedOptional"] = true;
                            stepOut["note"] = failReason;
                            results.Add(stepOut);
                        }
                        else
                        {
                            stepOut["ok"] = false;
                            stepOut["error"] = failReason;
                            results.Add(stepOut);
                            anyErr = true;
                            break;
                        }

                        if (i < steps.Count - 1 && stepDelayMs > 0 && subTool != "desktop_wait")
                        {
                            Thread.Sleep(stepDelayMs);
                        }
                    }
                }
                finally
                {
                    SafetyMonitor.EndAction(true, false);
                }

                sw.Stop();
                if (!anyErr)
                {
                    int prevRuns = JsonHelper.GetInt(macro, "runCount", 0);
                    int prevAvg = JsonHelper.GetInt(macro, "avgElapsedMs", 0);
                    int newRuns = prevRuns + 1;
                    int newAvg = (int)((prevAvg * (long)prevRuns + sw.ElapsedMilliseconds) / newRuns);
                    macro["runCount"] = newRuns;
                    macro["avgElapsedMs"] = newAvg;
                    macro["lastRunUtc"] = DateTime.UtcNow.ToString("o");
                    SaveMacrosMap(map);
                }

                res["ok"] = !anyErr;
                res["action"] = "run";
                res["name"] = name;
                res["completedSteps"] = results.Count;
                res["totalSteps"] = steps.Count;
                res["elapsedMs"] = sw.ElapsedMilliseconds;
                res["results"] = results;
                return res;
            }

            throw new ArgumentException("Unknown desktop_memory action: '" + action + "'. Expected list, save, run, delete, suggest, or history.");
        }
    }
}
