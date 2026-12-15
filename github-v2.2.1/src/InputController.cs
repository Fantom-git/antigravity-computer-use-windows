using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace ComputerUse
{
    internal static class InputController
    {
        private static readonly Dictionary<string, ushort> KeyMap = BuildKeyMap();
        private static readonly HashSet<ushort> ExtendedKeys = new HashSet<ushort>
        {
            0x21, // VK_PRIOR (Page Up)
            0x22, // VK_NEXT (Page Down)
            0x23, // VK_END
            0x24, // VK_HOME
            0x25, // VK_LEFT
            0x26, // VK_UP
            0x27, // VK_RIGHT
            0x28, // VK_DOWN
            0x2D, // VK_INSERT
            0x2E, // VK_DELETE
            0x5B, // VK_LWIN
            0x5C, // VK_RWIN
            0x5D, // VK_APPS
            0xA3, // VK_RCONTROL
            0xA5  // VK_RMENU
        };

        private static Dictionary<string, ushort> BuildKeyMap()
        {
            Dictionary<string, ushort> m = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase);

            // Modifiers
            m["ctrl"] = 0x11;
            m["control"] = 0x11;
            m["lctrl"] = 0xA2;
            m["rctrl"] = 0xA3;
            m["alt"] = 0x12;
            m["menu"] = 0x12;
            m["lalt"] = 0xA4;
            m["ralt"] = 0xA5;
            m["shift"] = 0x10;
            m["lshift"] = 0xA0;
            m["rshift"] = 0xA1;
            m["win"] = 0x5B;
            m["lwin"] = 0x5B;
            m["rwin"] = 0x5C;
            m["meta"] = 0x5B;
            m["super"] = 0x5B;
            m["apps"] = 0x5D;

            // Common keys
            m["enter"] = 0x0D;
            m["return"] = 0x0D;
            m["tab"] = 0x09;
            m["esc"] = 0x1B;
            m["escape"] = 0x1B;
            m["space"] = 0x20;
            m["backspace"] = 0x08;
            m["bs"] = 0x08;
            m["back"] = 0x08;
            m["delete"] = 0x2E;
            m["del"] = 0x2E;
            m["insert"] = 0x2D;
            m["ins"] = 0x2D;
            m["home"] = 0x24;
            m["end"] = 0x23;
            m["pageup"] = 0x21;
            m["pgup"] = 0x21;
            m["pagedown"] = 0x22;
            m["pgdn"] = 0x22;
            m["up"] = 0x26;
            m["down"] = 0x28;
            m["left"] = 0x25;
            m["right"] = 0x27;
            m["capslock"] = 0x14;
            m["numlock"] = 0x90;
            m["scrolllock"] = 0x91;
            m["printscreen"] = 0x2C;
            m["prtsc"] = 0x2C;
            m["pause"] = 0x13;
            m["break"] = 0x13;

            // Punctuation
            m["plus"] = 0xBB;
            m["equal"] = 0xBB;
            m["="] = 0xBB;
            m["minus"] = 0xBD;
            m["-"] = 0xBD;
            m["comma"] = 0xBC;
            m[","] = 0xBC;
            m["period"] = 0xBE;
            m["dot"] = 0xBE;
            m["."] = 0xBE;
            m["slash"] = 0xBF;
            m["/"] = 0xBF;
            m["backslash"] = 0xDC;
            m["\\"] = 0xDC;
            m["semicolon"] = 0xBA;
            m[";"] = 0xBA;
            m["quote"] = 0xDE;
            m["'"] = 0xDE;
            m["grave"] = 0xC0;
            m["backtick"] = 0xC0;
            m["`"] = 0xC0;
            m["lbracket"] = 0xDB;
            m["["] = 0xDB;
            m["rbracket"] = 0xDD;
            m["]"] = 0xDD;

            // Function keys F1-F24
            for (int f = 1; f <= 24; f++)
            {
                m["f" + f] = (ushort)(0x6F + f);
            }

            // Letters A-Z
            for (char c = 'a'; c <= 'z'; c++)
            {
                m[c.ToString()] = (ushort)char.ToUpperInvariant(c);
            }

            // Digits 0-9
            for (char d = '0'; d <= '9'; d++)
            {
                m[d.ToString()] = (ushort)d;
            }

            // Numpad 0-9
            for (int n = 0; n <= 9; n++)
            {
                m["num" + n] = (ushort)(0x60 + n);
                m["numpad" + n] = (ushort)(0x60 + n);
            }

            return m;
        }

        private static ushort ResolveKey(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new ArgumentException("Empty key token.");
            }
            string t = token.Trim();
            ushort vk;
            if (KeyMap.TryGetValue(t, out vk))
            {
                return vk;
            }
            throw new ArgumentException("Unknown key name: '" + token + "'.");
        }

        private static NativeMethods.INPUT MakeMouseInput(int dx, int dy, uint mouseData, uint flags)
        {
            NativeMethods.INPUT inp = new NativeMethods.INPUT();
            inp.type = NativeMethods.INPUT_MOUSE;
            inp.U.mi = new NativeMethods.MOUSEINPUT();
            inp.U.mi.dx = dx;
            inp.U.mi.dy = dy;
            inp.U.mi.mouseData = mouseData;
            inp.U.mi.dwFlags = flags;
            inp.U.mi.time = 0;
            inp.U.mi.dwExtraInfo = SafetyMonitor.AgentInputTag;
            return inp;
        }

        private static NativeMethods.INPUT MakeKeyInput(ushort vk, ushort scan, uint flags)
        {
            NativeMethods.INPUT inp = new NativeMethods.INPUT();
            inp.type = NativeMethods.INPUT_KEYBOARD;
            inp.U.ki = new NativeMethods.KEYBDINPUT();
            inp.U.ki.wVk = vk;
            inp.U.ki.wScan = scan;
            inp.U.ki.dwFlags = flags;
            inp.U.ki.time = 0;
            inp.U.ki.dwExtraInfo = SafetyMonitor.AgentInputTag;
            return inp;
        }

        private static void SendChecked(NativeMethods.INPUT[] inputs)
        {
            if (inputs == null || inputs.Length == 0) return;
            uint sent = NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
            if (sent == 0)
            {
                int err = Marshal.GetLastWin32Error();
                throw new InvalidOperationException("SendInput failed (Win32 error " + err + "). Target window may be elevated (UIPI) or desktop locked.");
            }
        }

        private static void ToAbsoluteVirtualCoords(int x, int y, out int absX, out int absY)
        {
            int vx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            int vy = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
            int vw = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            int vh = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
            if (vw <= 1) vw = 1;
            if (vh <= 1) vh = 1;

            double nx = ((double)(x - vx) * 65535.0) / (double)(vw - 1);
            double ny = ((double)(y - vy) * 65535.0) / (double)(vh - 1);
            if (nx < 0) nx = 0;
            if (nx > 65535) nx = 65535;
            if (ny < 0) ny = 0;
            if (ny > 65535) ny = 65535;
            absX = (int)Math.Round(nx);
            absY = (int)Math.Round(ny);
        }

        public static void Move(int x, int y)
        {
            SafetyMonitor.MarkAgentMouseMove();
            NativeMethods.SetCursorPos(x, y);
            int ax, ay;
            ToAbsoluteVirtualCoords(x, y, out ax, out ay);
            NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[]
            {
                MakeMouseInput(ax, ay, 0, NativeMethods.MOUSEEVENTF_MOVE | NativeMethods.MOUSEEVENTF_ABSOLUTE | NativeMethods.MOUSEEVENTF_VIRTUALDESK)
            };
            SendChecked(inputs);
        }

        private static void GetButtonFlags(string button, out uint downFlag, out uint upFlag)
        {
            string b = string.IsNullOrEmpty(button) ? "left" : button.Trim().ToLowerInvariant();
            if (b == "left")
            {
                downFlag = NativeMethods.MOUSEEVENTF_LEFTDOWN;
                upFlag = NativeMethods.MOUSEEVENTF_LEFTUP;
                return;
            }
            if (b == "right")
            {
                downFlag = NativeMethods.MOUSEEVENTF_RIGHTDOWN;
                upFlag = NativeMethods.MOUSEEVENTF_RIGHTUP;
                return;
            }
            if (b == "middle")
            {
                downFlag = NativeMethods.MOUSEEVENTF_MIDDLEDOWN;
                upFlag = NativeMethods.MOUSEEVENTF_MIDDLEUP;
                return;
            }
            throw new ArgumentException("Unknown mouse button: '" + button + "'. Expected left, right, or middle.");
        }

        private static void SendVk(ushort vk, bool keyUp)
        {
            uint flags = keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0;
            if (ExtendedKeys.Contains(vk))
            {
                flags |= NativeMethods.KEYEVENTF_EXTENDEDKEY;
            }
            ushort scan = (ushort)NativeMethods.MapVirtualKey(vk, 0);
            SendChecked(new NativeMethods.INPUT[] { MakeKeyInput(vk, scan, flags) });
        }

        public static void ReleaseAllModifiers()
        {
            ushort[] modKeys = new ushort[] { 0x11, 0xA2, 0xA3, 0x12, 0xA4, 0xA5, 0x10, 0xA0, 0xA1, 0x5B, 0x5C };
            foreach (ushort vk in modKeys)
            {
                try
                {
                    if ((NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0)
                    {
                        SendVk(vk, true);
                    }
                }
                catch
                {
                }
            }
            try
            {
                if ((NativeMethods.GetAsyncKeyState(0x01) & 0x8000) != 0)
                    SendChecked(new NativeMethods.INPUT[] { MakeMouseInput(0, 0, 0, NativeMethods.MOUSEEVENTF_LEFTUP) });
                if ((NativeMethods.GetAsyncKeyState(0x02) & 0x8000) != 0)
                    SendChecked(new NativeMethods.INPUT[] { MakeMouseInput(0, 0, 0, NativeMethods.MOUSEEVENTF_RIGHTUP) });
                if ((NativeMethods.GetAsyncKeyState(0x04) & 0x8000) != 0)
                    SendChecked(new NativeMethods.INPUT[] { MakeMouseInput(0, 0, 0, NativeMethods.MOUSEEVENTF_MIDDLEUP) });
            }
            catch
            {
            }
        }

        public static Dictionary<string, object> Click(int? x, int? y, string button, int clicks, List<string> modifiers)
        {
            SafetyMonitor.ThrowIfStoppedOrYielded();
            uint downFlag, upFlag;
            GetButtonFlags(button, out downFlag, out upFlag);
            if (clicks < 1) clicks = 1;
            if (clicks > 3) clicks = 3;

            List<ushort> modVks = new List<ushort>();
            if (modifiers != null)
            {
                foreach (string m in modifiers)
                {
                    if (!string.IsNullOrWhiteSpace(m))
                    {
                        modVks.Add(ResolveKey(m));
                    }
                }
            }

            try
            {
                foreach (ushort mvk in modVks)
                {
                    SendVk(mvk, false);
                }

                if (x.HasValue && y.HasValue)
                {
                    Move(x.Value, y.Value);
                    Thread.Sleep(10);
                }

                for (int i = 0; i < clicks; i++)
                {
                    SendChecked(new NativeMethods.INPUT[] { MakeMouseInput(0, 0, 0, downFlag) });
                    Thread.Sleep(15);
                    SendChecked(new NativeMethods.INPUT[] { MakeMouseInput(0, 0, 0, upFlag) });
                    if (i < clicks - 1)
                    {
                        Thread.Sleep(35);
                    }
                }
            }
            finally
            {
                for (int i = modVks.Count - 1; i >= 0; i--)
                {
                    try { SendVk(modVks[i], true); } catch { }
                }
            }

            NativeMethods.POINT pt;
            NativeMethods.GetCursorPos(out pt);

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["button"] = string.IsNullOrEmpty(button) ? "left" : button.ToLowerInvariant();
            res["clicks"] = clicks;
            res["x"] = pt.X;
            res["y"] = pt.Y;
            return res;
        }

        public static Dictionary<string, object> Drag(int fromX, int fromY, int toX, int toY, string button, int steps, int durationMs)
        {
            uint downFlag, upFlag;
            GetButtonFlags(button, out downFlag, out upFlag);
            if (steps < 2) steps = 10;
            if (durationMs < 20) durationMs = 250;

            Move(fromX, fromY);
            Thread.Sleep(25);
            SendChecked(new NativeMethods.INPUT[] { MakeMouseInput(0, 0, 0, downFlag) });
            Thread.Sleep(25);

            int stepSleep = Math.Max(5, durationMs / steps);
            for (int i = 1; i <= steps; i++)
            {
                SafetyMonitor.ThrowIfStoppedOrYielded();
                double t = (double)i / (double)steps;
                int cx = (int)Math.Round(fromX + (toX - fromX) * t);
                int cy = (int)Math.Round(fromY + (toY - fromY) * t);
                Move(cx, cy);
                Thread.Sleep(stepSleep);
            }

            SendChecked(new NativeMethods.INPUT[] { MakeMouseInput(0, 0, 0, upFlag) });

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["fromX"] = fromX;
            res["fromY"] = fromY;
            res["toX"] = toX;
            res["toY"] = toY;
            res["button"] = string.IsNullOrEmpty(button) ? "left" : button.ToLowerInvariant();
            return res;
        }

        public static Dictionary<string, object> Scroll(int? x, int? y, int deltaY, int deltaX)
        {
            if (x.HasValue && y.HasValue)
            {
                Move(x.Value, y.Value);
                Thread.Sleep(15);
            }

            if (deltaY != 0)
            {
                int wheelVal = deltaY * 120;
                SendChecked(new NativeMethods.INPUT[] { MakeMouseInput(0, 0, unchecked((uint)wheelVal), NativeMethods.MOUSEEVENTF_WHEEL) });
            }
            if (deltaX != 0)
            {
                int wheelValX = deltaX * 120;
                SendChecked(new NativeMethods.INPUT[] { MakeMouseInput(0, 0, unchecked((uint)wheelValX), NativeMethods.MOUSEEVENTF_HWHEEL) });
            }

            NativeMethods.POINT pt;
            NativeMethods.GetCursorPos(out pt);

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["x"] = pt.X;
            res["y"] = pt.Y;
            res["deltaY"] = deltaY;
            res["deltaX"] = deltaX;
            return res;
        }

        public static Dictionary<string, object> SendHotkey(string chord, int repeat, int delayMs)
        {
            if (string.IsNullOrWhiteSpace(chord))
            {
                throw new ArgumentException("keys/chord cannot be empty.");
            }
            if (repeat < 1) repeat = 1;
            if (delayMs < 0) delayMs = 30;

            string[] parts = chord.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            List<ushort> vks = new List<ushort>();
            foreach (string part in parts)
            {
                vks.Add(ResolveKey(part));
            }
            if (vks.Count == 0)
            {
                throw new ArgumentException("No keys parsed from chord: " + chord);
            }

            for (int r = 0; r < repeat; r++)
            {
                try
                {
                    for (int i = 0; i < vks.Count; i++)
                    {
                        SendVk(vks[i], false);
                        Thread.Sleep(8);
                    }
                    Thread.Sleep(15);
                }
                finally
                {
                    for (int i = vks.Count - 1; i >= 0; i--)
                    {
                        try { SendVk(vks[i], true); } catch { }
                    }
                }
                if (r < repeat - 1 && delayMs > 0)
                {
                    Thread.Sleep(delayMs);
                }
            }

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["keys"] = chord;
            res["repeat"] = repeat;
            return res;
        }

        public static Dictionary<string, object> TypeText(string text, int? x, int? y, bool clearFirst, bool pressEnter, int delayMs)
        {
            SafetyMonitor.ThrowIfStoppedOrYielded();
            if (text == null) text = "";
            if (delayMs < 0) delayMs = 0;

            if (x.HasValue && y.HasValue)
            {
                Click(x.Value, y.Value, "left", 1, null);
                Thread.Sleep(25);
            }

            if (clearFirst)
            {
                SendHotkey("ctrl+a", 1, 15);
                Thread.Sleep(15);
                SendHotkey("backspace", 1, 15);
                Thread.Sleep(15);
            }

            // Batch regular Unicode characters in 32-char chunks when delayMs == 0 so Triple-ESC/human-yield stops long typing quickly
            List<NativeMethods.INPUT> batch = new List<NativeMethods.INPUT>();
            int i = 0;
            while (i < text.Length)
            {
                SafetyMonitor.ThrowIfStoppedOrYielded();
                char ch = text[i];
                if (ch == '\r' || ch == '\n' || ch == '\t')
                {
                    if (batch.Count > 0)
                    {
                        SendChecked(batch.ToArray());
                        batch.Clear();
                    }
                    if (ch == '\r')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                        SendHotkey("enter", 1, 10);
                    }
                    else if (ch == '\n')
                    {
                        SendHotkey("enter", 1, 10);
                    }
                    else
                    {
                        SendHotkey("tab", 1, 10);
                    }
                }
                else
                {
                    NativeMethods.INPUT down = MakeKeyInput(0, (ushort)ch, NativeMethods.KEYEVENTF_UNICODE);
                    NativeMethods.INPUT up = MakeKeyInput(0, (ushort)ch, NativeMethods.KEYEVENTF_UNICODE | NativeMethods.KEYEVENTF_KEYUP);
                    if (delayMs > 0)
                    {
                        SendChecked(new NativeMethods.INPUT[] { down, up });
                        Thread.Sleep(delayMs);
                    }
                    else
                    {
                        batch.Add(down);
                        batch.Add(up);
                        if (batch.Count >= 64)
                        {
                            SendChecked(batch.ToArray());
                            batch.Clear();
                        }
                    }
                }
                i++;
            }
            if (batch.Count > 0)
            {
                SendChecked(batch.ToArray());
            }

            if (pressEnter)
            {
                Thread.Sleep(15);
                SendHotkey("enter", 1, 10);
            }

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["length"] = text.Length;
            res["clearFirst"] = clearFirst;
            res["pressEnter"] = pressEnter;
            return res;
        }

        private static T RunSta<T>(Func<T> func)
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                return func();
            }

            T result = default(T);
            Exception captured = null;
            Thread t = new Thread(delegate()
            {
                try
                {
                    result = func();
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            if (captured != null)
            {
                throw new InvalidOperationException(captured.Message, captured);
            }
            return result;
        }

        public static Dictionary<string, object> ClipboardAction(string action, string text)
        {
            string act = string.IsNullOrEmpty(action) ? "get" : action.Trim().ToLowerInvariant();
            Dictionary<string, object> res = new Dictionary<string, object>();

            if (act == "get")
            {
                string val = RunSta<string>(delegate()
                {
                    if (Clipboard.ContainsText())
                    {
                        return Clipboard.GetText();
                    }
                    return "";
                });
                res["ok"] = true;
                res["action"] = "get";
                res["text"] = val ?? "";
                res["length"] = (val ?? "").Length;
                return res;
            }

            if (act == "set")
            {
                string toSet = text ?? "";
                RunSta<bool>(delegate()
                {
                    if (toSet.Length == 0)
                    {
                        Clipboard.Clear();
                    }
                    else
                    {
                        Clipboard.SetText(toSet);
                    }
                    return true;
                });
                res["ok"] = true;
                res["action"] = "set";
                res["length"] = toSet.Length;
                return res;
            }

            if (act == "clear")
            {
                RunSta<bool>(delegate()
                {
                    Clipboard.Clear();
                    return true;
                });
                res["ok"] = true;
                res["action"] = "clear";
                return res;
            }

            throw new ArgumentException("Unknown clipboard action: " + action + ". Expected get, set, clear, or copy_from.");
        }

        public static Dictionary<string, object> CopyTextFrom(
            int? x,
            int? y,
            long? hwndVal,
            string windowTitle,
            bool selectAll,
            bool preserveClipboard,
            bool preferUia)
        {
            SafetyMonitor.ThrowIfStoppedOrYielded();
            Stopwatch sw = Stopwatch.StartNew();

            if (hwndVal.HasValue || !string.IsNullOrEmpty(windowTitle))
            {
                WindowInfo wi = WindowManager.FindWindow(hwndVal, windowTitle, null);
                if (wi != null)
                {
                    WindowManager.FocusWindow(new IntPtr(wi.hwnd));
                    Thread.Sleep(40);
                }
            }

            // Fast zero-clipboard path: try UIA TextPattern / ValuePattern at (x, y)
            if (preferUia && selectAll && x.HasValue && y.HasValue)
            {
                try
                {
                    AutomationElement el = AutomationElement.FromPoint(new System.Windows.Point(x.Value, y.Value));
                    if (el != null)
                    {
                        object pat;
                        if (el.TryGetCurrentPattern(TextPattern.Pattern, out pat))
                        {
                            string uiaTxt = ((TextPattern)pat).DocumentRange.GetText(-1);
                            if (!string.IsNullOrEmpty(uiaTxt))
                            {
                                Dictionary<string, object> fastRes = new Dictionary<string, object>();
                                fastRes["ok"] = true;
                                fastRes["action"] = "copy_from";
                                fastRes["method"] = "uia_text_pattern";
                                fastRes["text"] = uiaTxt;
                                fastRes["length"] = uiaTxt.Length;
                                fastRes["elapsedMs"] = sw.ElapsedMilliseconds;
                                return fastRes;
                            }
                        }
                        if (el.TryGetCurrentPattern(ValuePattern.Pattern, out pat))
                        {
                            string valTxt = ((ValuePattern)pat).Current.Value;
                            if (!string.IsNullOrEmpty(valTxt))
                            {
                                Dictionary<string, object> fastRes = new Dictionary<string, object>();
                                fastRes["ok"] = true;
                                fastRes["action"] = "copy_from";
                                fastRes["method"] = "uia_value_pattern";
                                fastRes["text"] = valTxt;
                                fastRes["length"] = valTxt.Length;
                                fastRes["elapsedMs"] = sw.ElapsedMilliseconds;
                                return fastRes;
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            // Universal human-style path: preserve clipboard (text, image, or file list!) -> click -> Ctrl+A -> Ctrl+C -> read -> restore
            string savedClip = null;
            bool hadSavedText = false;
            System.Drawing.Image savedImage = null;
            System.Collections.Specialized.StringCollection savedFiles = null;
            if (preserveClipboard)
            {
                try
                {
                    RunSta<bool>(delegate()
                    {
                        if (Clipboard.ContainsText())
                        {
                            hadSavedText = true;
                            savedClip = Clipboard.GetText();
                        }
                        else if (Clipboard.ContainsImage())
                        {
                            System.Drawing.Image img = Clipboard.GetImage();
                            if (img != null) savedImage = (System.Drawing.Image)img.Clone();
                        }
                        else if (Clipboard.ContainsFileDropList())
                        {
                            savedFiles = Clipboard.GetFileDropList();
                        }
                        return true;
                    });
                }
                catch
                {
                }
            }

            try
            {
                RunSta<bool>(delegate()
                {
                    try { Clipboard.Clear(); } catch { }
                    return true;
                });

                if (x.HasValue && y.HasValue)
                {
                    IntPtr prevFg = NativeMethods.GetForegroundWindow();
                    Click(x.Value, y.Value, "left", 1, null);
                    // Give slow MFC/ActiveX/RDP windows up to 120ms to take focus before Ctrl+A / Ctrl+C
                    for (int w = 0; w < 5; w++)
                    {
                        Thread.Sleep(25);
                        IntPtr curFg = NativeMethods.GetForegroundWindow();
                        if (curFg != IntPtr.Zero && curFg != prevFg) break;
                    }
                }

                if (selectAll)
                {
                    SendHotkey("ctrl+a", 1, 15);
                    Thread.Sleep(35);
                }

                SendHotkey("ctrl+c", 1, 15);

                string copied = "";
                Stopwatch waitSw = Stopwatch.StartNew();
                while (waitSw.ElapsedMilliseconds < 450)
                {
                    SafetyMonitor.ThrowIfStoppedOrYielded();
                    Thread.Sleep(25);
                    string cur = RunSta<string>(delegate()
                    {
                        try
                        {
                            return Clipboard.ContainsText() ? (Clipboard.GetText() ?? "") : "";
                        }
                        catch
                        {
                            return "";
                        }
                    });
                    if (!string.IsNullOrEmpty(cur))
                    {
                        copied = cur;
                        break;
                    }
                }

                Dictionary<string, object> res = new Dictionary<string, object>();
                res["ok"] = !string.IsNullOrEmpty(copied);
                res["action"] = "copy_from";
                res["method"] = selectAll ? "ctrl_a_c" : "ctrl_c";
                res["text"] = copied;
                res["length"] = copied.Length;
                res["elapsedMs"] = sw.ElapsedMilliseconds;
                if (string.IsNullOrEmpty(copied))
                {
                    res["hint"] = "Clipboard remained empty (control may not support Ctrl+A/Ctrl+C; fall back to desktop_ocr).";
                }
                return res;
            }
            finally
            {
                if (preserveClipboard)
                {
                    try
                    {
                        if (hadSavedText && savedClip != null)
                        {
                            RunSta<bool>(delegate()
                            {
                                try { Clipboard.SetText(savedClip); } catch { }
                                return true;
                            });
                        }
                        else if (savedImage != null)
                        {
                            RunSta<bool>(delegate()
                            {
                                try { Clipboard.SetImage(savedImage); } catch { }
                                return true;
                            });
                        }
                        else if (savedFiles != null && savedFiles.Count > 0)
                        {
                            RunSta<bool>(delegate()
                            {
                                try { Clipboard.SetFileDropList(savedFiles); } catch { }
                                return true;
                            });
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (savedImage != null)
                        {
                            try { savedImage.Dispose(); } catch { }
                        }
                    }
                }
            }
        }

        public static Dictionary<string, object> Wait(int ms, string windowTitle, int timeoutMs)
        {
            return WaitSmart(ms, windowTitle, null, null, null, null, false, false, 400, 150, timeoutMs);
        }

        public static Dictionary<string, object> WaitSmart(
            int ms,
            string windowTitle,
            string processName,
            long? hwndVal,
            string waitForText,
            string waitForElement,
            bool waitForChange,
            bool waitUntilStable,
            int stableMs,
            int pollMs,
            int timeoutMs)
        {
            Dictionary<string, object> res = new Dictionary<string, object>();
            if (timeoutMs <= 0) timeoutMs = 10000;
            if (pollMs < 50) pollMs = 150;
            if (stableMs < 100) stableMs = 400;

            bool hasWindowWait = !string.IsNullOrEmpty(windowTitle) || !string.IsNullOrEmpty(processName);
            bool hasTextWait = !string.IsNullOrEmpty(waitForText);
            bool hasElemWait = !string.IsNullOrEmpty(waitForElement);

            if (hasWindowWait && !hasTextWait && !hasElemWait && !waitForChange && !waitUntilStable)
            {
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < timeoutMs)
                {
                    SafetyMonitor.ThrowIfStoppedOrYielded();
                    WindowInfo w = WindowManager.FindWindow(hwndVal, windowTitle, processName);
                    if (w != null)
                    {
                        res["ok"] = true;
                        res["found"] = true;
                        res["elapsedMs"] = sw.ElapsedMilliseconds;
                        res["window"] = w.ToDict();
                        return res;
                    }
                    Thread.Sleep(Math.Min(pollMs, 150));
                }
                res["ok"] = false;
                res["found"] = false;
                res["elapsedMs"] = sw.ElapsedMilliseconds;
                res["error"] = "Timed out waiting for window matching '" + (windowTitle ?? processName) + "'.";
                return res;
            }

            if (hasTextWait)
            {
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < timeoutMs)
                {
                    SafetyMonitor.ThrowIfStoppedOrYielded();
                    try
                    {
                        WindowInfo resolvedWin;
                        string lang;
                        long ocrMs;
                        List<OcrMatch> matches = OcrHelper.Scan(
                            null, null, null, null, null,
                            hwndVal, windowTitle,
                            waitForText, false, 20,
                            out resolvedWin, out lang, out ocrMs);
                        if (matches.Count > 0)
                        {
                            res["ok"] = true;
                            res["found"] = true;
                            res["waitForText"] = waitForText;
                            res["elapsedMs"] = sw.ElapsedMilliseconds;
                            res["match"] = matches[0].ToDict();
                            res["totalMatches"] = matches.Count;
                            return res;
                        }
                    }
                    catch
                    {
                    }
                    Thread.Sleep(Math.Max(pollMs, 200));
                }
                res["ok"] = false;
                res["found"] = false;
                res["waitForText"] = waitForText;
                res["elapsedMs"] = sw.ElapsedMilliseconds;
                res["error"] = "Timed out waiting for OCR text '" + waitForText + "'.";
                return res;
            }

            if (hasElemWait)
            {
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < timeoutMs)
                {
                    SafetyMonitor.ThrowIfStoppedOrYielded();
                    try
                    {
                        IntPtr? targetHwnd = null;
                        if (hwndVal.HasValue || !string.IsNullOrEmpty(windowTitle) || !string.IsNullOrEmpty(processName))
                        {
                            WindowInfo wi = WindowManager.FindWindow(hwndVal, windowTitle, processName);
                            if (wi != null) targetHwnd = new IntPtr(wi.hwnd);
                            else { Thread.Sleep(pollMs); continue; }
                        }
                        bool timedOut;
                        WindowInfo resolved;
                        long uiaMs;
                        List<UiElementInfo> els = UiAutomationHelper.Inspect(
                            targetHwnd, waitForElement, true, 8, 10, 1000,
                            out timedOut, out resolved, out uiaMs);
                        if (els.Count > 0)
                        {
                            res["ok"] = true;
                            res["found"] = true;
                            res["waitForElement"] = waitForElement;
                            res["elapsedMs"] = sw.ElapsedMilliseconds;
                            res["element"] = els[0].ToDict();
                            res["count"] = els.Count;
                            return res;
                        }
                    }
                    catch
                    {
                    }
                    Thread.Sleep(pollMs);
                }
                res["ok"] = false;
                res["found"] = false;
                res["waitForElement"] = waitForElement;
                res["elapsedMs"] = sw.ElapsedMilliseconds;
                res["error"] = "Timed out waiting for UI element '" + waitForElement + "'.";
                return res;
            }

            if (waitForChange || waitUntilStable)
            {
                int capX = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
                int capY = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
                int capW = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
                int capH = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
                if (hwndVal.HasValue || !string.IsNullOrEmpty(windowTitle) || !string.IsNullOrEmpty(processName))
                {
                    WindowInfo wi = WindowManager.FindWindow(hwndVal, windowTitle, processName);
                    if (wi != null && wi.width > 0 && wi.height > 0)
                    {
                        capX = wi.x; capY = wi.y; capW = wi.width; capH = wi.height;
                    }
                }

                Stopwatch sw = Stopwatch.StartNew();
                byte[] baseline = ScreenCapture.CaptureLumaSample(capX, capY, capW, capH);
                byte[] prev = baseline;
                bool changed = !waitForChange;
                long lastChangeMs = 0;

                while (sw.ElapsedMilliseconds < timeoutMs)
                {
                    SafetyMonitor.ThrowIfStoppedOrYielded();
                    Thread.Sleep(pollMs);
                    SafetyMonitor.ThrowIfStoppedOrYielded();
                    byte[] cur = ScreenCapture.CaptureLumaSample(capX, capY, capW, capH);
                    double diffFromPrev = ScreenCapture.ComputeMeanAbsDiff(prev, cur);
                    double diffFromBase = ScreenCapture.ComputeMeanAbsDiff(baseline, cur);
                    prev = cur;

                    if (!changed && diffFromBase >= 2.0)
                    {
                        changed = true;
                        lastChangeMs = sw.ElapsedMilliseconds;
                        if (!waitUntilStable)
                        {
                            res["ok"] = true;
                            res["changed"] = true;
                            res["diff"] = Math.Round(diffFromBase, 2);
                            res["elapsedMs"] = sw.ElapsedMilliseconds;
                            return res;
                        }
                    }
                    else if (changed)
                    {
                        if (diffFromPrev >= 1.2)
                        {
                            lastChangeMs = sw.ElapsedMilliseconds;
                        }
                        else if (sw.ElapsedMilliseconds - lastChangeMs >= stableMs)
                        {
                            res["ok"] = true;
                            res["changed"] = (diffFromBase >= 2.0);
                            res["stable"] = true;
                            res["elapsedMs"] = sw.ElapsedMilliseconds;
                            return res;
                        }
                    }
                }

                res["ok"] = true;
                res["timedOut"] = true;
                res["changed"] = changed;
                res["stable"] = false;
                res["elapsedMs"] = sw.ElapsedMilliseconds;
                return res;
            }

            if (ms < 0) ms = 0;
            if (ms > 60000) ms = 60000;
            Stopwatch sleepSw = Stopwatch.StartNew();
            while (sleepSw.ElapsedMilliseconds < ms)
            {
                SafetyMonitor.ThrowIfStoppedOrYielded();
                int remain = (int)(ms - sleepSw.ElapsedMilliseconds);
                Thread.Sleep(Math.Min(50, Math.Max(1, remain)));
            }
            res["ok"] = true;
            res["sleptMs"] = ms;
            return res;
        }
    }
}
