using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

namespace ComputerUse
{
    internal class UiElementInfo
    {
        public int id;
        public string name;
        public string controlType;
        public string automationId;
        public string className;
        public string value;
        public int x;
        public int y;
        public int width;
        public int height;
        public int cx;
        public int cy;
        public bool isEnabled;
        public bool canInvoke;
        public bool canSetValue;
        public bool canToggle;
        public AutomationElement LiveElement;

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = id;
            d["name"] = name;
            d["controlType"] = controlType;
            d["automationId"] = automationId;
            d["className"] = className;
            if (!string.IsNullOrEmpty(value))
            {
                d["value"] = value;
            }
            d["x"] = x;
            d["y"] = y;
            d["width"] = width;
            d["height"] = height;
            d["cx"] = cx;
            d["cy"] = cy;
            d["isEnabled"] = isEnabled;
            d["canInvoke"] = canInvoke;
            d["canSetValue"] = canSetValue;
            d["canToggle"] = canToggle;
            return d;
        }

        public string ToCompactLine()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("[").Append(id).Append("] ").Append(controlType);
            if (!string.IsNullOrEmpty(name))
            {
                string cleanName = name.Replace("\r", " ").Replace("\n", " ");
                if (cleanName.Length > 60) cleanName = cleanName.Substring(0, 57) + "...";
                sb.Append(" \"").Append(cleanName).Append("\"");
            }
            sb.Append(" (").Append(cx).Append(",").Append(cy).Append(")");
            if (!string.IsNullOrEmpty(automationId))
            {
                sb.Append(" id=").Append(automationId);
            }
            if (!string.IsNullOrEmpty(value) && !string.Equals(value, name, StringComparison.Ordinal))
            {
                string cleanVal = value.Replace("\r", " ").Replace("\n", " ");
                if (cleanVal.Length > 40) cleanVal = cleanVal.Substring(0, 37) + "...";
                sb.Append(" val=\"").Append(cleanVal).Append("\"");
            }
            if (!isEnabled)
            {
                sb.Append(" [disabled]");
            }
            return sb.ToString();
        }
    }

    internal static class UiAutomationHelper
    {
        private static readonly object CacheLock = new object();
        private static List<UiElementInfo> LastElements = new List<UiElementInfo>();

        private static readonly HashSet<string> InteractiveTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Button", "Edit", "CheckBox", "RadioButton", "ComboBox",
            "MenuItem", "TabItem", "ListItem", "TreeItem", "Hyperlink",
            "Slider", "SplitButton", "Document", "DataItem", "Spinner"
        };

        private static readonly HashSet<string> ContainerNoiseTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Group", "Pane", "Window", "Custom", "StatusBar",
            "Separator", "Image", "ScrollBar", "MenuBar", "ToolBar", "Header", "Thumb"
        };

        private static string CacheFilePath()
        {
            string dir = Path.Combine(Path.GetTempPath(), "antigravity-computer-use");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            return Path.Combine(dir, "last-elements.json");
        }

        private static void SaveCache(List<UiElementInfo> elements)
        {
            List<UiElementInfo> snapshot = new List<UiElementInfo>(elements);
            lock (CacheLock)
            {
                LastElements = snapshot;
            }
            // Persist cache asynchronously so disk I/O never blocks MCP responses
            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                try
                {
                    List<object> list = new List<object>();
                    foreach (UiElementInfo el in snapshot)
                    {
                        list.Add(el.ToDict());
                    }
                    Dictionary<string, object> wrapper = new Dictionary<string, object>();
                    wrapper["timestampUtc"] = DateTime.UtcNow.ToString("o");
                    wrapper["elements"] = list;
                    File.WriteAllText(CacheFilePath(), JsonHelper.Serialize(wrapper));
                }
                catch
                {
                }
            });
        }

        public static string FormatCompactTable(List<UiElementInfo> elements)
        {
            if (elements == null || elements.Count == 0)
            {
                return "(no matching UI elements)";
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < elements.Count; i++)
            {
                if (i > 0) sb.Append("\n");
                sb.Append(elements[i].ToCompactLine());
            }
            return sb.ToString();
        }

        private static UiElementInfo FindCachedById(int elementId)
        {
            lock (CacheLock)
            {
                foreach (UiElementInfo el in LastElements)
                {
                    if (el.id == elementId)
                    {
                        return el;
                    }
                }
            }

            try
            {
                string path = CacheFilePath();
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    Dictionary<string, object> wrapper = JsonHelper.DeserializeDict(json);
                    if (wrapper.ContainsKey("elements") && wrapper["elements"] is IEnumerable)
                    {
                        foreach (object itemObj in (IEnumerable)wrapper["elements"])
                        {
                            Dictionary<string, object> d = itemObj as Dictionary<string, object>;
                            if (d != null && JsonHelper.GetInt(d, "id", -1) == elementId)
                            {
                                UiElementInfo el = new UiElementInfo();
                                el.id = elementId;
                                el.name = JsonHelper.GetString(d, "name", "");
                                el.controlType = JsonHelper.GetString(d, "controlType", "");
                                el.automationId = JsonHelper.GetString(d, "automationId", "");
                                el.className = JsonHelper.GetString(d, "className", "");
                                el.value = JsonHelper.GetString(d, "value", "");
                                el.x = JsonHelper.GetInt(d, "x", 0);
                                el.y = JsonHelper.GetInt(d, "y", 0);
                                el.width = JsonHelper.GetInt(d, "width", 0);
                                el.height = JsonHelper.GetInt(d, "height", 0);
                                el.cx = JsonHelper.GetInt(d, "cx", 0);
                                el.cy = JsonHelper.GetInt(d, "cy", 0);
                                el.isEnabled = JsonHelper.GetBool(d, "isEnabled", true);
                                el.canInvoke = JsonHelper.GetBool(d, "canInvoke", false);
                                el.canSetValue = JsonHelper.GetBool(d, "canSetValue", false);
                                el.canToggle = JsonHelper.GetBool(d, "canToggle", false);
                                return el;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private static string ShortControlType(ControlType ct)
        {
            if (ct == null || string.IsNullOrEmpty(ct.ProgrammaticName))
            {
                return "Unknown";
            }
            string s = ct.ProgrammaticName;
            int dot = s.LastIndexOf('.');
            return dot >= 0 ? s.Substring(dot + 1) : s;
        }

        private static CacheRequest BuildCacheRequest()
        {
            CacheRequest cr = new CacheRequest();
            cr.TreeScope = TreeScope.Element | TreeScope.Children;
            cr.TreeFilter = Automation.ControlViewCondition;
            cr.AutomationElementMode = AutomationElementMode.Full;
            cr.Add(AutomationElement.NameProperty);
            cr.Add(AutomationElement.ControlTypeProperty);
            cr.Add(AutomationElement.AutomationIdProperty);
            cr.Add(AutomationElement.ClassNameProperty);
            cr.Add(AutomationElement.BoundingRectangleProperty);
            cr.Add(AutomationElement.IsOffscreenProperty);
            cr.Add(AutomationElement.IsEnabledProperty);
            cr.Add(AutomationElement.IsInvokePatternAvailableProperty);
            cr.Add(AutomationElement.IsValuePatternAvailableProperty);
            cr.Add(AutomationElement.IsTogglePatternAvailableProperty);
            cr.Add(AutomationElement.IsSelectionItemPatternAvailableProperty);
            cr.Add(ValuePattern.ValueProperty);
            return cr;
        }

        private static string GetCachedString(AutomationElement el, AutomationProperty prop)
        {
            try
            {
                object v = el.GetCachedPropertyValue(prop, true);
                if (v != null && v != AutomationElement.NotSupported)
                {
                    return v as string ?? "";
                }
            }
            catch
            {
            }
            return "";
        }

        private static bool GetCachedBool(AutomationElement el, AutomationProperty prop)
        {
            try
            {
                object v = el.GetCachedPropertyValue(prop, true);
                if (v is bool) return (bool)v;
            }
            catch
            {
            }
            return false;
        }

        private class QueueNode
        {
            public AutomationElement Element;
            public int Depth;
            public bool HasCachedChildren;
        }

        public static List<UiElementInfo> Inspect(
            IntPtr? targetHwnd,
            string query,
            bool interactiveOnly,
            int maxDepth,
            int maxElements,
            int timeoutMs,
            out bool timedOut,
            out WindowInfo resolvedWindow,
            out long elapsedMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            timedOut = false;
            IntPtr hwnd = (targetHwnd.HasValue && targetHwnd.Value != IntPtr.Zero)
                ? targetHwnd.Value
                : NativeMethods.GetForegroundWindow();

            resolvedWindow = (hwnd != IntPtr.Zero)
                ? WindowManager.GetWindowInfo(hwnd, NativeMethods.GetForegroundWindow())
                : null;

            AutomationElement root = null;
            if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
            {
                try
                {
                    root = AutomationElement.FromHandle(hwnd);
                }
                catch
                {
                }
            }
            if (root == null)
            {
                root = AutomationElement.RootElement;
            }

            int vx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            int vy = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
            int vw = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            int vh = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

            List<UiElementInfo> collected = new List<UiElementInfo>();
            Queue<QueueNode> queue = new Queue<QueueNode>();

            CacheRequest cr = BuildCacheRequest();
            try
            {
                AutomationElement cachedRoot = root.GetUpdatedCache(cr);
                QueueNode rootNode = new QueueNode();
                rootNode.Element = cachedRoot;
                rootNode.Depth = 0;
                rootNode.HasCachedChildren = true;
                queue.Enqueue(rootNode);
            }
            catch
            {
                QueueNode rootNode = new QueueNode();
                rootNode.Element = root;
                rootNode.Depth = 0;
                rootNode.HasCachedChildren = false;
                queue.Enqueue(rootNode);
            }

            int nextId = 1;
            bool hasQuery = !string.IsNullOrEmpty(query);

            while (queue.Count > 0)
            {
                if (sw.ElapsedMilliseconds >= timeoutMs)
                {
                    timedOut = true;
                    break;
                }
                if (collected.Count >= maxElements)
                {
                    break;
                }

                QueueNode cur = queue.Dequeue();
                AutomationElement el = cur.Element;

                try
                {
                    bool skipSubtree = false;
                    if (cur.Depth > 0)
                    {
                        AutomationElement.AutomationElementInformation info = el.Cached;
                        if (info.IsOffscreen)
                        {
                            // Prune offscreen containers/rows/tabs to avoid wasted cross-process IPC calls
                            skipSubtree = true;
                        }
                        else
                        {
                            Rect r = info.BoundingRectangle;
                            if (!r.IsEmpty && !double.IsInfinity(r.Width) && !double.IsInfinity(r.Height) && r.Width >= 2 && r.Height >= 2)
                            {
                                int ex = (int)Math.Round(r.X);
                                int ey = (int)Math.Round(r.Y);
                                int ew = (int)Math.Round(r.Width);
                                int eh = (int)Math.Round(r.Height);
                                int cx = ex + ew / 2;
                                int cy = ey + eh / 2;

                                if (cx >= vx && cx < vx + vw && cy >= vy && cy < vy + vh)
                                {
                                    string ctype = ShortControlType(info.ControlType);
                                    string name = info.Name ?? "";
                                    string autoId = info.AutomationId ?? "";
                                    string cls = info.ClassName ?? "";

                                    bool canInvoke = GetCachedBool(el, AutomationElement.IsInvokePatternAvailableProperty);
                                    bool canSetValue = GetCachedBool(el, AutomationElement.IsValuePatternAvailableProperty);
                                    bool canToggle = GetCachedBool(el, AutomationElement.IsTogglePatternAvailableProperty);
                                    bool canSelect = GetCachedBool(el, AutomationElement.IsSelectionItemPatternAvailableProperty);

                                    bool include;
                                    if (!interactiveOnly)
                                    {
                                        include = true;
                                    }
                                    else if (ContainerNoiseTypes.Contains(ctype))
                                    {
                                        // Skip noisy container wrappers (e.g. Qt QWidget/QFrame) unless explicitly matched by a query and labeled
                                        include = hasQuery && (!string.IsNullOrEmpty(name) || !string.IsNullOrEmpty(autoId));
                                    }
                                    else
                                    {
                                        bool isInteractive = InteractiveTypes.Contains(ctype) || canInvoke || canToggle || canSelect || canSetValue;
                                        include = isInteractive;
                                        // Skip unlabeled decorative non-input elements
                                        if (include && string.IsNullOrEmpty(name) && string.IsNullOrEmpty(autoId))
                                        {
                                            if (ctype != "Edit" && ctype != "ComboBox" && ctype != "Slider" && ctype != "Document")
                                            {
                                                include = false;
                                            }
                                        }
                                    }

                                    if (include && hasQuery)
                                    {
                                        bool matchName = name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                                        bool matchId = autoId.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                                        bool matchType = ctype.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                                        include = matchName || matchId || matchType;
                                    }

                                    if (include)
                                    {
                                        string valText = "";
                                        if (canSetValue && (ctype == "Edit" || ctype == "ComboBox" || ctype == "Spinner"))
                                        {
                                            valText = GetCachedString(el, ValuePattern.ValueProperty);
                                            if (valText.Length > 150)
                                            {
                                                valText = valText.Substring(0, 150) + "...";
                                            }
                                        }

                                        UiElementInfo item = new UiElementInfo();
                                        item.id = nextId++;
                                        item.name = name;
                                        item.controlType = ctype;
                                        item.automationId = autoId;
                                        item.className = cls;
                                        item.value = valText;
                                        item.x = ex;
                                        item.y = ey;
                                        item.width = ew;
                                        item.height = eh;
                                        item.cx = cx;
                                        item.cy = cy;
                                        item.isEnabled = info.IsEnabled;
                                        item.canInvoke = canInvoke;
                                        item.canSetValue = canSetValue;
                                        item.canToggle = canToggle;
                                        item.LiveElement = el;
                                        collected.Add(item);

                                        if (collected.Count >= maxElements)
                                        {
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                    }

                    if (!skipSubtree && cur.Depth < maxDepth && sw.ElapsedMilliseconds < timeoutMs)
                    {
                        AutomationElement withChildren = cur.HasCachedChildren ? el : el.GetUpdatedCache(cr);
                        AutomationElementCollection children = withChildren.CachedChildren;
                        if (children != null && children.Count > 0)
                        {
                            for (int ci = 0; ci < children.Count; ci++)
                            {
                                if (sw.ElapsedMilliseconds >= timeoutMs)
                                {
                                    timedOut = true;
                                    break;
                                }
                                QueueNode cn = new QueueNode();
                                cn.Element = children[ci];
                                cn.Depth = cur.Depth + 1;
                                cn.HasCachedChildren = false;
                                queue.Enqueue(cn);
                            }
                        }
                    }
                }
                catch
                {
                    // Skip volatile or unavailable UIA elements
                }
            }

            elapsedMs = sw.ElapsedMilliseconds;

            if (!hasQuery || collected.Count > 0)
            {
                SaveCache(collected);
            }

            return collected;
        }

        private static bool TrySemanticInvoke(AutomationElement el, out string patternUsed)
        {
            patternUsed = "";
            if (el == null) return false;
            try
            {
                object pat;
                if (el.TryGetCurrentPattern(InvokePattern.Pattern, out pat))
                {
                    ((InvokePattern)pat).Invoke();
                    patternUsed = "InvokePattern";
                    return true;
                }
                if (el.TryGetCurrentPattern(TogglePattern.Pattern, out pat))
                {
                    ((TogglePattern)pat).Toggle();
                    patternUsed = "TogglePattern";
                    return true;
                }
                if (el.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pat))
                {
                    ((SelectionItemPattern)pat).Select();
                    patternUsed = "SelectionItemPattern";
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        private static AutomationElement FindLiveElement(IntPtr? targetHwnd, string name, string automationId, string controlType, int timeoutMs)
        {
            IntPtr hwnd = (targetHwnd.HasValue && targetHwnd.Value != IntPtr.Zero)
                ? targetHwnd.Value
                : NativeMethods.GetForegroundWindow();

            AutomationElement root = (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                ? AutomationElement.FromHandle(hwnd)
                : AutomationElement.RootElement;

            CacheRequest cr = BuildCacheRequest();
            Queue<QueueNode> queue = new Queue<QueueNode>();
            try
            {
                QueueNode rootNode = new QueueNode();
                rootNode.Element = root.GetUpdatedCache(cr);
                rootNode.Depth = 0;
                rootNode.HasCachedChildren = true;
                queue.Enqueue(rootNode);
            }
            catch
            {
                return null;
            }

            Stopwatch sw = Stopwatch.StartNew();

            while (queue.Count > 0 && sw.ElapsedMilliseconds < timeoutMs)
            {
                QueueNode cur = queue.Dequeue();
                AutomationElement el = cur.Element;
                try
                {
                    bool skipSubtree = false;
                    if (cur.Depth > 0)
                    {
                        AutomationElement.AutomationElementInformation info = el.Cached;
                        if (info.IsOffscreen)
                        {
                            skipSubtree = true;
                        }
                        else
                        {
                            string elName = info.Name ?? "";
                            string elId = info.AutomationId ?? "";
                            string elType = ShortControlType(info.ControlType);

                            bool ok = true;
                            if (!string.IsNullOrEmpty(name))
                            {
                                ok = ok && (elName.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
                            }
                            if (!string.IsNullOrEmpty(automationId))
                            {
                                ok = ok && string.Equals(elId, automationId, StringComparison.OrdinalIgnoreCase);
                            }
                            if (!string.IsNullOrEmpty(controlType))
                            {
                                ok = ok && string.Equals(elType, controlType, StringComparison.OrdinalIgnoreCase);
                            }

                            if (ok)
                            {
                                Rect r = info.BoundingRectangle;
                                if (!r.IsEmpty && r.Width >= 1 && r.Height >= 1)
                                {
                                    return el;
                                }
                            }
                        }
                    }

                    if (!skipSubtree && cur.Depth < 10 && sw.ElapsedMilliseconds < timeoutMs)
                    {
                        AutomationElement withChildren = cur.HasCachedChildren ? el : el.GetUpdatedCache(cr);
                        AutomationElementCollection children = withChildren.CachedChildren;
                        if (children != null)
                        {
                            for (int ci = 0; ci < children.Count && sw.ElapsedMilliseconds < timeoutMs; ci++)
                            {
                                QueueNode cn = new QueueNode();
                                cn.Element = children[ci];
                                cn.Depth = cur.Depth + 1;
                                cn.HasCachedChildren = false;
                                queue.Enqueue(cn);
                            }
                        }
                    }
                }
                catch
                {
                }
            }
            return null;
        }

        public static Dictionary<string, object> ClickElement(
            int? elementId,
            string name,
            string automationId,
            string controlType,
            IntPtr? targetHwnd,
            bool preferInvoke,
            string button,
            int clicks)
        {
            Dictionary<string, object> res = new Dictionary<string, object>();

            if (elementId.HasValue)
            {
                UiElementInfo cached = FindCachedById(elementId.Value);
                if (cached == null)
                {
                    throw new InvalidOperationException("Element id " + elementId.Value + " not found in recent UI inspection/SoM cache. Run desktop_screenshot(som=true) or desktop_ui_tree first.");
                }

                if (preferInvoke && clicks == 1 && string.Equals(button, "left", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        string patUsed;
                        if (cached.LiveElement != null && TrySemanticInvoke(cached.LiveElement, out patUsed))
                        {
                            res["ok"] = true;
                            res["method"] = patUsed;
                            res["element"] = cached.ToDict();
                            return res;
                        }
                        AutomationElement atPoint = AutomationElement.FromPoint(new Point(cached.cx, cached.cy));
                        if (TrySemanticInvoke(atPoint, out patUsed))
                        {
                            res["ok"] = true;
                            res["method"] = patUsed;
                            res["element"] = cached.ToDict();
                            return res;
                        }
                    }
                    catch
                    {
                    }
                }

                InputController.Click(cached.cx, cached.cy, button, clicks, null);
                res["ok"] = true;
                res["method"] = "mouse_click";
                res["x"] = cached.cx;
                res["y"] = cached.cy;
                res["element"] = cached.ToDict();
                return res;
            }

            if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(automationId) && string.IsNullOrEmpty(controlType))
            {
                throw new ArgumentException("Provide either elementId or at least one of name, automationId, controlType.");
            }

            AutomationElement found = FindLiveElement(targetHwnd, name, automationId, controlType, 3000);
            if (found == null)
            {
                throw new InvalidOperationException("Matching UI element not found.");
            }

            AutomationElement.AutomationElementInformation fInfo = found.Cached;
            Rect r = fInfo.BoundingRectangle;
            int cx = (int)Math.Round(r.X + r.Width / 2.0);
            int cy = (int)Math.Round(r.Y + r.Height / 2.0);

            UiElementInfo matchedDto = new UiElementInfo();
            matchedDto.id = 0;
            matchedDto.name = fInfo.Name ?? "";
            matchedDto.controlType = ShortControlType(fInfo.ControlType);
            matchedDto.automationId = fInfo.AutomationId ?? "";
            matchedDto.className = fInfo.ClassName ?? "";
            matchedDto.x = (int)Math.Round(r.X);
            matchedDto.y = (int)Math.Round(r.Y);
            matchedDto.width = (int)Math.Round(r.Width);
            matchedDto.height = (int)Math.Round(r.Height);
            matchedDto.cx = cx;
            matchedDto.cy = cy;
            matchedDto.isEnabled = fInfo.IsEnabled;

            if (preferInvoke && clicks == 1 && string.Equals(button, "left", StringComparison.OrdinalIgnoreCase))
            {
                string patUsed;
                if (TrySemanticInvoke(found, out patUsed))
                {
                    res["ok"] = true;
                    res["method"] = patUsed;
                    res["element"] = matchedDto.ToDict();
                    return res;
                }
            }

            InputController.Click(cx, cy, button, clicks, null);
            res["ok"] = true;
            res["method"] = "mouse_click";
            res["x"] = cx;
            res["y"] = cy;
            res["element"] = matchedDto.ToDict();
            return res;
        }
    }
}
