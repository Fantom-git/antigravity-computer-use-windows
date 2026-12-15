using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ComputerUse
{
    internal class SafetyInterruptException : Exception
    {
        public string Kind;
        public Dictionary<string, object> Details;

        public SafetyInterruptException(string kind, string message, Dictionary<string, object> details)
            : base(message)
        {
            Kind = kind;
            Details = details ?? new Dictionary<string, object>();
        }
    }

    internal static class SafetyMonitor
    {
        private static readonly object StateLock = new object();
        private static bool _started = false;
        private static Thread _uiThread;

        // Low-level hook delegates kept in static fields so GC never collects them
        private static NativeMethods.LowLevelHookProc _kbProc;
        private static NativeMethods.LowLevelHookProc _mouseProc;
        private static IntPtr _kbHook = IntPtr.Zero;
        private static IntPtr _mouseHook = IntPtr.Zero;

        // Tag every SendInput made by this plugin ("CUSE") so remote-desktop tools (Chrome Remote Desktop,
        // AnyDesk, TeamViewer, RDP) that also inject input are still recognized as human!
        public static readonly IntPtr AgentInputTag = new IntPtr(0x43555345);
        private static long _agentMouseMoveUntilTicks = 0;

        // Triple-ESC tracking using rollover-safe Stopwatch ticks (750ms window)
        private static readonly Queue<long> _escTimestamps = new Queue<long>();
        private static bool _escCurrentlyDown = false;

        // Emergency brake & human-input yield state (ref-counted depth so nested batches don't disarm yield)
        private static volatile bool _emergencyStopped = false;
        private static string _stopReason = "";
        private static volatile bool _humanYielded = false;
        private static string _yieldReason = "";
        private static int _inputActionDepth = 0;
        private static long _inputArmedUntilTicks = 0;
        private static volatile bool _humanYieldEnabled = true;

        public static void MarkAgentMouseMove()
        {
            long until = Stopwatch.GetTimestamp() + (long)(0.125 * Stopwatch.Frequency);
            Interlocked.Exchange(ref _agentMouseMoveUntilTicks, until);
        }

        private static bool IsRecentAgentMouseMove()
        {
            long until = Interlocked.Read(ref _agentMouseMoveUntilTicks);
            return until > 0 && Stopwatch.GetTimestamp() < until;
        }

        // Physical mouse movement accumulator during active input actions
        private static bool _hasHumanMouseAnchor = false;
        private static int _humanMouseAnchorX = 0;
        private static int _humanMouseAnchorY = 0;

        // Per-task app scope fence
        private static string _scopeMode = "desktop"; // "app" or "desktop"
        private static readonly HashSet<string> _allowedProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<long> _allowedHwnds = new HashSet<long>();

        // Distraction policy: "auto_postpone" (default), "ask", "ignore"
        private static string _distractionPolicy = "auto_postpone";
        private static readonly List<Dictionary<string, object>> _postponedLog = new List<Dictionary<string, object>>();

        private static readonly string[] DangerKeywords = new string[]
        {
            "error", "failed", "failure", "warning", "delete", "uninstall", "remove",
            "security", "user account control", "uac", "password", "patient", "dicom",
            "save changes", "confirm", "permission", "certificate", "restart now",
            "format", "overwrite", "critical", "fatal", "crash"
        };

        private static readonly string[] BenignUpdateKeywords = new string[]
        {
            "update available", "windows update", "software update", "update reminder",
            "new version available", "restart required", "remind me later", "not now",
            "ask me later", "postpone", "update ready", "java update", "adobe updater",
            "updater", "available updates", "update notification", "restart later"
        };

        private static readonly string[] SafePostponeButtons = new string[]
        {
            "Remind me later", "Ask me later", "Not now", "Later", "Postpone"
        };

        private static readonly HashSet<string> ShellProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost",
            "Antigravity", "computer-use", "dwm"
        };

        public static void Start()
        {
            lock (StateLock)
            {
                if (_started) return;
                _started = true;
            }

            ManualResetEventSlim ready = new ManualResetEventSlim(false);
            _uiThread = new Thread(delegate()
            {
                try
                {
                    Application.SetCompatibleTextRenderingDefault(false);
                    SafetyOverlayController.InitOnUiThread(delegate()
                    {
                        TriggerEmergencyStop("STOP button clicked on overlay");
                    });

                    InstallHooks();
                    ready.Set();
                    Application.Run();
                }
                catch
                {
                    try { ready.Set(); } catch { }
                }
                finally
                {
                    UninstallHooks();
                }
            });
            _uiThread.IsBackground = true;
            _uiThread.SetApartmentState(ApartmentState.STA);
            _uiThread.Start();
            ready.Wait(2000);
        }

        private static void InstallHooks()
        {
            _kbProc = KeyboardHookCallback;
            _mouseProc = MouseHookCallback;

            IntPtr hMod = IntPtr.Zero;
            try
            {
                using (Process cur = Process.GetCurrentProcess())
                using (ProcessModule mod = cur.MainModule)
                {
                    if (mod != null)
                    {
                        hMod = NativeMethods.GetModuleHandle(mod.ModuleName);
                    }
                }
            }
            catch
            {
            }

            _kbHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _kbProc, hMod, 0);
            _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseProc, hMod, 0);
        }

        private static void UninstallHooks()
        {
            if (_kbHook != IntPtr.Zero)
            {
                try { NativeMethods.UnhookWindowsHookEx(_kbHook); } catch { }
                _kbHook = IntPtr.Zero;
            }
            if (_mouseHook != IntPtr.Zero)
            {
                try { NativeMethods.UnhookWindowsHookEx(_mouseHook); } catch { }
                _mouseHook = IntPtr.Zero;
            }
        }

        private static bool IsHumanYieldArmed()
        {
            if (!_humanYieldEnabled || _emergencyStopped || _humanYielded || SafetyOverlayController.IsPromptActive) return false;
            if (Volatile.Read(ref _inputActionDepth) > 0) return true;
            long until = Interlocked.Read(ref _inputArmedUntilTicks);
            return until > 0 && Stopwatch.GetTimestamp() < until;
        }

        private static void ExtendHumanYieldWindow(double seconds)
        {
            long target = Stopwatch.GetTimestamp() + (long)(seconds * Stopwatch.Frequency);
            long cur = Interlocked.Read(ref _inputArmedUntilTicks);
            if (target > cur)
            {
                Interlocked.Exchange(ref _inputArmedUntilTicks, target);
            }
        }

        private static IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                bool isKeyDown = (msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN);
                bool isKeyUp = (msg == 0x0101 || msg == 0x0105);

                NativeMethods.KBDLLHOOKSTRUCT kb = (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(
                    lParam, typeof(NativeMethods.KBDLLHOOKSTRUCT));

                // Treat all keyboard input EXCEPT our own tagged SendInput as human (works over Chrome Remote Desktop / RDP!)
                bool isOwnAgentKey = (kb.dwExtraInfo == AgentInputTag);
                if (!isOwnAgentKey)
                {
                    if (kb.vkCode == NativeMethods.VK_ESCAPE)
                    {
                        if (isKeyUp)
                        {
                            _escCurrentlyDown = false;
                        }
                        else if (isKeyDown && !_escCurrentlyDown)
                        {
                            _escCurrentlyDown = true;
                            long now = Stopwatch.GetTimestamp();
                            long windowTicks = (long)(0.75 * Stopwatch.Frequency);
                            lock (StateLock)
                            {
                                _escTimestamps.Enqueue(now);
                                while (_escTimestamps.Count > 0 && (now - _escTimestamps.Peek()) > windowTicks)
                                {
                                    _escTimestamps.Dequeue();
                                }
                                if (_escTimestamps.Count >= 3)
                                {
                                    _escTimestamps.Clear();
                                    ThreadPool.QueueUserWorkItem(delegate { TriggerEmergencyStop("Triple-ESC pressed"); });
                                }
                            }
                        }
                    }
                    else if (isKeyDown && IsHumanYieldArmed())
                    {
                        ThreadPool.QueueUserWorkItem(delegate { TriggerHumanYield("Human keyboard press detected"); });
                    }
                }
            }
            return NativeMethods.CallNextHookEx(_kbHook, nCode, wParam, lParam);
        }

        private static IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && IsHumanYieldArmed())
            {
                NativeMethods.MSLLHOOKSTRUCT ms = (NativeMethods.MSLLHOOKSTRUCT)Marshal.PtrToStructure(
                    lParam, typeof(NativeMethods.MSLLHOOKSTRUCT));

                // Treat all mouse input EXCEPT our own tagged SendInput / SetCursorPos window as human (works over CRD/RDP!)
                bool isOwnAgentMouse = (ms.dwExtraInfo == AgentInputTag) || IsRecentAgentMouseMove();
                if (!isOwnAgentMouse)
                {
                    int msg = wParam.ToInt32();
                    if (msg == NativeMethods.WM_LBUTTONDOWN || msg == NativeMethods.WM_RBUTTONDOWN ||
                        msg == NativeMethods.WM_MBUTTONDOWN || msg == NativeMethods.WM_MOUSEWHEEL)
                    {
                        ThreadPool.QueueUserWorkItem(delegate { TriggerHumanYield("Human mouse click/scroll detected"); });
                    }
                    else if (msg == NativeMethods.WM_MOUSEMOVE)
                    {
                        if (!_hasHumanMouseAnchor)
                        {
                            _hasHumanMouseAnchor = true;
                            _humanMouseAnchorX = ms.pt.X;
                            _humanMouseAnchorY = ms.pt.Y;
                        }
                        else
                        {
                            int dx = ms.pt.X - _humanMouseAnchorX;
                            int dy = ms.pt.Y - _humanMouseAnchorY;
                            if (dx * dx + dy * dy >= 45 * 45)
                            {
                                ThreadPool.QueueUserWorkItem(delegate { TriggerHumanYield("Human mouse movement detected"); });
                            }
                        }
                    }
                }
            }
            return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        public static void TriggerEmergencyStop(string reason)
        {
            lock (StateLock)
            {
                _emergencyStopped = true;
                _stopReason = reason ?? "Emergency brake triggered";
                Interlocked.Exchange(ref _inputActionDepth, 0);
                Interlocked.Exchange(ref _inputArmedUntilTicks, 0);
            }
            try { InputController.ReleaseAllModifiers(); } catch { }
            SafetyOverlayController.SetState(OverlayVisualState.Stopped, _stopReason, 8000);
        }

        public static void TriggerHumanYield(string reason)
        {
            lock (StateLock)
            {
                if (_emergencyStopped || _humanYielded) return;
                _humanYielded = true;
                _yieldReason = reason ?? "Human input detected";
                Interlocked.Exchange(ref _inputActionDepth, 0);
                Interlocked.Exchange(ref _inputArmedUntilTicks, 0);
            }
            try { InputController.ReleaseAllModifiers(); } catch { }
            SafetyOverlayController.SetState(OverlayVisualState.Paused, _yieldReason, 8000);
        }

        public static void ThrowIfStoppedOrYielded()
        {
            if (_emergencyStopped)
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["ok"] = false;
                d["abortedByUser"] = true;
                d["reason"] = _stopReason;
                d["actionRequired"] = "User triggered the Emergency Brake (Triple-ESC or STOP button). Do NOT call desktop_safety(action='reset') or retry input until the user explicitly tells you to resume.";
                throw new SafetyInterruptException("emergency_stop", "Aborted by Emergency Brake: " + _stopReason, d);
            }
            if (_humanYielded)
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["ok"] = false;
                d["yieldedToHuman"] = true;
                d["reason"] = _yieldReason;
                d["actionRequired"] = "Human mouse/keyboard input detected during automation. Control yielded to user; pause and check with user before resuming.";
                throw new SafetyInterruptException("human_yield", "Yielded control to human: " + _yieldReason, d);
            }
        }

        public static void BeginAction(string label, bool isInputAction, bool isWaitAction)
        {
            ThrowIfStoppedOrYielded();
            if (isInputAction)
            {
                if (Interlocked.Increment(ref _inputActionDepth) == 1)
                {
                    _hasHumanMouseAnchor = false;
                }
                ExtendHumanYieldWindow(15.0);
            }
            else if (isWaitAction && Interlocked.Read(ref _inputArmedUntilTicks) > 0)
            {
                if (Interlocked.Increment(ref _inputActionDepth) == 1)
                {
                    _hasHumanMouseAnchor = false;
                }
            }
            SafetyOverlayController.SetState(OverlayVisualState.Active, label, 0);
        }

        public static void EndAction(bool isInputAction, bool isWaitAction)
        {
            if (isInputAction || isWaitAction)
            {
                int rem = Interlocked.Decrement(ref _inputActionDepth);
                if (rem < 0)
                {
                    Interlocked.Exchange(ref _inputActionDepth, 0);
                    rem = 0;
                }
                if (rem == 0)
                {
                    _hasHumanMouseAnchor = false;
                    if (isInputAction && !_emergencyStopped && !_humanYielded)
                    {
                        Interlocked.Exchange(ref _inputArmedUntilTicks, Stopwatch.GetTimestamp() + (long)(4.0 * Stopwatch.Frequency));
                    }
                }
            }
            if (!_emergencyStopped && !_humanYielded)
            {
                SafetyOverlayController.SetState(OverlayVisualState.Active, "Computer Use Active", 3500);
            }
        }

        public static void RegisterAllowedApp(string processName, long? hwnd)
        {
            lock (StateLock)
            {
                if (!string.IsNullOrWhiteSpace(processName))
                {
                    _allowedProcesses.Add(processName.Trim());
                }
                if (hwnd.HasValue && hwnd.Value != 0)
                {
                    _allowedHwnds.Add(hwnd.Value);
                }
            }
        }

        public static bool IsWindowAllowed(WindowInfo win)
        {
            if (win == null) return true;
            lock (StateLock)
            {
                if (_scopeMode != "app") return true;
                if (_allowedProcesses.Count == 0 && _allowedHwnds.Count == 0) return true;
                if (_allowedHwnds.Contains(win.hwnd)) return true;
                if (!string.IsNullOrEmpty(win.processName) && _allowedProcesses.Contains(win.processName)) return true;
                return false;
            }
        }

        public static void EnforceScopeAndDistractions(long? expectedHwnd, string expectedTitle, string expectedProcess)
        {
            ThrowIfStoppedOrYielded();

            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero || SafetyOverlayController.IsOverlayHwnd(fg)) return;

            WindowInfo fgInfo = WindowManager.GetWindowInfo(fg, fg);
            if (fgInfo == null) return;

            bool matchesExpected = false;
            if (expectedHwnd.HasValue && fgInfo.hwnd == expectedHwnd.Value) matchesExpected = true;
            if (!string.IsNullOrEmpty(expectedTitle) && !string.IsNullOrEmpty(fgInfo.title) &&
                fgInfo.title.IndexOf(expectedTitle, StringComparison.OrdinalIgnoreCase) >= 0) matchesExpected = true;
            if (!string.IsNullOrEmpty(expectedProcess) && !string.IsNullOrEmpty(fgInfo.processName) &&
                fgInfo.processName.IndexOf(expectedProcess, StringComparison.OrdinalIgnoreCase) >= 0) matchesExpected = true;

            if (matchesExpected) return;

            // Check if this is an unexpected popup / distraction outside allowed scope
            bool inScope = IsWindowAllowed(fgInfo);
            bool hasExpectedTarget = expectedHwnd.HasValue || !string.IsNullOrEmpty(expectedTitle) || !string.IsNullOrEmpty(expectedProcess);

            if (!inScope || (hasExpectedTarget && !ShellProcesses.Contains(fgInfo.processName ?? "")))
            {
                // First evaluate distraction guard if policy isn't "ignore"
                if (_distractionPolicy != "ignore" && !ShellProcesses.Contains(fgInfo.processName ?? ""))
                {
                    string ocrText = TryQuickOcrSummary(fgInfo);
                    string combined = ((fgInfo.title ?? "") + " " + ocrText).ToLowerInvariant();

                    bool hasDanger = ContainsAny(combined, DangerKeywords);
                    bool isBenignUpdate = !hasDanger && ContainsAny(combined, BenignUpdateKeywords);

                    if (isBenignUpdate && _distractionPolicy == "auto_postpone")
                    {
                        string actionTaken = TryPostponePopup(fgInfo);
                        Dictionary<string, object> entry = new Dictionary<string, object>();
                        entry["timestampUtc"] = DateTime.UtcNow.ToString("o");
                        entry["title"] = fgInfo.title;
                        entry["processName"] = fgInfo.processName;
                        entry["action"] = actionTaken;
                        lock (StateLock)
                        {
                            _postponedLog.Add(entry);
                            if (_postponedLog.Count > 50) _postponedLog.RemoveAt(0);
                        }
                        return;
                    }

                    if (!inScope)
                    {
                        SafetyOverlayController.SetState(OverlayVisualState.Paused, "Unexpected popup/window", 8000);
                        Dictionary<string, object> details = new Dictionary<string, object>();
                        details["ok"] = false;
                        details["distractionDetected"] = !hasExpectedTarget || !inScope;
                        details["scopeBlocked"] = !inScope;
                        details["activeWindow"] = fgInfo.ToDict();
                        details["ocrSummary"] = ocrText;
                        details["scopeMode"] = _scopeMode;
                        details["allowedApps"] = GetAllowedProcessList();
                        details["actionRequired"] = "An unexpected window/popup outside the authorized scope appeared. Report its contents to the user and ask for permission before interacting with it.";
                        throw new SafetyInterruptException("distraction",
                            "Paused due to unexpected window '" + fgInfo.title + "' (" + fgInfo.processName + ").", details);
                    }
                }
                else if (!inScope)
                {
                    SafetyOverlayController.SetState(OverlayVisualState.Paused, "App scope blocked", 8000);
                    Dictionary<string, object> details = new Dictionary<string, object>();
                    details["ok"] = false;
                    details["scopeBlocked"] = true;
                    details["activeWindow"] = fgInfo.ToDict();
                    details["scopeMode"] = _scopeMode;
                    details["allowedApps"] = GetAllowedProcessList();
                    details["actionRequired"] = "Target window is outside allowedApps scope. Ask user whether to expand app scope or switch to whole-desktop mode.";
                    throw new SafetyInterruptException("scope_blocked",
                        "Window '" + fgInfo.title + "' (" + fgInfo.processName + ") is outside allowed app scope.", details);
                }
            }
        }

        private static string TryQuickOcrSummary(WindowInfo win)
        {
            try
            {
                WindowInfo resolved;
                string lang;
                long ms;
                List<OcrMatch> matches = OcrHelper.Scan(
                    null, null, null, null, null,
                    win.hwnd, null, null, false, 25,
                    out resolved, out lang, out ms);
                List<string> parts = new List<string>();
                foreach (OcrMatch m in matches)
                {
                    if (!string.IsNullOrWhiteSpace(m.text)) parts.Add(m.text.Trim());
                }
                string joined = string.Join(" | ", parts.ToArray());
                if (joined.Length > 400) joined = joined.Substring(0, 397) + "...";
                return joined;
            }
            catch
            {
                return "";
            }
        }

        private static string TryPostponePopup(WindowInfo popup)
        {
            // Try safe non-destructive postpone buttons via OCR first
            foreach (string btn in SafePostponeButtons)
            {
                try
                {
                    WindowInfo resolved;
                    string lang;
                    long ms;
                    List<OcrMatch> found = OcrHelper.Scan(
                        null, null, null, null, null,
                        popup.hwnd, null, btn, false, 5,
                        out resolved, out lang, out ms);
                    if (found.Count > 0)
                    {
                        InputController.Click(found[0].cx, found[0].cy, "left", 1, null);
                        Thread.Sleep(150);
                        return "clicked '" + btn + "'";
                    }
                }
                catch
                {
                }
            }

            // Fallback: safely minimize the update popup (100% non-destructive)
            try
            {
                NativeMethods.ShowWindow(new IntPtr(popup.hwnd), NativeMethods.SW_MINIMIZE);
                Thread.Sleep(120);
                return "minimized";
            }
            catch
            {
                return "ignored";
            }
        }

        private static bool ContainsAny(string text, string[] keywords)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (string kw in keywords)
            {
                if (text.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        private static List<string> GetAllowedProcessList()
        {
            lock (StateLock)
            {
                return new List<string>(_allowedProcesses);
            }
        }

        public static Dictionary<string, object> HandleSafetyTool(Dictionary<string, object> args)
        {
            string action = JsonHelper.GetString(args, "action", "status").Trim().ToLowerInvariant();
            Dictionary<string, object> res = new Dictionary<string, object>();

            if (action == "reset" || action == "resume")
            {
                // If Emergency Brake (Triple-ESC / STOP pill) was triggered, require a human click on the
                // lightweight Resume prompt so the AI cannot silently override your kill switch.
                if (_emergencyStopped)
                {
                    bool approved = SafetyOverlayController.RequestResumeApproval(_stopReason, 45);
                    if (!approved)
                    {
                        res["ok"] = false;
                        res["action"] = "reset";
                        res["resumeDenied"] = true;
                        res["reason"] = "Human kept Emergency Brake active (clicked Keep stopped or 45s prompt timed out).";
                        res["status"] = GetStatusDict();
                        return res;
                    }
                }

                lock (StateLock)
                {
                    _emergencyStopped = false;
                    _stopReason = "";
                    _humanYielded = false;
                    _yieldReason = "";
                    _escTimestamps.Clear();
                    Interlocked.Exchange(ref _inputActionDepth, 0);
                    Interlocked.Exchange(ref _inputArmedUntilTicks, 0);
                }
                SafetyOverlayController.SetState(OverlayVisualState.Hidden, "", 0);
                res["ok"] = true;
                res["action"] = "reset";
                res["status"] = GetStatusDict();
                return res;
            }

            if (action == "set_scope")
            {
                string mode = JsonHelper.GetString(args, "scopeMode", "app").Trim().ToLowerInvariant();
                if (mode != "app" && mode != "desktop")
                {
                    throw new ArgumentException("scopeMode must be 'app' or 'desktop'.");
                }
                List<string> apps = JsonHelper.GetStringList(args, "allowedApps");
                lock (StateLock)
                {
                    _scopeMode = mode;
                    if (args.ContainsKey("allowedApps"))
                    {
                        _allowedProcesses.Clear();
                        _allowedHwnds.Clear();
                        foreach (string a in apps)
                        {
                            if (!string.IsNullOrWhiteSpace(a)) _allowedProcesses.Add(a.Trim());
                        }
                    }
                }
                res["ok"] = true;
                res["action"] = "set_scope";
                res["status"] = GetStatusDict();
                return res;
            }

            if (action == "set_distraction_policy")
            {
                string pol = JsonHelper.GetString(args, "distractionPolicy", "auto_postpone").Trim().ToLowerInvariant();
                if (pol != "auto_postpone" && pol != "ask" && pol != "ignore")
                {
                    throw new ArgumentException("distractionPolicy must be 'auto_postpone', 'ask', or 'ignore'.");
                }
                lock (StateLock)
                {
                    _distractionPolicy = pol;
                }
                res["ok"] = true;
                res["action"] = "set_distraction_policy";
                res["status"] = GetStatusDict();
                return res;
            }

            if (action == "set_human_yield")
            {
                _humanYieldEnabled = JsonHelper.GetBool(args, "enabled", true);
                res["ok"] = true;
                res["action"] = "set_human_yield";
                res["status"] = GetStatusDict();
                return res;
            }

            if (action == "overlay")
            {
                if (args.ContainsKey("excludeFromCapture"))
                {
                    SafetyOverlayController.SetExcludeFromCapture(JsonHelper.GetBool(args, "excludeFromCapture", false));
                }
                string stateStr = JsonHelper.GetString(args, "overlayState", "hidden").Trim().ToLowerInvariant();
                string msg = JsonHelper.GetString(args, "overlayMessage", "");
                int hideMs = JsonHelper.GetInt(args, "autoHideMs", 0);
                OverlayVisualState st = OverlayVisualState.Hidden;
                if (stateStr == "active") st = OverlayVisualState.Active;
                else if (stateStr == "paused") st = OverlayVisualState.Paused;
                else if (stateStr == "stopped") st = OverlayVisualState.Stopped;
                else Interlocked.Exchange(ref _inputArmedUntilTicks, 0);
                SafetyOverlayController.SetState(st, msg, hideMs);
                res["ok"] = true;
                res["action"] = "overlay";
                res["overlayState"] = stateStr;
                res["excludeFromCapture"] = SafetyOverlayController.ExcludeFromCapture;
                return res;
            }

            // Default: status
            res = GetStatusDict();
            res["ok"] = true;
            return res;
        }

        public static Dictionary<string, object> GetStatusDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            lock (StateLock)
            {
                d["hooksInstalled"] = (_kbHook != IntPtr.Zero && _mouseHook != IntPtr.Zero);
                d["brakeTrigger"] = "Triple-tap ESC (within 750ms) or STOP pill";
                d["emergencyStopped"] = _emergencyStopped;
                if (_emergencyStopped) d["stopReason"] = _stopReason;
                d["humanYieldEnabled"] = _humanYieldEnabled;
                d["humanYieldArmed"] = IsHumanYieldArmed();
                d["humanYielded"] = _humanYielded;
                if (_humanYielded) d["yieldReason"] = _yieldReason;
                d["overlayExcludeFromCapture"] = SafetyOverlayController.ExcludeFromCapture;
                d["scopeMode"] = _scopeMode;
                d["allowedApps"] = new List<string>(_allowedProcesses);
                d["distractionPolicy"] = _distractionPolicy;
                d["postponedDistractionsCount"] = _postponedLog.Count;
                if (_postponedLog.Count > 0)
                {
                    int start = Math.Max(0, _postponedLog.Count - 5);
                    List<object> recent = new List<object>();
                    for (int i = start; i < _postponedLog.Count; i++) recent.Add(_postponedLog[i]);
                    d["recentPostponedDistractions"] = recent;
                }
            }
            return d;
        }
    }
}
