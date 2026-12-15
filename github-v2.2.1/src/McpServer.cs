using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ComputerUse
{
    internal static class DesktopInfo
    {
        public static Dictionary<string, object> GetInfo()
        {
            int vx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            int vy = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
            int vw = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            int vh = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

            List<object> monitors = new List<object>();
            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                Screen s = screens[i];
                Dictionary<string, object> md = new Dictionary<string, object>();
                md["index"] = i;
                md["deviceName"] = s.DeviceName;
                md["primary"] = s.Primary;
                md["x"] = s.Bounds.X;
                md["y"] = s.Bounds.Y;
                md["width"] = s.Bounds.Width;
                md["height"] = s.Bounds.Height;
                md["workAreaX"] = s.WorkingArea.X;
                md["workAreaY"] = s.WorkingArea.Y;
                md["workAreaWidth"] = s.WorkingArea.Width;
                md["workAreaHeight"] = s.WorkingArea.Height;
                monitors.Add(md);
            }

            NativeMethods.POINT pt;
            NativeMethods.GetCursorPos(out pt);

            IntPtr fg = NativeMethods.GetForegroundWindow();
            WindowInfo fgInfo = (fg != IntPtr.Zero) ? WindowManager.GetWindowInfo(fg, fg) : null;

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["version"] = "2.2.1";
            res["dpiAware"] = NativeMethods.DpiAwarenessMethod != "none";
            res["dpiAwarenessMethod"] = NativeMethods.DpiAwarenessMethod;
            res["inputStructSize"] = Marshal.SizeOf(typeof(NativeMethods.INPUT));
            res["ocrLanguages"] = OcrHelper.GetInstalledLanguages();
            res["virtualScreen"] = new Dictionary<string, object>
            {
                { "x", vx },
                { "y", vy },
                { "width", vw },
                { "height", vh }
            };
            res["monitors"] = monitors;
            res["cursor"] = new Dictionary<string, object>
            {
                { "x", pt.X },
                { "y", pt.Y }
            };
            res["foregroundWindow"] = fgInfo != null ? (object)fgInfo.ToDict() : null;
            return res;
        }
    }

    internal static class McpServer
    {
        private const string ServerName = "computer-use-desktop";
        private const string ServerVersion = "2.2.1";
        private const string ProtocolVersion = "2024-11-05";

        private static Dictionary<string, object> Prop(string type, string description)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["type"] = type;
            p["description"] = description;
            return p;
        }

        private static Dictionary<string, object> MakeTool(
            string name,
            string description,
            Dictionary<string, object> properties,
            string[] required)
        {
            Dictionary<string, object> schema = new Dictionary<string, object>();
            schema["type"] = "object";
            schema["properties"] = properties ?? new Dictionary<string, object>();
            if (required != null && required.Length > 0)
            {
                schema["required"] = required;
            }
            schema["additionalProperties"] = false;

            Dictionary<string, object> tool = new Dictionary<string, object>();
            tool["name"] = name;
            tool["description"] = description;
            tool["inputSchema"] = schema;
            return tool;
        }

        private static List<object> BuildToolsList()
        {
            List<object> tools = new List<object>();

            tools.Add(MakeTool(
                "desktop_info",
                "Get physical screen dimensions, monitor layouts, DPI awareness status, current cursor coordinates, and active foreground window metadata.",
                new Dictionary<string, object>(),
                null));

            tools.Add(MakeTool(
                "desktop_screenshot",
                "Capture a fast DPI-aware screenshot (defaults to crisp JPEG q=75, maxWidth=1600 — native 1:1 on <=1600px displays). Supports 4-edge + interior coordinate grid, Set-of-Mark overlays, optional OCR text table, and returnImage=false when only saving to savePath.",
                new Dictionary<string, object>
                {
                    { "monitorIndex", Prop("integer", "Optional 0-based monitor index to capture.") },
                    { "x", Prop("integer", "Optional region left X in physical screen pixels.") },
                    { "y", Prop("integer", "Optional region top Y in physical screen pixels.") },
                    { "width", Prop("integer", "Optional region width in physical pixels.") },
                    { "height", Prop("integer", "Optional region height in physical pixels.") },
                    { "hwnd", Prop("integer", "Optional window handle (HWND) to capture.") },
                    { "windowTitle", Prop("string", "Optional window title substring to capture.") },
                    { "som", Prop("boolean", "If true, inspect interactive UI Automation elements and draw numbered Set-of-Mark boxes.") },
                    { "somMaxElements", Prop("integer", "Maximum SoM elements to annotate (default 80).") },
                    { "grid", Prop("boolean", "If true, draw a 4-edge + interior coordinate grid labeled in physical screen pixels.") },
                    { "gridStep", Prop("integer", "Grid spacing in physical pixels (default 100).") },
                    { "showCursor", Prop("boolean", "If true (default), draw a crosshair at the current cursor position.") },
                    { "maxWidth", Prop("integer", "Max output image width in pixels (default 1600; set 0 for native). Grid and SoM coordinates stay in physical pixels.") },
                    { "format", Prop("string", "Image format: 'jpeg' (default, fast) or 'png' (lossless).") },
                    { "quality", Prop("integer", "JPEG quality 10-100 (default 75).") },
                    { "compact", Prop("boolean", "If true (default), return a compact text table for SoM/OCR elements instead of verbose JSON.") },
                    { "ocr", Prop("boolean", "If true, also run fast Windows OCR and append exact text coordinates.") },
                    { "returnImage", Prop("boolean", "If true (default), return image bytes. Set false with savePath to save without base64 transfer overhead.") },
                    { "savePath", Prop("string", "Optional file path to also save the screenshot on disk.") }
                },
                null));

            tools.Add(MakeTool(
                "desktop_ocr",
                "Fast in-memory native Windows OCR (~100-200ms). Returns exact physical pixel coordinates (cx, cy) and bounding boxes for visible text on screen or inside a window/region — pure text output with zero image offload! Ideal for IE mode, Electron, web apps, MFC tables, and custom medical viewers where UIA misses controls.",
                new Dictionary<string, object>
                {
                    { "monitorIndex", Prop("integer", "Optional 0-based monitor index to scan.") },
                    { "x", Prop("integer", "Optional region left X in physical screen pixels.") },
                    { "y", Prop("integer", "Optional region top Y in physical screen pixels.") },
                    { "width", Prop("integer", "Optional region width in physical pixels.") },
                    { "height", Prop("integer", "Optional region height in physical pixels.") },
                    { "hwnd", Prop("integer", "Optional target window HWND.") },
                    { "windowTitle", Prop("string", "Optional target window title substring.") },
                    { "query", Prop("string", "Optional case-insensitive phrase/word filter; returns exact tight bounding boxes of matches.") },
                    { "wordLevel", Prop("boolean", "If true (and query is omitted), return individual words instead of compact lines (default false).") },
                    { "maxResults", Prop("integer", "Maximum matches to return (default 150).") },
                    { "scale", Prop("number", "Bicubic upscale factor before OCR (default 1.0; use 2.0 for tiny 8-10pt PACS/table fonts, or 0 for auto 2x on small regions).") },
                    { "lang", Prop("string", "Optional OCR language tag (e.g. 'en-US' or 'th'; see desktop_info.ocrLanguages).") },
                    { "compact", Prop("boolean", "If true (default), return a compact one-line-per-match table instead of verbose JSON.") }
                },
                null));

            tools.Add(MakeTool(
                "desktop_click_text",
                "Find visible text on screen via fast native Windows OCR and click it (or click at a pixel offset from it, e.g. offsetX=110 to click an adjacent text box) in 1 step.",
                new Dictionary<string, object>
                {
                    { "text", Prop("string", "Case-insensitive text or phrase to locate and click.") },
                    { "hwnd", Prop("integer", "Optional target window HWND.") },
                    { "windowTitle", Prop("string", "Optional target window title substring.") },
                    { "x", Prop("integer", "Optional search region left X in physical pixels.") },
                    { "y", Prop("integer", "Optional search region top Y in physical pixels.") },
                    { "width", Prop("integer", "Optional search region width in physical pixels.") },
                    { "height", Prop("integer", "Optional search region height in physical pixels.") },
                    { "occurrence", Prop("integer", "1-based match index sorted top-to-bottom (default 1; negative counts from bottom, e.g. -1).") },
                    { "offsetX", Prop("integer", "Horizontal pixel offset from matched text center (default 0).") },
                    { "offsetY", Prop("integer", "Vertical pixel offset from matched text center (default 0).") },
                    { "button", Prop("string", "Mouse button: 'left' (default), 'right', or 'middle'.") },
                    { "clicks", Prop("integer", "Click count: 1 (default) or 2 (double-click).") },
                    { "ensureFocus", Prop("boolean", "If true (default) and hwnd/windowTitle is set, focus the window before scanning/clicking.") },
                    { "scale", Prop("number", "Optional OCR upscale factor (e.g. 2.0 for tiny 8-10pt fonts).") },
                    { "lang", Prop("string", "Optional OCR language tag (e.g. 'en-US' or 'th').") }
                },
                new string[] { "text" }));

            tools.Add(MakeTool(
                "desktop_ui_tree",
                "Fast CacheRequest-backed Windows UI Automation tree inspection for the foreground or target window. Prefer calling this with a query before taking a screenshot on native Windows/Qt/WPF apps.",
                new Dictionary<string, object>
                {
                    { "hwnd", Prop("integer", "Optional target window handle (HWND). Defaults to foreground window.") },
                    { "windowTitle", Prop("string", "Optional target window title substring.") },
                    { "query", Prop("string", "Optional case-insensitive filter matching name, automationId, or controlType.") },
                    { "interactiveOnly", Prop("boolean", "If true (default), filter to interactive controls and skip container noise.") },
                    { "maxDepth", Prop("integer", "Maximum UIA tree depth (default 8).") },
                    { "maxElements", Prop("integer", "Maximum elements to return (default 100).") },
                    { "timeoutMs", Prop("integer", "Traversal timeout in milliseconds (default 2000).") },
                    { "compact", Prop("boolean", "If true (default), return a compact one-line-per-element table instead of verbose JSON.") }
                },
                null));

            tools.Add(MakeTool(
                "desktop_click",
                "Click at physical screen coordinates (or at current cursor position) with optional button, click count, and modifier keys.",
                new Dictionary<string, object>
                {
                    { "x", Prop("integer", "Target X coordinate in physical screen pixels.") },
                    { "y", Prop("integer", "Target Y coordinate in physical screen pixels.") },
                    { "button", Prop("string", "Mouse button: 'left' (default), 'right', or 'middle'.") },
                    { "clicks", Prop("integer", "Number of clicks: 1 (default), 2 (double-click), or 3.") },
                    { "modifiers", new Dictionary<string, object> {
                        { "type", "array" },
                        { "items", new Dictionary<string, object> { { "type", "string" } } },
                        { "description", "Optional modifier keys held during click, e.g. ['ctrl'] or ['shift']." }
                    } }
                },
                null));

            tools.Add(MakeTool(
                "desktop_click_element",
                "Click or semantically invoke a UI element by SoM/UI-tree elementId OR by matching name/automationId/controlType.",
                new Dictionary<string, object>
                {
                    { "elementId", Prop("integer", "1-based element ID from the latest desktop_screenshot(som=true) or desktop_ui_tree.") },
                    { "name", Prop("string", "Case-insensitive element Name substring to search for.") },
                    { "automationId", Prop("string", "Exact UI AutomationId to match.") },
                    { "controlType", Prop("string", "ControlType name such as Button, Edit, MenuItem, TabItem, CheckBox.") },
                    { "hwnd", Prop("integer", "Optional target window HWND.") },
                    { "windowTitle", Prop("string", "Optional target window title substring.") },
                    { "preferInvoke", Prop("boolean", "If true, try UIA Invoke/Toggle/Select pattern first before falling back to mouse click.") },
                    { "button", Prop("string", "Mouse button if clicking: 'left' (default), 'right', or 'middle'.") },
                    { "clicks", Prop("integer", "Click count (default 1).") }
                },
                null));

            tools.Add(MakeTool(
                "desktop_move_drag",
                "Move the mouse cursor to (x, y) or drag smoothly from (fromX, fromY) to (toX, toY).",
                new Dictionary<string, object>
                {
                    { "x", Prop("integer", "Destination X for move (used when fromX/fromY are omitted).") },
                    { "y", Prop("integer", "Destination Y for move (used when fromX/fromY are omitted).") },
                    { "fromX", Prop("integer", "Drag start X in physical pixels.") },
                    { "fromY", Prop("integer", "Drag start Y in physical pixels.") },
                    { "toX", Prop("integer", "Drag end X in physical pixels.") },
                    { "toY", Prop("integer", "Drag end Y in physical pixels.") },
                    { "button", Prop("string", "Mouse button held during drag: 'left' (default), 'right', or 'middle'.") },
                    { "steps", Prop("integer", "Interpolation steps for drag (default 15).") },
                    { "durationMs", Prop("integer", "Total drag duration in milliseconds (default 250).") }
                },
                null));

            tools.Add(MakeTool(
                "desktop_scroll",
                "Scroll vertically and/or horizontally at optional physical coordinates (x, y). Positive deltaY scrolls up; negative deltaY scrolls down.",
                new Dictionary<string, object>
                {
                    { "x", Prop("integer", "Optional X coordinate to move cursor to before scrolling.") },
                    { "y", Prop("integer", "Optional Y coordinate to move cursor to before scrolling.") },
                    { "deltaY", Prop("integer", "Vertical wheel notches (e.g. -3 scrolls down 3 notches, 3 scrolls up).") },
                    { "deltaX", Prop("integer", "Horizontal wheel notches (positive right, negative left).") }
                },
                null));

            tools.Add(MakeTool(
                "desktop_type",
                "Type Unicode text into the focused control (or optionally click (x, y) first). Supports clearFirst (Ctrl+A + Backspace), pressEnter, and sensitive (redacts text in Flight Recorder logs).",
                new Dictionary<string, object>
                {
                    { "text", Prop("string", "Text to type (supports Unicode, newlines, tabs).") },
                    { "x", Prop("integer", "Optional X coordinate to click before typing.") },
                    { "y", Prop("integer", "Optional Y coordinate to click before typing.") },
                    { "clearFirst", Prop("boolean", "If true, sends Ctrl+A then Backspace before typing.") },
                    { "pressEnter", Prop("boolean", "If true, presses Enter after typing.") },
                    { "delayMs", Prop("integer", "Delay in milliseconds between characters (default 0).") },
                    { "sensitive", Prop("boolean", "If true, masks text as '***' in Flight Recorder audit logs (use for passwords/PINs).") }
                },
                new string[] { "text" }));

            tools.Add(MakeTool(
                "desktop_hotkey",
                "Send a keyboard shortcut or key press such as 'ctrl+c', 'alt+tab', 'ctrl+shift+esc', 'win+r', 'enter', or 'f5'.",
                new Dictionary<string, object>
                {
                    { "keys", Prop("string", "Plus-separated key chord, e.g. 'ctrl+s', 'alt+f4', 'enter', 'esc'.") },
                    { "repeat", Prop("integer", "Number of times to repeat the key press (default 1).") },
                    { "delayMs", Prop("integer", "Delay in milliseconds between repeats (default 30).") }
                },
                new string[] { "keys" }));

            tools.Add(MakeTool(
                "desktop_windows",
                "List or control Windows desktop windows and launch applications. Actions: list, focus, minimize, maximize, restore, move_resize, close, launch.",
                new Dictionary<string, object>
                {
                    { "action", Prop("string", "Action: list, focus, minimize, maximize, restore, move_resize, close, or launch.") },
                    { "hwnd", Prop("integer", "Target window handle (HWND).") },
                    { "title", Prop("string", "Case-insensitive window title substring.") },
                    { "processName", Prop("string", "Case-insensitive process name substring.") },
                    { "x", Prop("integer", "New X position for move_resize.") },
                    { "y", Prop("integer", "New Y position for move_resize.") },
                    { "width", Prop("integer", "New width for move_resize.") },
                    { "height", Prop("integer", "New height for move_resize.") },
                    { "program", Prop("string", "Executable or file/URL to launch for action='launch'.") },
                    { "args", Prop("string", "Command-line arguments for action='launch'.") },
                    { "workingDir", Prop("string", "Working directory for action='launch'.") },
                    { "includeUntitled", Prop("boolean", "If true with action='list', include windows with empty titles.") }
                },
                new string[] { "action" }));

            tools.Add(MakeTool(
                "desktop_clipboard",
                "Read, write, clear, or instantly copy full verbatim text from any report/editor/text control ('copy_from' tries UIA TextPattern/ValuePattern then clicks + Ctrl+A + Ctrl+C and restores your previous clipboard).",
                new Dictionary<string, object>
                {
                    { "action", Prop("string", "Clipboard action: 'get', 'set', 'clear', or 'copy_from'.") },
                    { "text", Prop("string", "Text to place on clipboard when action='set'.") },
                    { "x", Prop("integer", "For copy_from: X coordinate inside the text box/report to copy from.") },
                    { "y", Prop("integer", "For copy_from: Y coordinate inside the text box/report to copy from.") },
                    { "hwnd", Prop("integer", "For copy_from: optional target window HWND.") },
                    { "windowTitle", Prop("string", "For copy_from: optional target window title substring.") },
                    { "selectAll", Prop("boolean", "For copy_from: send Ctrl+A before Ctrl+C (default true).") },
                    { "preserveClipboard", Prop("boolean", "For copy_from: restore user's original clipboard afterward (default true).") },
                    { "preferUia", Prop("boolean", "For copy_from: try instant UIA TextPattern/ValuePattern at (x,y) before Ctrl+A/C (default true).") }
                },
                new string[] { "action" }));

            tools.Add(MakeTool(
                "desktop_wait",
                "Smart event-driven wait: wait for a window (windowTitle/processName), wait for OCR text (waitForText), wait for UIA control (waitForElement), wait for screen change/settle (waitForChange/waitUntilStable), or sleep ms milliseconds.",
                new Dictionary<string, object>
                {
                    { "ms", Prop("integer", "Milliseconds to sleep when no event condition is set (default 500, max 60000).") },
                    { "windowTitle", Prop("string", "Optional window title substring to wait for or scope OCR/UIA/change detection.") },
                    { "processName", Prop("string", "Optional process name substring to wait for (e.g. 'G3PACS').") },
                    { "hwnd", Prop("integer", "Optional target window HWND to scope OCR/UIA/change detection.") },
                    { "waitForText", Prop("string", "Poll fast OCR until this text appears on screen, returning its exact coordinates.") },
                    { "waitForElement", Prop("string", "Poll fast UIA until an element matching this query appears.") },
                    { "waitForChange", Prop("boolean", "If true, wait until screen pixels change meaningfully from the initial frame.") },
                    { "waitUntilStable", Prop("boolean", "If true, wait until screen finishes animating/loading and stays stable for stableMs.") },
                    { "stableMs", Prop("integer", "Duration of visual stability required for waitUntilStable (default 400).") },
                    { "pollMs", Prop("integer", "Polling interval in ms for event waits (default 150).") },
                    { "timeoutMs", Prop("integer", "Timeout in milliseconds for event waits (default 10000).") }
                },
                null));

            tools.Add(MakeTool(
                "desktop_launch_and_wait",
                "Fast compound helper: launch an application (or reuse it if already running when reuseIfOpen=true), wait for its window to appear, settle briefly, focus it, and optionally run UIA inspectQuery, OCR ocrQuery, or capture a screenshot — all in 1 single tool call.",
                new Dictionary<string, object>
                {
                    { "program", Prop("string", "Executable path or command to launch (e.g. 'notepad.exe' or full path).") },
                    { "args", Prop("string", "Optional command-line arguments.") },
                    { "workingDir", Prop("string", "Optional working directory (required by apps like OBS Studio).") },
                    { "windowTitle", Prop("string", "Window title substring to wait for (defaults to program filename without extension).") },
                    { "reuseIfOpen", Prop("boolean", "If true (default), focus existing matching window instead of launching a duplicate.") },
                    { "timeoutMs", Prop("integer", "Max ms to wait for window (default 15000).") },
                    { "settleMs", Prop("integer", "Extra ms to wait after window appears so controls render (default 400).") },
                    { "focus", Prop("boolean", "If true (default), bring window to foreground.") },
                    { "inspectQuery", Prop("string", "Optional UIA query to inspect immediately once ready (e.g. 'Record' or '*' for all interactive elements).") },
                    { "ocrQuery", Prop("string", "Optional fast OCR query once ready (use '*' for all visible text lines).") },
                    { "screenshot", Prop("boolean", "If true, also return a fast JPEG screenshot (with grid=true) of the window.") }
                },
                new string[] { "program" }));

            tools.Add(MakeTool(
                "desktop_batch",
                "Execute a deterministic sequence of up to 20 desktop_* steps locally in one round-trip (e.g. click_text -> type -> wait(waitUntilStable) -> ocr). Supports top-level hwnd/windowTitle focus guard so input never leaks to the wrong window.",
                new Dictionary<string, object>
                {
                    { "steps", new Dictionary<string, object> {
                        { "type", "array" },
                        { "description", "Ordered list of {tool, args} objects, where tool is any desktop_* tool except desktop_batch." },
                        { "items", new Dictionary<string, object> {
                            { "type", "object" },
                            { "properties", new Dictionary<string, object> {
                                { "tool", Prop("string", "Tool name, e.g. 'desktop_click_text', 'desktop_type', 'desktop_wait', 'desktop_ocr', 'desktop_ui_tree'.") },
                                { "args", new Dictionary<string, object> { { "type", "object" }, { "description", "Arguments object for the tool." } } }
                            } },
                            { "required", new string[] { "tool" } }
                        } }
                    } },
                    { "hwnd", Prop("integer", "Optional target window HWND to focus and verify before running steps.") },
                    { "windowTitle", Prop("string", "Optional target window title substring to focus and verify before running steps.") },
                    { "processName", Prop("string", "Optional target process name substring to focus before running steps.") },
                    { "ensureFocus", Prop("boolean", "If true (default when hwnd/windowTitle/processName is set), abort if target window cannot be focused.") },
                    { "stopOnError", Prop("boolean", "If true (default), stop executing remaining steps on first error.") },
                    { "stepDelayMs", Prop("integer", "Delay in ms between action steps (default 50; skipped after desktop_wait).") }
                },
                new string[] { "steps" }));

            tools.Add(MakeTool(
                "desktop_safety",
                "Inspect or configure Computer Use v2.0 safety controls: Triple-ESC Emergency Brake, Human-Input Auto-Yield, Per-Task App Scope ('app' vs 'desktop'), Distraction/Popup Policy ('auto_postpone' default, 'ask', 'ignore'), and the glowing desktop overlay.",
                new Dictionary<string, object>
                {
                    { "action", Prop("string", "Action: 'status', 'reset' (ONLY after explicit user confirmation), 'set_scope', 'set_distraction_policy', 'set_human_yield', or 'overlay'.") },
                    { "scopeMode", Prop("string", "For set_scope: 'app' (limit input to allowedApps) or 'desktop' (whole Windows).") },
                    { "allowedApps", new Dictionary<string, object> {
                        { "type", "array" },
                        { "items", new Dictionary<string, object> { { "type", "string" } } },
                        { "description", "Process names allowed when scopeMode='app' (e.g. ['msedge', 'G3PACS'])." }
                    } },
                    { "distractionPolicy", Prop("string", "For set_distraction_policy: 'auto_postpone' (default for harmless updates), 'ask', or 'ignore'.") },
                    { "enabled", Prop("boolean", "For set_human_yield: enable/disable automatic pause on human mouse/keyboard input.") },
                    { "overlayState", Prop("string", "For overlay: 'hidden', 'active', 'paused', or 'stopped'.") },
                    { "overlayMessage", Prop("string", "Optional status pill message for overlay.") },
                    { "autoHideMs", Prop("integer", "Optional auto-hide timeout in ms for overlay.") },
                    { "excludeFromCapture", Prop("boolean", "For overlay: default false (visible over Chrome Remote Desktop/AnyDesk). Set true on local-only monitors to use WDA_EXCLUDEFROMCAPTURE.") }
                },
                new string[] { "action" }));

            tools.Add(MakeTool(
                "desktop_memory",
                "Muscle Memory & Flight Recorder module: list/save/run/delete reusable parameterized desktop shortcuts (supports optional:true and fallback:{tool,args} resilient steps; never stores literal passwords), inspect redacted audit history, or auto-detect repeated workflows.",
                new Dictionary<string, object>
                {
                    { "action", Prop("string", "Action: 'list', 'save', 'run', 'delete', 'suggest', or 'history'.") },
                    { "name", Prop("string", "Macro name (e.g. 'infinitt_login') for save, run, or delete.") },
                    { "description", Prop("string", "Human-readable description for save.") },
                    { "app", Prop("string", "Primary process/app name for save (e.g. 'msedge' or 'G3PACS').") },
                    { "params", new Dictionary<string, object> {
                        { "type", "array" },
                        { "items", new Dictionary<string, object> { { "type", "string" } } },
                        { "description", "Parameter names used as {{param}} placeholders inside steps (e.g. ['username', 'password'])." }
                    } },
                    { "steps", new Dictionary<string, object> {
                        { "type", "array" },
                        { "description", "Ordered list of {tool, args, optional?, fallback?} steps for save (supports {{param}} templates)." },
                        { "items", new Dictionary<string, object> {
                            { "type", "object" },
                            { "properties", new Dictionary<string, object> {
                                { "tool", Prop("string", "desktop_* tool name.") },
                                { "args", new Dictionary<string, object> { { "type", "object" } } },
                                { "optional", Prop("boolean", "If true, continue macro even if this step fails (e.g. optional popup dismiss).") },
                                { "fallback", new Dictionary<string, object> { { "type", "object" }, { "description", "Optional fallback {tool, args} tried if primary step fails." } } }
                            } },
                            { "required", new string[] { "tool" } }
                        } }
                    } },
                    { "variables", new Dictionary<string, object> {
                        { "type", "object" },
                        { "description", "Runtime parameter values for action='run' (e.g. {username: 'msu', password: '1'})." }
                    } },
                    { "stepDelayMs", Prop("integer", "Delay between macro steps in ms (default 50).") },
                    { "minOccurrences", Prop("integer", "For suggest: minimum repetitions to report (default 2).") },
                    { "limit", Prop("integer", "For history: max redacted Flight Recorder entries to return (default 30).") }
                },
                new string[] { "action" }));

            return tools;
        }

        private static Dictionary<string, object> TextResult(object payload, bool isError)
        {
            string text = (payload is string) ? (string)payload : JsonHelper.Serialize(payload);
            Dictionary<string, object> contentItem = new Dictionary<string, object>();
            contentItem["type"] = "text";
            contentItem["text"] = text;

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["content"] = new object[] { contentItem };
            res["isError"] = isError;
            return res;
        }

        public static Dictionary<string, object> LaunchAndWait(Dictionary<string, object> args, out CaptureResult optionalCap)
        {
            optionalCap = null;
            string program = JsonHelper.GetString(args, "program", null);
            if (string.IsNullOrEmpty(program))
            {
                throw new ArgumentException("desktop_launch_and_wait requires 'program'.");
            }
            string progArgs = JsonHelper.GetString(args, "args", null);
            string workingDir = JsonHelper.GetString(args, "workingDir", null);
            string winTitle = JsonHelper.GetString(args, "windowTitle", null);
            if (string.IsNullOrEmpty(winTitle))
            {
                winTitle = Path.GetFileNameWithoutExtension(program);
            }
            bool reuseIfOpen = JsonHelper.GetBool(args, "reuseIfOpen", true);
            int timeoutMs = JsonHelper.GetInt(args, "timeoutMs", 15000);
            int settleMs = JsonHelper.GetInt(args, "settleMs", 400);
            bool doFocus = JsonHelper.GetBool(args, "focus", true);
            string inspectQuery = JsonHelper.GetString(args, "inspectQuery", null);
            string ocrQuery = JsonHelper.GetString(args, "ocrQuery", null);
            bool doScreenshot = JsonHelper.GetBool(args, "screenshot", false);

            Stopwatch sw = Stopwatch.StartNew();
            WindowInfo win = null;
            bool launched = false;
            object pidObj = null;

            if (reuseIfOpen && !string.IsNullOrEmpty(winTitle))
            {
                win = WindowManager.FindWindow(null, winTitle, null);
            }

            if (win == null)
            {
                Dictionary<string, object> launchRes = WindowManager.ManageWindow(
                    "launch", null, null, null, null, null, null, null, program, progArgs, workingDir, false);
                launched = true;
                pidObj = launchRes.ContainsKey("pid") ? launchRes["pid"] : null;

                Dictionary<string, object> waitRes = InputController.Wait(0, winTitle, timeoutMs);
                if (!JsonHelper.GetBool(waitRes, "ok", false))
                {
                    throw new InvalidOperationException("Launched '" + program + "' but timed out waiting for window matching '" + winTitle + "'.");
                }
                if (settleMs > 0)
                {
                    Thread.Sleep(Math.Min(settleMs, 10000));
                }
                win = WindowManager.FindWindow(null, winTitle, null);
            }

            bool isForeground = false;
            if (win != null && doFocus)
            {
                isForeground = WindowManager.FocusWindow(new IntPtr(win.hwnd));
                Thread.Sleep(80);
                win = WindowManager.GetWindowInfo(new IntPtr(win.hwnd), NativeMethods.GetForegroundWindow());
            }

            if (win != null)
            {
                SafetyMonitor.RegisterAllowedApp(win.processName, win.hwnd);
            }

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["launched"] = launched;
            res["reusedExisting"] = !launched;
            if (pidObj != null) res["pid"] = pidObj;
            res["isForeground"] = isForeground;
            res["elapsedMs"] = sw.ElapsedMilliseconds;
            res["window"] = win != null ? (object)win.ToDict() : null;

            if (!string.IsNullOrEmpty(inspectQuery) && win != null)
            {
                string q = (inspectQuery == "*") ? null : inspectQuery;
                bool timedOut;
                WindowInfo resolved;
                long uiaMs;
                List<UiElementInfo> els = UiAutomationHelper.Inspect(
                    new IntPtr(win.hwnd), q, true, 8, 80, 2000, out timedOut, out resolved, out uiaMs);
                res["uiaCount"] = els.Count;
                res["uiaElapsedMs"] = uiaMs;
                res["uiaElements"] = UiAutomationHelper.FormatCompactTable(els);
            }

            if (!string.IsNullOrEmpty(ocrQuery) && win != null)
            {
                string oq = (ocrQuery == "*") ? null : ocrQuery;
                WindowInfo ocrWin;
                string ocrLang;
                long ocrMs;
                List<OcrMatch> ocrMatches = OcrHelper.Scan(
                    null, null, null, null, null,
                    win.hwnd, null, oq, false, 120,
                    out ocrWin, out ocrLang, out ocrMs);
                res["ocrCount"] = ocrMatches.Count;
                res["ocrElapsedMs"] = ocrMs;
                res["ocrText"] = OcrHelper.FormatCompactTable(ocrMatches);
            }

            if (doScreenshot && win != null)
            {
                optionalCap = ScreenCapture.Capture(
                    null, null, null, null, null,
                    win.hwnd, null,
                    false, true, 100, true,
                    1600, "jpeg", 75, null, 80, true);
                res["screenshotBytes"] = optionalCap.ImageBytes.Length;
            }

            return res;
        }

        private static Dictionary<string, object> ExecuteTool(string name, Dictionary<string, object> args)
        {
            if (args == null) args = new Dictionary<string, object>();

            if (name == "desktop_info")
            {
                return TextResult(DesktopInfo.GetInfo(), false);
            }

            if (name == "desktop_screenshot")
            {
                bool compact = JsonHelper.GetBool(args, "compact", true);
                bool returnImage = JsonHelper.GetBool(args, "returnImage", true);
                bool runOcr = JsonHelper.GetBool(args, "ocr", false);
                int maxW = args.ContainsKey("maxWidth") ? JsonHelper.GetInt(args, "maxWidth", 1600) : 1600;
                CaptureResult cap = ScreenCapture.Capture(
                    JsonHelper.GetNullableInt(args, "monitorIndex"),
                    JsonHelper.GetNullableInt(args, "x"),
                    JsonHelper.GetNullableInt(args, "y"),
                    JsonHelper.GetNullableInt(args, "width"),
                    JsonHelper.GetNullableInt(args, "height"),
                    JsonHelper.GetNullableLong(args, "hwnd"),
                    JsonHelper.GetString(args, "windowTitle", null),
                    JsonHelper.GetBool(args, "som", false),
                    JsonHelper.GetBool(args, "grid", false),
                    JsonHelper.GetInt(args, "gridStep", 100),
                    JsonHelper.GetBool(args, "showCursor", true),
                    maxW,
                    JsonHelper.GetString(args, "format", "jpeg"),
                    JsonHelper.GetInt(args, "quality", 75),
                    JsonHelper.GetString(args, "savePath", null),
                    JsonHelper.GetInt(args, "somMaxElements", 80),
                    compact);

                StringBuilder textSb = new StringBuilder();
                textSb.Append(JsonHelper.Serialize(cap.Metadata));
                if (!string.IsNullOrEmpty(cap.CompactElementsText))
                {
                    textSb.Append("\n\nSoM Elements:\n");
                    textSb.Append(cap.CompactElementsText);
                }
                if (runOcr)
                {
                    try
                    {
                        WindowInfo ocrWin;
                        string ocrLang;
                        long ocrMs;
                        List<OcrMatch> ocrMatches = OcrHelper.Scan(
                            JsonHelper.GetNullableInt(args, "monitorIndex"),
                            JsonHelper.GetNullableInt(args, "x"),
                            JsonHelper.GetNullableInt(args, "y"),
                            JsonHelper.GetNullableInt(args, "width"),
                            JsonHelper.GetNullableInt(args, "height"),
                            JsonHelper.GetNullableLong(args, "hwnd"),
                            JsonHelper.GetString(args, "windowTitle", null),
                            null, false, 150,
                            out ocrWin, out ocrLang, out ocrMs);
                        textSb.Append("\n\nOCR (" + ocrMatches.Count + " items, " + ocrMs + "ms):\n");
                        textSb.Append(OcrHelper.FormatCompactTable(ocrMatches));
                    }
                    catch (Exception oex)
                    {
                        textSb.Append("\n\nOCR Error: " + oex.Message);
                    }
                }

                Dictionary<string, object> metaContent = new Dictionary<string, object>();
                metaContent["type"] = "text";
                metaContent["text"] = textSb.ToString();

                Dictionary<string, object> res = new Dictionary<string, object>();
                if (returnImage)
                {
                    Dictionary<string, object> imgContent = new Dictionary<string, object>();
                    imgContent["type"] = "image";
                    imgContent["data"] = Convert.ToBase64String(cap.ImageBytes);
                    imgContent["mimeType"] = cap.MimeType;
                    res["content"] = new object[] { imgContent, metaContent };
                }
                else
                {
                    res["content"] = new object[] { metaContent };
                }
                res["isError"] = false;
                return res;
            }

            if (name == "desktop_ocr")
            {
                bool compact = JsonHelper.GetBool(args, "compact", true);
                WindowInfo resolvedWin;
                string lang;
                long elapsedMs;
                List<OcrMatch> matches = OcrHelper.Scan(
                    JsonHelper.GetNullableInt(args, "monitorIndex"),
                    JsonHelper.GetNullableInt(args, "x"),
                    JsonHelper.GetNullableInt(args, "y"),
                    JsonHelper.GetNullableInt(args, "width"),
                    JsonHelper.GetNullableInt(args, "height"),
                    JsonHelper.GetNullableLong(args, "hwnd"),
                    JsonHelper.GetString(args, "windowTitle", null),
                    JsonHelper.GetString(args, "query", null),
                    JsonHelper.GetBool(args, "wordLevel", false),
                    JsonHelper.GetInt(args, "maxResults", 150),
                    JsonHelper.GetDouble(args, "scale", 1.0),
                    JsonHelper.GetString(args, "lang", null),
                    out resolvedWin,
                    out lang,
                    out elapsedMs);

                if (compact)
                {
                    Dictionary<string, object> header = new Dictionary<string, object>();
                    header["ok"] = true;
                    header["lang"] = lang;
                    header["elapsedMs"] = elapsedMs;
                    header["count"] = matches.Count;
                    if (resolvedWin != null)
                    {
                        header["windowTitle"] = resolvedWin.title;
                        header["hwnd"] = resolvedWin.hwnd;
                    }
                    string text = JsonHelper.Serialize(header) + "\n" + OcrHelper.FormatCompactTable(matches);
                    return TextResult(text, false);
                }

                List<object> list = new List<object>();
                foreach (OcrMatch m in matches) list.Add(m.ToDict());
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["ok"] = true;
                payload["lang"] = lang;
                payload["elapsedMs"] = elapsedMs;
                payload["count"] = list.Count;
                payload["window"] = resolvedWin != null ? (object)resolvedWin.ToDict() : null;
                payload["matches"] = list;
                return TextResult(payload, false);
            }

            if (name == "desktop_click_text")
            {
                Dictionary<string, object> res = OcrHelper.ClickText(
                    JsonHelper.GetString(args, "text", ""),
                    JsonHelper.GetNullableLong(args, "hwnd"),
                    JsonHelper.GetString(args, "windowTitle", null),
                    JsonHelper.GetNullableInt(args, "x"),
                    JsonHelper.GetNullableInt(args, "y"),
                    JsonHelper.GetNullableInt(args, "width"),
                    JsonHelper.GetNullableInt(args, "height"),
                    JsonHelper.GetInt(args, "occurrence", 1),
                    JsonHelper.GetInt(args, "offsetX", 0),
                    JsonHelper.GetInt(args, "offsetY", 0),
                    JsonHelper.GetString(args, "button", "left"),
                    JsonHelper.GetInt(args, "clicks", 1),
                    JsonHelper.GetBool(args, "ensureFocus", true),
                    JsonHelper.GetDouble(args, "scale", 1.0),
                    JsonHelper.GetString(args, "lang", null));
                return TextResult(res, false);
            }

            if (name == "desktop_ui_tree")
            {
                long? hwndVal = JsonHelper.GetNullableLong(args, "hwnd");
                string winTitle = JsonHelper.GetString(args, "windowTitle", null);
                IntPtr? targetHwnd = null;
                if (hwndVal.HasValue || !string.IsNullOrEmpty(winTitle))
                {
                    WindowInfo wi = WindowManager.FindWindow(hwndVal, winTitle, null);
                    if (wi == null)
                    {
                        throw new InvalidOperationException("Target window not found.");
                    }
                    targetHwnd = new IntPtr(wi.hwnd);
                }

                bool compact = JsonHelper.GetBool(args, "compact", true);
                bool timedOut;
                WindowInfo resolvedWin;
                long elapsedMs;
                List<UiElementInfo> elements = UiAutomationHelper.Inspect(
                    targetHwnd,
                    JsonHelper.GetString(args, "query", null),
                    JsonHelper.GetBool(args, "interactiveOnly", true),
                    JsonHelper.GetInt(args, "maxDepth", 8),
                    JsonHelper.GetInt(args, "maxElements", 100),
                    JsonHelper.GetInt(args, "timeoutMs", 2000),
                    out timedOut,
                    out resolvedWin,
                    out elapsedMs);

                if (compact)
                {
                    Dictionary<string, object> header = new Dictionary<string, object>();
                    header["ok"] = true;
                    header["timedOut"] = timedOut;
                    header["elapsedMs"] = elapsedMs;
                    header["count"] = elements.Count;
                    if (resolvedWin != null)
                    {
                        header["windowTitle"] = resolvedWin.title;
                        header["hwnd"] = resolvedWin.hwnd;
                    }
                    string text = JsonHelper.Serialize(header) + "\n" + UiAutomationHelper.FormatCompactTable(elements);
                    return TextResult(text, false);
                }

                List<object> list = new List<object>();
                foreach (UiElementInfo el in elements) list.Add(el.ToDict());

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["ok"] = true;
                payload["timedOut"] = timedOut;
                payload["elapsedMs"] = elapsedMs;
                payload["count"] = list.Count;
                payload["window"] = resolvedWin != null ? (object)resolvedWin.ToDict() : null;
                payload["elements"] = list;
                return TextResult(payload, false);
            }

            if (name == "desktop_click")
            {
                Dictionary<string, object> res = InputController.Click(
                    JsonHelper.GetNullableInt(args, "x"),
                    JsonHelper.GetNullableInt(args, "y"),
                    JsonHelper.GetString(args, "button", "left"),
                    JsonHelper.GetInt(args, "clicks", 1),
                    JsonHelper.GetStringList(args, "modifiers"));
                return TextResult(res, false);
            }

            if (name == "desktop_click_element")
            {
                long? hwndVal = JsonHelper.GetNullableLong(args, "hwnd");
                string winTitle = JsonHelper.GetString(args, "windowTitle", null);
                IntPtr? targetHwnd = null;
                if (hwndVal.HasValue || !string.IsNullOrEmpty(winTitle))
                {
                    WindowInfo wi = WindowManager.FindWindow(hwndVal, winTitle, null);
                    if (wi == null) throw new InvalidOperationException("Target window not found.");
                    targetHwnd = new IntPtr(wi.hwnd);
                }

                Dictionary<string, object> res = UiAutomationHelper.ClickElement(
                    JsonHelper.GetNullableInt(args, "elementId"),
                    JsonHelper.GetString(args, "name", null),
                    JsonHelper.GetString(args, "automationId", null),
                    JsonHelper.GetString(args, "controlType", null),
                    targetHwnd,
                    JsonHelper.GetBool(args, "preferInvoke", false),
                    JsonHelper.GetString(args, "button", "left"),
                    JsonHelper.GetInt(args, "clicks", 1));
                return TextResult(res, false);
            }

            if (name == "desktop_move_drag")
            {
                int? fromX = JsonHelper.GetNullableInt(args, "fromX");
                int? fromY = JsonHelper.GetNullableInt(args, "fromY");
                int? toX = JsonHelper.GetNullableInt(args, "toX");
                int? toY = JsonHelper.GetNullableInt(args, "toY");
                if (fromX.HasValue && fromY.HasValue && toX.HasValue && toY.HasValue)
                {
                    Dictionary<string, object> dragRes = InputController.Drag(
                        fromX.Value,
                        fromY.Value,
                        toX.Value,
                        toY.Value,
                        JsonHelper.GetString(args, "button", "left"),
                        JsonHelper.GetInt(args, "steps", 15),
                        JsonHelper.GetInt(args, "durationMs", 250));
                    return TextResult(dragRes, false);
                }

                int? mx = JsonHelper.GetNullableInt(args, "x");
                int? my = JsonHelper.GetNullableInt(args, "y");
                if (!mx.HasValue || !my.HasValue)
                {
                    throw new ArgumentException("Provide either (x, y) for move or (fromX, fromY, toX, toY) for drag.");
                }
                InputController.Move(mx.Value, my.Value);
                Dictionary<string, object> moveRes = new Dictionary<string, object>();
                moveRes["ok"] = true;
                moveRes["action"] = "move";
                moveRes["x"] = mx.Value;
                moveRes["y"] = my.Value;
                return TextResult(moveRes, false);
            }

            if (name == "desktop_scroll")
            {
                Dictionary<string, object> res = InputController.Scroll(
                    JsonHelper.GetNullableInt(args, "x"),
                    JsonHelper.GetNullableInt(args, "y"),
                    JsonHelper.GetInt(args, "deltaY", 0),
                    JsonHelper.GetInt(args, "deltaX", 0));
                return TextResult(res, false);
            }

            if (name == "desktop_type")
            {
                Dictionary<string, object> res = InputController.TypeText(
                    JsonHelper.GetString(args, "text", ""),
                    JsonHelper.GetNullableInt(args, "x"),
                    JsonHelper.GetNullableInt(args, "y"),
                    JsonHelper.GetBool(args, "clearFirst", false),
                    JsonHelper.GetBool(args, "pressEnter", false),
                    JsonHelper.GetInt(args, "delayMs", 0));
                return TextResult(res, false);
            }

            if (name == "desktop_hotkey")
            {
                Dictionary<string, object> res = InputController.SendHotkey(
                    JsonHelper.GetString(args, "keys", ""),
                    JsonHelper.GetInt(args, "repeat", 1),
                    JsonHelper.GetInt(args, "delayMs", 30));
                return TextResult(res, false);
            }

            if (name == "desktop_windows")
            {
                Dictionary<string, object> res = WindowManager.ManageWindow(
                    JsonHelper.GetString(args, "action", "list"),
                    JsonHelper.GetNullableLong(args, "hwnd"),
                    JsonHelper.GetString(args, "title", null),
                    JsonHelper.GetString(args, "processName", null),
                    JsonHelper.GetNullableInt(args, "x"),
                    JsonHelper.GetNullableInt(args, "y"),
                    JsonHelper.GetNullableInt(args, "width"),
                    JsonHelper.GetNullableInt(args, "height"),
                    JsonHelper.GetString(args, "program", null),
                    JsonHelper.GetString(args, "args", null),
                    JsonHelper.GetString(args, "workingDir", null),
                    JsonHelper.GetBool(args, "includeUntitled", false));
                return TextResult(res, false);
            }

            if (name == "desktop_clipboard")
            {
                string clipAct = JsonHelper.GetString(args, "action", "get").Trim().ToLowerInvariant();
                if (clipAct == "copy_from")
                {
                    Dictionary<string, object> copyRes = InputController.CopyTextFrom(
                        JsonHelper.GetNullableInt(args, "x"),
                        JsonHelper.GetNullableInt(args, "y"),
                        JsonHelper.GetNullableLong(args, "hwnd"),
                        JsonHelper.GetString(args, "windowTitle", null),
                        JsonHelper.GetBool(args, "selectAll", true),
                        JsonHelper.GetBool(args, "preserveClipboard", true),
                        JsonHelper.GetBool(args, "preferUia", true));
                    return TextResult(copyRes, false);
                }
                Dictionary<string, object> res = InputController.ClipboardAction(
                    clipAct,
                    JsonHelper.GetString(args, "text", ""));
                return TextResult(res, false);
            }

            if (name == "desktop_wait")
            {
                Dictionary<string, object> res = InputController.WaitSmart(
                    JsonHelper.GetInt(args, "ms", 500),
                    JsonHelper.GetString(args, "windowTitle", null),
                    JsonHelper.GetString(args, "processName", null),
                    JsonHelper.GetNullableLong(args, "hwnd"),
                    JsonHelper.GetString(args, "waitForText", null),
                    JsonHelper.GetString(args, "waitForElement", null),
                    JsonHelper.GetBool(args, "waitForChange", false),
                    JsonHelper.GetBool(args, "waitUntilStable", false),
                    JsonHelper.GetInt(args, "stableMs", 400),
                    JsonHelper.GetInt(args, "pollMs", 150),
                    JsonHelper.GetInt(args, "timeoutMs", 10000));
                return TextResult(res, false);
            }

            if (name == "desktop_launch_and_wait")
            {
                CaptureResult optCap;
                Dictionary<string, object> res = LaunchAndWait(args, out optCap);
                if (optCap != null)
                {
                    Dictionary<string, object> imgContent = new Dictionary<string, object>();
                    imgContent["type"] = "image";
                    imgContent["data"] = Convert.ToBase64String(optCap.ImageBytes);
                    imgContent["mimeType"] = optCap.MimeType;

                    Dictionary<string, object> txtContent = new Dictionary<string, object>();
                    txtContent["type"] = "text";
                    txtContent["text"] = JsonHelper.Serialize(res);

                    Dictionary<string, object> combined = new Dictionary<string, object>();
                    combined["content"] = new object[] { imgContent, txtContent };
                    combined["isError"] = false;
                    return combined;
                }
                return TextResult(res, false);
            }

            if (name == "desktop_batch")
            {
                if (!args.ContainsKey("steps") || !(args["steps"] is IEnumerable))
                {
                    throw new ArgumentException("desktop_batch requires 'steps' array.");
                }
                bool stopOnError = JsonHelper.GetBool(args, "stopOnError", true);
                int stepDelayMs = JsonHelper.GetInt(args, "stepDelayMs", 50);
                if (stepDelayMs < 0) stepDelayMs = 0;

                long? batchHwnd = JsonHelper.GetNullableLong(args, "hwnd");
                string batchWinTitle = JsonHelper.GetString(args, "windowTitle", null);
                string batchProc = JsonHelper.GetString(args, "processName", null);
                bool hasFocusTarget = batchHwnd.HasValue || !string.IsNullOrEmpty(batchWinTitle) || !string.IsNullOrEmpty(batchProc);
                bool ensureFocus = JsonHelper.GetBool(args, "ensureFocus", hasFocusTarget);

                List<Dictionary<string, object>> stepSpecs = new List<Dictionary<string, object>>();
                foreach (object item in (IEnumerable)args["steps"])
                {
                    Dictionary<string, object> d = item as Dictionary<string, object>;
                    if (d != null) stepSpecs.Add(d);
                }
                if (stepSpecs.Count == 0 || stepSpecs.Count > 20)
                {
                    throw new ArgumentException("desktop_batch accepts between 1 and 20 steps.");
                }

                Stopwatch batchSw = Stopwatch.StartNew();

                // Top-level focus & app-scope guard so input steps never leak into or auto-whitelist an unauthorized window
                if (hasFocusTarget)
                {
                    WindowInfo targetWin = WindowManager.FindWindow(batchHwnd, batchWinTitle, batchProc);
                    if (targetWin == null)
                    {
                        throw new InvalidOperationException("desktop_batch target window not found.");
                    }
                    if (!SafetyMonitor.IsWindowAllowed(targetWin))
                    {
                        SafetyOverlayController.SetState(OverlayVisualState.Paused, "App scope blocked", 8000);
                        Dictionary<string, object> details = new Dictionary<string, object>();
                        details["ok"] = false;
                        details["scopeBlocked"] = true;
                        details["targetWindow"] = targetWin.ToDict();
                        details["status"] = SafetyMonitor.GetStatusDict();
                        details["actionRequired"] = "desktop_batch target window '" + targetWin.title + "' (" + targetWin.processName + ") is outside allowedApps scope. Ask user before expanding scope.";
                        throw new SafetyInterruptException("scope_blocked",
                            "desktop_batch target window '" + targetWin.title + "' (" + targetWin.processName + ") is outside allowed app scope.", details);
                    }
                    SafetyOverlayController.SetTargetHwndHint(new IntPtr(targetWin.hwnd));
                    bool focused = WindowManager.FocusWindow(new IntPtr(targetWin.hwnd));
                    if (ensureFocus && !focused)
                    {
                        throw new InvalidOperationException("desktop_batch failed to focus target window '" + targetWin.title + "' (hwnd=" + targetWin.hwnd + "). Aborted to prevent sending input to wrong window.");
                    }
                    Thread.Sleep(40);
                }

                List<object> results = new List<object>();
                Dictionary<string, object> lastImageContent = null;
                bool anyError = false;

                for (int i = 0; i < stepSpecs.Count; i++)
                {
                    SafetyMonitor.ThrowIfStoppedOrYielded();
                    if (hasFocusTarget)
                    {
                        SafetyMonitor.EnforceScopeAndDistractions(batchHwnd, batchWinTitle, batchProc);
                    }

                    Dictionary<string, object> spec = stepSpecs[i];
                    string subTool = JsonHelper.GetString(spec, "tool", "");
                    Dictionary<string, object> subArgs = JsonHelper.GetDict(spec, "args");
                    Dictionary<string, object> stepOut = new Dictionary<string, object>();
                    stepOut["index"] = i;
                    stepOut["tool"] = subTool;

                    if (string.IsNullOrEmpty(subTool) || subTool == "desktop_batch")
                    {
                        stepOut["ok"] = false;
                        stepOut["error"] = "Invalid or recursive tool in batch: " + subTool;
                        results.Add(stepOut);
                        anyError = true;
                        if (stopOnError) break;
                        continue;
                    }

                    try
                    {
                        Dictionary<string, object> subRes = ExecuteTool(subTool, subArgs);
                        bool subErr = JsonHelper.GetBool(subRes, "isError", false);
                        stepOut["ok"] = !subErr;

                        object[] contentArr = subRes.ContainsKey("content") ? (subRes["content"] as object[]) : null;
                        if (contentArr != null)
                        {
                            for (int ci = 0; ci < contentArr.Length; ci++)
                            {
                                Dictionary<string, object> cItem = contentArr[ci] as Dictionary<string, object>;
                                if (cItem == null) continue;
                                string cType = JsonHelper.GetString(cItem, "type", "");
                                if (cType == "text")
                                {
                                    stepOut["output"] = JsonHelper.GetString(cItem, "text", "");
                                }
                                else if (cType == "image")
                                {
                                    lastImageContent = cItem;
                                }
                            }
                        }
                        results.Add(stepOut);
                        if (subErr)
                        {
                            anyError = true;
                            if (stopOnError) break;
                        }
                    }
                    catch (SafetyInterruptException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        stepOut["ok"] = false;
                        stepOut["error"] = ex.Message;
                        results.Add(stepOut);
                        anyError = true;
                        if (stopOnError) break;
                    }

                    if (i < stepSpecs.Count - 1 && stepDelayMs > 0 && subTool != "desktop_wait")
                    {
                        Thread.Sleep(stepDelayMs);
                    }
                }

                Dictionary<string, object> summary = new Dictionary<string, object>();
                summary["ok"] = !anyError;
                summary["completedSteps"] = results.Count;
                summary["totalSteps"] = stepSpecs.Count;
                summary["elapsedMs"] = batchSw.ElapsedMilliseconds;
                summary["results"] = results;

                Dictionary<string, object> txtBlock = new Dictionary<string, object>();
                txtBlock["type"] = "text";
                txtBlock["text"] = JsonHelper.Serialize(summary);

                Dictionary<string, object> finalRes = new Dictionary<string, object>();
                if (lastImageContent != null)
                {
                    finalRes["content"] = new object[] { lastImageContent, txtBlock };
                }
                else
                {
                    finalRes["content"] = new object[] { txtBlock };
                }
                finalRes["isError"] = anyError;
                return finalRes;
            }

            if (name == "desktop_safety")
            {
                return TextResult(SafetyMonitor.HandleSafetyTool(args), false);
            }

            if (name == "desktop_memory")
            {
                return TextResult(MuscleMemory.HandleMemoryTool(args, ExecuteTool), false);
            }

            throw new ArgumentException("Unknown tool: " + name);
        }

        private static bool IsInputTool(string name)
        {
            return name == "desktop_click"
                || name == "desktop_click_element"
                || name == "desktop_click_text"
                || name == "desktop_move_drag"
                || name == "desktop_scroll"
                || name == "desktop_type"
                || name == "desktop_hotkey"
                || name == "desktop_batch";
        }

        private static Dictionary<string, object> ExecuteToolWithSafety(string name, Dictionary<string, object> args)
        {
            if (name == "desktop_safety" || name == "desktop_info" || name == "desktop_memory")
            {
                return ExecuteTool(name, args);
            }

            bool isInput = IsInputTool(name);
            bool isWait = (name == "desktop_wait");
            Stopwatch sw = Stopwatch.StartNew();
            string label = "Computer Use: " + name.Replace("desktop_", "");

            long? hintHwnd = JsonHelper.GetNullableLong(args, "hwnd");
            if (hintHwnd.HasValue && hintHwnd.Value != 0)
            {
                SafetyOverlayController.SetTargetHwndHint(new IntPtr(hintHwnd.Value));
            }

            SafetyMonitor.BeginAction(label, isInput, isWait);
            bool ok = false;
            try
            {
                if (isInput && name != "desktop_batch")
                {
                    SafetyMonitor.EnforceScopeAndDistractions(
                        hintHwnd,
                        JsonHelper.GetString(args, "windowTitle", null),
                        JsonHelper.GetString(args, "processName", null));
                }
                else if (name == "desktop_windows" &&
                         string.Equals(JsonHelper.GetString(args, "action", ""), "launch", StringComparison.OrdinalIgnoreCase))
                {
                    string prog = JsonHelper.GetString(args, "program", "");
                    if (!string.IsNullOrEmpty(prog))
                    {
                        try { SafetyMonitor.RegisterAllowedApp(Path.GetFileNameWithoutExtension(prog), null); } catch { }
                    }
                }

                Dictionary<string, object> res = ExecuteTool(name, args);
                ok = !JsonHelper.GetBool(res, "isError", false);
                return res;
            }
            finally
            {
                sw.Stop();
                SafetyMonitor.EndAction(isInput, isWait);
                bool sensitive = JsonHelper.GetBool(args, "sensitive", false);
                MuscleMemory.RecordAudit(name, args, ok, sw.ElapsedMilliseconds, sensitive);
            }
        }

        private static void WriteResponse(StreamWriter writer, object id, object result, int? errCode, string errMessage)
        {
            Dictionary<string, object> resp = new Dictionary<string, object>();
            resp["jsonrpc"] = "2.0";
            resp["id"] = id;
            if (errCode.HasValue)
            {
                Dictionary<string, object> err = new Dictionary<string, object>();
                err["code"] = errCode.Value;
                err["message"] = errMessage ?? "Unknown error";
                resp["error"] = err;
            }
            else
            {
                resp["result"] = result;
            }
            string line = JsonHelper.Serialize(resp);
            writer.WriteLine(line);
            writer.Flush();
        }

        public static void Run()
        {
            SafetyMonitor.Start();

            UTF8Encoding utf8NoBom = new UTF8Encoding(false);
            StreamReader reader = new StreamReader(Console.OpenStandardInput(), utf8NoBom, true);
            StreamWriter writer = new StreamWriter(Console.OpenStandardOutput(), utf8NoBom);
            writer.AutoFlush = true;

            List<object> cachedTools = BuildToolsList();

            string line;
            while ((line = reader.ReadLine()) != null)
            {
                line = line.Trim().TrimStart('\uFEFF');
                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }

                Dictionary<string, object> req;
                try
                {
                    req = JsonHelper.DeserializeDict(line);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("JSON parse error: " + ex.Message);
                    WriteResponse(writer, null, null, -32700, "Parse error: " + ex.Message);
                    continue;
                }

                bool hasId = req.ContainsKey("id") && req["id"] != null;
                object id = hasId ? req["id"] : null;
                string method = JsonHelper.GetString(req, "method", "");

                if (!hasId)
                {
                    continue;
                }

                try
                {
                    if (method == "initialize")
                    {
                        Dictionary<string, object> initRes = new Dictionary<string, object>();
                        initRes["protocolVersion"] = ProtocolVersion;
                        initRes["capabilities"] = new Dictionary<string, object>
                        {
                            { "tools", new Dictionary<string, object> { { "listChanged", false } } }
                        };
                        initRes["serverInfo"] = new Dictionary<string, object>
                        {
                            { "name", ServerName },
                            { "version", ServerVersion }
                        };
                        WriteResponse(writer, id, initRes, null, null);
                    }
                    else if (method == "ping")
                    {
                        WriteResponse(writer, id, new Dictionary<string, object>(), null, null);
                    }
                    else if (method == "tools/list")
                    {
                        Dictionary<string, object> listRes = new Dictionary<string, object>();
                        listRes["tools"] = cachedTools;
                        WriteResponse(writer, id, listRes, null, null);
                    }
                    else if (method == "tools/call")
                    {
                        Dictionary<string, object> p = JsonHelper.GetDict(req, "params");
                        string toolName = JsonHelper.GetString(p, "name", "");
                        Dictionary<string, object> toolArgs = JsonHelper.GetDict(p, "arguments");
                        try
                        {
                            Dictionary<string, object> toolRes = ExecuteToolWithSafety(toolName, toolArgs);
                            WriteResponse(writer, id, toolRes, null, null);
                        }
                        catch (SafetyInterruptException sex)
                        {
                            WriteResponse(writer, id, TextResult(sex.Details, true), null, null);
                        }
                        catch (Exception tex)
                        {
                            WriteResponse(writer, id, TextResult("Error: " + tex.Message, true), null, null);
                        }
                    }
                    else
                    {
                        WriteResponse(writer, id, null, -32601, "Method not found: " + method);
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("MCP dispatch error: " + ex);
                    WriteResponse(writer, id, null, -32603, ex.Message);
                }
            }
        }
    }
}
