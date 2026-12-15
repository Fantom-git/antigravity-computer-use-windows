using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ComputerUse
{
    internal static class CliRouter
    {
        private class ParsedArgs
        {
            public List<string> Positionals = new List<string>();
            public Dictionary<string, string> Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> Flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private static ParsedArgs Parse(string[] args, int startIdx)
        {
            ParsedArgs p = new ParsedArgs();
            for (int i = startIdx; i < args.Length; i++)
            {
                string a = args[i];
                if (a.StartsWith("--"))
                {
                    string key = a.Substring(2);
                    int eq = key.IndexOf('=');
                    if (eq >= 0)
                    {
                        string k = key.Substring(0, eq);
                        string v = key.Substring(eq + 1);
                        p.Options[k] = v;
                    }
                    else if (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                    {
                        p.Options[key] = args[i + 1];
                        i++;
                    }
                    else
                    {
                        p.Flags.Add(key);
                    }
                }
                else
                {
                    p.Positionals.Add(a);
                }
            }
            return p;
        }

        private static string GetStr(ParsedArgs p, string key, string defVal)
        {
            string v;
            return p.Options.TryGetValue(key, out v) ? v : defVal;
        }

        private static bool GetFlag(ParsedArgs p, string key, bool defVal)
        {
            if (p.Flags.Contains(key)) return true;
            string v;
            if (p.Options.TryGetValue(key, out v))
            {
                bool b;
                if (bool.TryParse(v, out b)) return b;
                if (v == "1") return true;
                if (v == "0") return false;
            }
            return defVal;
        }

        private static int GetInt(ParsedArgs p, string key, int defVal)
        {
            string v;
            int n;
            if (p.Options.TryGetValue(key, out v) && int.TryParse(v, out n))
            {
                return n;
            }
            return defVal;
        }

        private static int? GetNullableInt(ParsedArgs p, string key)
        {
            string v;
            int n;
            if (p.Options.TryGetValue(key, out v) && int.TryParse(v, out n))
            {
                return n;
            }
            return null;
        }

        private static long? GetNullableLong(ParsedArgs p, string key)
        {
            string v;
            if (!p.Options.TryGetValue(key, out v)) return null;
            if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                long hex;
                if (long.TryParse(v.Substring(2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out hex))
                {
                    return hex;
                }
            }
            long n;
            if (long.TryParse(v, out n)) return n;
            return null;
        }

        private static int RequireInt(ParsedArgs p, string key)
        {
            int? n = GetNullableInt(p, key);
            if (!n.HasValue) throw new ArgumentException("Missing required integer option --" + key);
            return n.Value;
        }

        private static void PrintHelp()
        {
            Dictionary<string, object> help = new Dictionary<string, object>();
            help["ok"] = true;
            help["version"] = "2.2.1";
            help["usage"] = "computer-use.exe [--mcp | <command> [options]]";
            help["commands"] = new string[]
            {
                "info",
                "screenshot [--out path] [--som] [--grid] [--grid-step 100] [--monitor 0] [--x N --y N --width N --height N] [--hwnd N | --title str] [--max-width 1600] [--format jpeg|png] [--quality 75] [--no-cursor]",
                "ocr [--hwnd N | --title str] [--x N --y N --width N --height N] [--query str] [--words] [--scale 2.0] [--lang en-US] [--max-results 150]",
                "click-text --text str [--hwnd N | --title str] [--occurrence 1] [--offset-x 0] [--offset-y 0] [--scale 2.0] [--lang en-US] [--button left] [--clicks 1]",
                "ui-tree [--hwnd N | --title str] [--query str] [--all] [--max-depth 8] [--max-elements 100] [--timeout-ms 2000]",
                "click [--x N --y N] [--button left|right|middle] [--clicks 1|2|3] [--modifiers ctrl,shift]",
                "click-element (--id N | --name str | --automation-id str | --control-type str) [--hwnd N | --title str] [--invoke] [--button left] [--clicks 1]",
                "move --x N --y N",
                "drag --from-x N --from-y N --to-x N --to-y N [--button left] [--steps 15] [--duration-ms 250]",
                "scroll [--x N --y N] [--delta-y N] [--delta-x N]",
                "type --text str [--x N --y N] [--clear] [--enter] [--delay-ms 0]",
                "hotkey --keys ctrl+c [--repeat 1] [--delay-ms 30]",
                "windows (list|focus|minimize|maximize|restore|move_resize|close|launch) [--hwnd N | --title str | --process str] [--x N --y N --width N --height N] [--program path --args str]",
                "launch-and-wait --program path [--working-dir dir] [--title str] [--args str] [--timeout-ms 15000] [--settle-ms 400] [--query str] [--ocr-query str]",
                "clipboard (get|set|clear|copy_from) [--text str] [--x N --y N] [--hwnd N | --title str] [--no-select-all] [--no-uia]",
                "wait [--ms 500 | --title str | --process str | --text str | --element str | --change | --stable] [--timeout-ms 10000]",
                "safety (status|reset) [--scope app|desktop] [--policy auto_postpone|ask|ignore]",
                "memory (list|suggest|history|delete) [--name str] [--limit 30]"
            };
            Console.WriteLine(JsonHelper.Serialize(help));
        }

        public static int Run(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            try
            {
                if (args == null || args.Length == 0)
                {
                    PrintHelp();
                    return 0;
                }

                string cmd = args[0].Trim().ToLowerInvariant();
                if (cmd == "help" || cmd == "--help" || cmd == "-h")
                {
                    PrintHelp();
                    return 0;
                }

                ParsedArgs p = Parse(args, 1);

                if (cmd == "info")
                {
                    Console.WriteLine(JsonHelper.Serialize(DesktopInfo.GetInfo()));
                    return 0;
                }

                if (cmd == "screenshot")
                {
                    string outPath = GetStr(p, "out", null);
                    string fmt = GetStr(p, "format", "jpeg");
                    if (string.IsNullOrEmpty(outPath))
                    {
                        string dir = Path.Combine(Path.GetTempPath(), "antigravity-computer-use");
                        string ext = string.Equals(fmt, "png", StringComparison.OrdinalIgnoreCase) ? "png" : "jpg";
                        outPath = Path.Combine(dir, "screen-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "." + ext);
                    }

                    bool showCursor = !GetFlag(p, "no-cursor", false);
                    CaptureResult cap = ScreenCapture.Capture(
                        GetNullableInt(p, "monitor"),
                        GetNullableInt(p, "x"),
                        GetNullableInt(p, "y"),
                        GetNullableInt(p, "width"),
                        GetNullableInt(p, "height"),
                        GetNullableLong(p, "hwnd"),
                        GetStr(p, "title", null),
                        GetFlag(p, "som", false),
                        GetFlag(p, "grid", false),
                        GetInt(p, "grid-step", 100),
                        showCursor,
                        GetInt(p, "max-width", 1600),
                        fmt,
                        GetInt(p, "quality", 75),
                        outPath,
                        GetInt(p, "som-max-elements", 80),
                        false);

                    Console.WriteLine(JsonHelper.Serialize(cap.Metadata));
                    return 0;
                }

                if (cmd == "ocr")
                {
                    double sc = 1.0;
                    string scStr = GetStr(p, "scale", null);
                    if (!string.IsNullOrEmpty(scStr)) double.TryParse(scStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out sc);
                    WindowInfo resolvedWin;
                    string lang;
                    long elapsedMs;
                    List<OcrMatch> matches = OcrHelper.Scan(
                        GetNullableInt(p, "monitor"),
                        GetNullableInt(p, "x"),
                        GetNullableInt(p, "y"),
                        GetNullableInt(p, "width"),
                        GetNullableInt(p, "height"),
                        GetNullableLong(p, "hwnd"),
                        GetStr(p, "title", null),
                        GetStr(p, "query", null),
                        GetFlag(p, "words", false),
                        GetInt(p, "max-results", 150),
                        sc,
                        GetStr(p, "lang", null),
                        out resolvedWin,
                        out lang,
                        out elapsedMs);

                    List<object> list = new List<object>();
                    foreach (OcrMatch m in matches) list.Add(m.ToDict());
                    Dictionary<string, object> res = new Dictionary<string, object>();
                    res["ok"] = true;
                    res["lang"] = lang;
                    res["elapsedMs"] = elapsedMs;
                    res["count"] = list.Count;
                    res["window"] = resolvedWin != null ? (object)resolvedWin.ToDict() : null;
                    res["matches"] = list;
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "click-text")
                {
                    double sc = 1.0;
                    string scStr = GetStr(p, "scale", null);
                    if (!string.IsNullOrEmpty(scStr)) double.TryParse(scStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out sc);
                    string text = GetStr(p, "text", p.Positionals.Count > 0 ? p.Positionals[0] : null);
                    Dictionary<string, object> res = OcrHelper.ClickText(
                        text,
                        GetNullableLong(p, "hwnd"),
                        GetStr(p, "title", null),
                        GetNullableInt(p, "x"),
                        GetNullableInt(p, "y"),
                        GetNullableInt(p, "width"),
                        GetNullableInt(p, "height"),
                        GetInt(p, "occurrence", 1),
                        GetInt(p, "offset-x", 0),
                        GetInt(p, "offset-y", 0),
                        GetStr(p, "button", "left"),
                        GetInt(p, "clicks", 1),
                        !GetFlag(p, "no-focus", false),
                        sc,
                        GetStr(p, "lang", null));
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "ui-tree")
                {
                    long? hwndVal = GetNullableLong(p, "hwnd");
                    string title = GetStr(p, "title", null);
                    IntPtr? targetHwnd = null;
                    if (hwndVal.HasValue || !string.IsNullOrEmpty(title))
                    {
                        WindowInfo wi = WindowManager.FindWindow(hwndVal, title, null);
                        if (wi == null) throw new InvalidOperationException("Target window not found.");
                        targetHwnd = new IntPtr(wi.hwnd);
                    }
                    bool interactiveOnly = !GetFlag(p, "all", false);
                    bool timedOut;
                    WindowInfo resolvedWin;
                    long elapsedMs;
                    List<UiElementInfo> els = UiAutomationHelper.Inspect(
                        targetHwnd,
                        GetStr(p, "query", null),
                        interactiveOnly,
                        GetInt(p, "max-depth", 8),
                        GetInt(p, "max-elements", 100),
                        GetInt(p, "timeout-ms", 2000),
                        out timedOut,
                        out resolvedWin,
                        out elapsedMs);

                    List<object> list = new List<object>();
                    foreach (UiElementInfo el in els) list.Add(el.ToDict());

                    Dictionary<string, object> res = new Dictionary<string, object>();
                    res["ok"] = true;
                    res["timedOut"] = timedOut;
                    res["elapsedMs"] = elapsedMs;
                    res["count"] = list.Count;
                    res["window"] = resolvedWin != null ? (object)resolvedWin.ToDict() : null;
                    res["elements"] = list;
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "launch-and-wait")
                {
                    Dictionary<string, object> laArgs = new Dictionary<string, object>();
                    laArgs["program"] = GetStr(p, "program", p.Positionals.Count > 0 ? p.Positionals[0] : null);
                    laArgs["args"] = GetStr(p, "args", null);
                    laArgs["workingDir"] = GetStr(p, "working-dir", null);
                    laArgs["windowTitle"] = GetStr(p, "title", null);
                    laArgs["timeoutMs"] = GetInt(p, "timeout-ms", 15000);
                    laArgs["settleMs"] = GetInt(p, "settle-ms", 400);
                    laArgs["inspectQuery"] = GetStr(p, "query", null);
                    laArgs["ocrQuery"] = GetStr(p, "ocr-query", null);
                    laArgs["reuseIfOpen"] = !GetFlag(p, "no-reuse", false);
                    laArgs["focus"] = !GetFlag(p, "no-focus", false);
                    CaptureResult dummyCap;
                    Dictionary<string, object> res = McpServer.LaunchAndWait(laArgs, out dummyCap);
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "click")
                {
                    List<string> mods = new List<string>();
                    string modStr = GetStr(p, "modifiers", null);
                    if (!string.IsNullOrEmpty(modStr))
                    {
                        foreach (string m in modStr.Split(new char[] { ',', '+' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            mods.Add(m.Trim());
                        }
                    }
                    Dictionary<string, object> res = InputController.Click(
                        GetNullableInt(p, "x"),
                        GetNullableInt(p, "y"),
                        GetStr(p, "button", "left"),
                        GetInt(p, "clicks", 1),
                        mods);
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "click-element")
                {
                    long? hwndVal = GetNullableLong(p, "hwnd");
                    string title = GetStr(p, "title", null);
                    IntPtr? targetHwnd = null;
                    if (hwndVal.HasValue || !string.IsNullOrEmpty(title))
                    {
                        WindowInfo wi = WindowManager.FindWindow(hwndVal, title, null);
                        if (wi == null) throw new InvalidOperationException("Target window not found.");
                        targetHwnd = new IntPtr(wi.hwnd);
                    }
                    Dictionary<string, object> res = UiAutomationHelper.ClickElement(
                        GetNullableInt(p, "id"),
                        GetStr(p, "name", null),
                        GetStr(p, "automation-id", null),
                        GetStr(p, "control-type", null),
                        targetHwnd,
                        GetFlag(p, "invoke", false),
                        GetStr(p, "button", "left"),
                        GetInt(p, "clicks", 1));
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "move")
                {
                    int mx = RequireInt(p, "x");
                    int my = RequireInt(p, "y");
                    InputController.Move(mx, my);
                    Dictionary<string, object> res = new Dictionary<string, object>();
                    res["ok"] = true;
                    res["x"] = mx;
                    res["y"] = my;
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "drag")
                {
                    Dictionary<string, object> res = InputController.Drag(
                        RequireInt(p, "from-x"),
                        RequireInt(p, "from-y"),
                        RequireInt(p, "to-x"),
                        RequireInt(p, "to-y"),
                        GetStr(p, "button", "left"),
                        GetInt(p, "steps", 15),
                        GetInt(p, "duration-ms", 250));
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "scroll")
                {
                    Dictionary<string, object> res = InputController.Scroll(
                        GetNullableInt(p, "x"),
                        GetNullableInt(p, "y"),
                        GetInt(p, "delta-y", 0),
                        GetInt(p, "delta-x", 0));
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "type")
                {
                    string text = GetStr(p, "text", p.Positionals.Count > 0 ? p.Positionals[0] : null);
                    if (text == null) throw new ArgumentException("Missing --text.");
                    Dictionary<string, object> res = InputController.TypeText(
                        text,
                        GetNullableInt(p, "x"),
                        GetNullableInt(p, "y"),
                        GetFlag(p, "clear", false),
                        GetFlag(p, "enter", false),
                        GetInt(p, "delay-ms", 0));
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "hotkey")
                {
                    string keys = GetStr(p, "keys", p.Positionals.Count > 0 ? p.Positionals[0] : null);
                    if (string.IsNullOrEmpty(keys)) throw new ArgumentException("Missing --keys.");
                    Dictionary<string, object> res = InputController.SendHotkey(
                        keys,
                        GetInt(p, "repeat", 1),
                        GetInt(p, "delay-ms", 30));
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "windows")
                {
                    string action = GetStr(p, "action", p.Positionals.Count > 0 ? p.Positionals[0] : "list");
                    Dictionary<string, object> res = WindowManager.ManageWindow(
                        action,
                        GetNullableLong(p, "hwnd"),
                        GetStr(p, "title", null),
                        GetStr(p, "process", null),
                        GetNullableInt(p, "x"),
                        GetNullableInt(p, "y"),
                        GetNullableInt(p, "width"),
                        GetNullableInt(p, "height"),
                        GetStr(p, "program", null),
                        GetStr(p, "args", null),
                        GetStr(p, "working-dir", null),
                        GetFlag(p, "include-untitled", false));
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "clipboard")
                {
                    string action = GetStr(p, "action", p.Positionals.Count > 0 ? p.Positionals[0] : "get");
                    if (string.Equals(action, "copy_from", StringComparison.OrdinalIgnoreCase))
                    {
                        Dictionary<string, object> cRes = InputController.CopyTextFrom(
                            GetNullableInt(p, "x"),
                            GetNullableInt(p, "y"),
                            GetNullableLong(p, "hwnd"),
                            GetStr(p, "title", null),
                            !GetFlag(p, "no-select-all", false),
                            !GetFlag(p, "no-preserve", false),
                            !GetFlag(p, "no-uia", false));
                        Console.WriteLine(JsonHelper.Serialize(cRes));
                        return 0;
                    }
                    string text = GetStr(p, "text", p.Positionals.Count > 1 ? p.Positionals[1] : "");
                    Dictionary<string, object> res = InputController.ClipboardAction(action, text);
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return 0;
                }

                if (cmd == "wait")
                {
                    Dictionary<string, object> res = InputController.WaitSmart(
                        GetInt(p, "ms", 500),
                        GetStr(p, "title", null),
                        GetStr(p, "process", null),
                        GetNullableLong(p, "hwnd"),
                        GetStr(p, "text", null),
                        GetStr(p, "element", null),
                        GetFlag(p, "change", false),
                        GetFlag(p, "stable", false),
                        GetInt(p, "stable-ms", 400),
                        GetInt(p, "poll-ms", 150),
                        GetInt(p, "timeout-ms", 10000));
                    Console.WriteLine(JsonHelper.Serialize(res));
                    return JsonHelper.GetBool(res, "ok", true) ? 0 : 1;
                }

                if (cmd == "safety")
                {
                    Dictionary<string, object> sArgs = new Dictionary<string, object>();
                    sArgs["action"] = GetStr(p, "action", p.Positionals.Count > 0 ? p.Positionals[0] : "status");
                    string scope = GetStr(p, "scope", null);
                    if (!string.IsNullOrEmpty(scope)) sArgs["scopeMode"] = scope;
                    string pol = GetStr(p, "policy", null);
                    if (!string.IsNullOrEmpty(pol)) sArgs["distractionPolicy"] = pol;
                    Console.WriteLine(JsonHelper.Serialize(SafetyMonitor.HandleSafetyTool(sArgs)));
                    return 0;
                }

                if (cmd == "memory")
                {
                    Dictionary<string, object> mArgs = new Dictionary<string, object>();
                    mArgs["action"] = GetStr(p, "action", p.Positionals.Count > 0 ? p.Positionals[0] : "list");
                    string mName = GetStr(p, "name", p.Positionals.Count > 1 ? p.Positionals[1] : null);
                    if (!string.IsNullOrEmpty(mName)) mArgs["name"] = mName;
                    mArgs["limit"] = GetInt(p, "limit", 30);
                    mArgs["minOccurrences"] = GetInt(p, "min-occurrences", 2);
                    Console.WriteLine(JsonHelper.Serialize(MuscleMemory.HandleMemoryTool(mArgs, null)));
                    return 0;
                }

                throw new ArgumentException("Unknown command: " + cmd + ". Run 'computer-use.exe help' for usage.");
            }
            catch (Exception ex)
            {
                Dictionary<string, object> err = new Dictionary<string, object>();
                err["ok"] = false;
                err["error"] = ex.Message;
                Console.WriteLine(JsonHelper.Serialize(err));
                return 1;
            }
        }
    }
}
