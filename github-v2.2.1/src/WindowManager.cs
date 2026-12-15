using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace ComputerUse
{
    internal class WindowInfo
    {
        public long hwnd;
        public string hwndHex;
        public string title;
        public string processName;
        public int pid;
        public int x;
        public int y;
        public int width;
        public int height;
        public bool isActive;
        public bool isMinimized;
        public bool isMaximized;

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["hwnd"] = hwnd;
            d["hwndHex"] = hwndHex;
            d["title"] = title;
            d["processName"] = processName;
            d["pid"] = pid;
            d["x"] = x;
            d["y"] = y;
            d["width"] = width;
            d["height"] = height;
            d["isActive"] = isActive;
            d["isMinimized"] = isMinimized;
            d["isMaximized"] = isMaximized;
            return d;
        }
    }

    internal static class WindowManager
    {
        public static WindowInfo GetWindowInfo(IntPtr hwnd, IntPtr fgHwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
            {
                return null;
            }

            int len = NativeMethods.GetWindowTextLength(hwnd);
            StringBuilder sb = new StringBuilder(len + 2);
            if (len > 0)
            {
                NativeMethods.GetWindowText(hwnd, sb, sb.Capacity);
            }

            uint pidRaw = 0;
            NativeMethods.GetWindowThreadProcessId(hwnd, out pidRaw);
            int pid = (int)pidRaw;
            string procName = "";
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    procName = p.ProcessName;
                }
            }
            catch
            {
            }

            NativeMethods.RECT rect = NativeMethods.GetAccurateWindowRect(hwnd);
            WindowInfo info = new WindowInfo();
            info.hwnd = hwnd.ToInt64();
            info.hwndHex = string.Format("0x{0:X}", info.hwnd);
            info.title = sb.ToString();
            info.processName = procName;
            info.pid = pid;
            info.x = rect.Left;
            info.y = rect.Top;
            info.width = rect.Right - rect.Left;
            info.height = rect.Bottom - rect.Top;
            info.isActive = (hwnd == fgHwnd);
            info.isMinimized = NativeMethods.IsIconic(hwnd);
            info.isMaximized = NativeMethods.IsZoomed(hwnd);
            return info;
        }

        public static List<WindowInfo> ListWindows(bool includeUntitled)
        {
            List<WindowInfo> results = new List<WindowInfo>();
            IntPtr fg = NativeMethods.GetForegroundWindow();

            NativeMethods.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!NativeMethods.IsWindowVisible(hwnd))
                {
                    return true;
                }
                if (NativeMethods.IsWindowCloaked(hwnd))
                {
                    return true;
                }

                WindowInfo info = GetWindowInfo(hwnd, fg);
                if (info == null)
                {
                    return true;
                }
                if (!includeUntitled && string.IsNullOrWhiteSpace(info.title))
                {
                    return true;
                }
                if (!info.isMinimized && (info.width <= 0 || info.height <= 0))
                {
                    return true;
                }

                results.Add(info);
                return true;
            }, IntPtr.Zero);

            return results;
        }

        public static WindowInfo FindWindow(long? hwndVal, string titleSubstring, string processName)
        {
            if (hwndVal.HasValue && hwndVal.Value != 0)
            {
                IntPtr ptr = new IntPtr(hwndVal.Value);
                if (NativeMethods.IsWindow(ptr))
                {
                    return GetWindowInfo(ptr, NativeMethods.GetForegroundWindow());
                }
                return null;
            }

            List<WindowInfo> all = ListWindows(false);
            WindowInfo fallbackMinimized = null;

            foreach (WindowInfo w in all)
            {
                bool titleOk = string.IsNullOrEmpty(titleSubstring) ||
                    (w.title != null && w.title.IndexOf(titleSubstring, StringComparison.OrdinalIgnoreCase) >= 0);
                bool procOk = string.IsNullOrEmpty(processName) ||
                    (w.processName != null && w.processName.IndexOf(processName, StringComparison.OrdinalIgnoreCase) >= 0);

                if (titleOk && procOk)
                {
                    if (!w.isMinimized)
                    {
                        return w;
                    }
                    if (fallbackMinimized == null)
                    {
                        fallbackMinimized = w;
                    }
                }
            }

            return fallbackMinimized;
        }

        public static bool FocusWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
            {
                return false;
            }

            if (NativeMethods.IsIconic(hwnd))
            {
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
                System.Threading.Thread.Sleep(40);
            }

            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == hwnd)
            {
                return true;
            }

            uint fgPid = 0;
            uint targetPid = 0;
            uint fgThread = (fg != IntPtr.Zero) ? NativeMethods.GetWindowThreadProcessId(fg, out fgPid) : 0;
            uint targetThread = NativeMethods.GetWindowThreadProcessId(hwnd, out targetPid);
            uint curThread = NativeMethods.GetCurrentThreadId();
            bool attachedFg = false;
            bool attachedTarget = false;

            try
            {
                NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
                if (fgThread != 0 && fgThread != curThread)
                {
                    attachedFg = NativeMethods.AttachThreadInput(curThread, fgThread, true);
                }
                if (targetThread != 0 && targetThread != curThread && targetThread != fgThread)
                {
                    attachedTarget = NativeMethods.AttachThreadInput(curThread, targetThread, true);
                }
                NativeMethods.BringWindowToTop(hwnd);
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
                NativeMethods.SetForegroundWindow(hwnd);
                NativeMethods.SetActiveWindow(hwnd);
            }
            finally
            {
                if (attachedTarget)
                {
                    NativeMethods.AttachThreadInput(curThread, targetThread, false);
                }
                if (attachedFg)
                {
                    NativeMethods.AttachThreadInput(curThread, fgThread, false);
                }
            }

            if (NativeMethods.GetForegroundWindow() == hwnd)
            {
                return true;
            }

            // Fallback when Windows foreground lock blocks SetForegroundWindow from a background MCP process:
            // SwitchToThisWindow + harmless Alt key release unlocks foreground activation reliably.
            try
            {
                NativeMethods.SwitchToThisWindow(hwnd, true);
                System.Threading.Thread.Sleep(30);
                if (NativeMethods.GetForegroundWindow() != hwnd)
                {
                    NativeMethods.INPUT altDown = new NativeMethods.INPUT();
                    altDown.type = NativeMethods.INPUT_KEYBOARD;
                    altDown.U.ki.wVk = 0x12; // VK_MENU
                    NativeMethods.INPUT altUp = new NativeMethods.INPUT();
                    altUp.type = NativeMethods.INPUT_KEYBOARD;
                    altUp.U.ki.wVk = 0x12;
                    altUp.U.ki.dwFlags = NativeMethods.KEYEVENTF_KEYUP;
                    NativeMethods.SendInput(2, new NativeMethods.INPUT[] { altDown, altUp }, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
                    NativeMethods.SetForegroundWindow(hwnd);
                    NativeMethods.BringWindowToTop(hwnd);
                }
            }
            catch
            {
            }

            for (int i = 0; i < 6; i++)
            {
                if (NativeMethods.GetForegroundWindow() == hwnd)
                {
                    return true;
                }
                System.Threading.Thread.Sleep(25);
            }
            return NativeMethods.GetForegroundWindow() == hwnd;
        }

        public static Dictionary<string, object> ManageWindow(
            string action,
            long? hwndVal,
            string titleSubstring,
            string processName,
            int? x,
            int? y,
            int? width,
            int? height,
            string program,
            string programArgs,
            string workingDir,
            bool includeUntitled)
        {
            string act = string.IsNullOrEmpty(action) ? "list" : action.Trim().ToLowerInvariant();
            Dictionary<string, object> res = new Dictionary<string, object>();

            if (act == "list")
            {
                List<WindowInfo> list = ListWindows(includeUntitled);
                List<object> items = new List<object>();
                foreach (WindowInfo w in list)
                {
                    items.Add(w.ToDict());
                }
                res["ok"] = true;
                res["action"] = "list";
                res["count"] = items.Count;
                res["windows"] = items;
                return res;
            }

            if (act == "launch")
            {
                if (string.IsNullOrEmpty(program))
                {
                    throw new ArgumentException("launch requires 'program'.");
                }
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = program;
                if (!string.IsNullOrEmpty(programArgs))
                {
                    psi.Arguments = programArgs;
                }
                if (!string.IsNullOrEmpty(workingDir))
                {
                    psi.WorkingDirectory = workingDir;
                }
                psi.UseShellExecute = true;
                Process proc = Process.Start(psi);
                res["ok"] = true;
                res["action"] = "launch";
                res["program"] = program;
                res["pid"] = proc != null ? (object)proc.Id : null;
                return res;
            }

            WindowInfo target = FindWindow(hwndVal, titleSubstring, processName);
            if (target == null)
            {
                throw new InvalidOperationException("Target window not found.");
            }

            IntPtr hwnd = new IntPtr(target.hwnd);
            res["action"] = act;
            res["target"] = target.ToDict();

            if (act == "focus" || act == "activate")
            {
                bool focused = FocusWindow(hwnd);
                res["ok"] = true;
                res["isForeground"] = focused;
                res["window"] = GetWindowInfo(hwnd, NativeMethods.GetForegroundWindow()).ToDict();
                return res;
            }
            if (act == "minimize")
            {
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_MINIMIZE);
                res["ok"] = true;
                res["window"] = GetWindowInfo(hwnd, NativeMethods.GetForegroundWindow()).ToDict();
                return res;
            }
            if (act == "maximize")
            {
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOWMAXIMIZED);
                res["ok"] = true;
                res["window"] = GetWindowInfo(hwnd, NativeMethods.GetForegroundWindow()).ToDict();
                return res;
            }
            if (act == "restore")
            {
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
                res["ok"] = true;
                res["window"] = GetWindowInfo(hwnd, NativeMethods.GetForegroundWindow()).ToDict();
                return res;
            }
            if (act == "move_resize" || act == "move" || act == "resize")
            {
                if (NativeMethods.IsIconic(hwnd) || NativeMethods.IsZoomed(hwnd))
                {
                    NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
                }
                int nx = x.HasValue ? x.Value : target.x;
                int ny = y.HasValue ? y.Value : target.y;
                int nw = width.HasValue ? width.Value : target.width;
                int nh = height.HasValue ? height.Value : target.height;
                if (nw <= 0 || nh <= 0)
                {
                    throw new ArgumentException("width and height must be positive.");
                }
                bool moved = NativeMethods.MoveWindow(hwnd, nx, ny, nw, nh, true);
                if (!moved)
                {
                    throw new InvalidOperationException("MoveWindow failed (error " + Marshal.GetLastWin32Error() + ").");
                }
                res["ok"] = true;
                res["window"] = GetWindowInfo(hwnd, NativeMethods.GetForegroundWindow()).ToDict();
                return res;
            }
            if (act == "close")
            {
                NativeMethods.PostMessage(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                res["ok"] = true;
                return res;
            }

            throw new ArgumentException("Unknown window action: " + action);
        }
    }
}
