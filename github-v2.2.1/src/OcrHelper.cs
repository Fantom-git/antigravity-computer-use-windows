using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace ComputerUse
{
    internal class OcrMatch
    {
        public int id;
        public string text;
        public int x;
        public int y;
        public int width;
        public int height;
        public int cx;
        public int cy;
        public int lineIndex;

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = id;
            d["text"] = text;
            d["x"] = x;
            d["y"] = y;
            d["width"] = width;
            d["height"] = height;
            d["cx"] = cx;
            d["cy"] = cy;
            return d;
        }

        public string ToCompactLine()
        {
            string clean = (text ?? "").Replace("\r", " ").Replace("\n", " ");
            if (clean.Length > 90) clean = clean.Substring(0, 87) + "...";
            return "[" + id + "] \"" + clean + "\" (" + cx + "," + cy + ") [" + x + "," + y + "," + width + "x" + height + "]";
        }
    }

    internal static class OcrHelper
    {
        private static readonly object EngineLock = new object();
        private static OcrEngine CachedDefaultEngine = null;
        private static string CachedDefaultLanguageTag = "";
        private static bool DefaultEngineInitAttempted = false;
        private static readonly Dictionary<string, OcrEngine> EnginesByLang =
            new Dictionary<string, OcrEngine>(StringComparer.OrdinalIgnoreCase);

        public static List<string> GetInstalledLanguages()
        {
            List<string> list = new List<string>();
            try
            {
                IReadOnlyList<Language> langs = OcrEngine.AvailableRecognizerLanguages;
                if (langs != null)
                {
                    for (int i = 0; i < langs.Count; i++)
                    {
                        if (langs[i] != null && !string.IsNullOrEmpty(langs[i].LanguageTag))
                        {
                            list.Add(langs[i].LanguageTag);
                        }
                    }
                }
            }
            catch
            {
            }
            return list;
        }

        private static OcrEngine GetEngine(string requestedLang, out string languageTag)
        {
            lock (EngineLock)
            {
                if (!string.IsNullOrWhiteSpace(requestedLang))
                {
                    string req = requestedLang.Trim();
                    OcrEngine byKey;
                    if (EnginesByLang.TryGetValue(req, out byKey) && byKey != null)
                    {
                        languageTag = byKey.RecognizerLanguage != null ? byKey.RecognizerLanguage.LanguageTag : req;
                        return byKey;
                    }

                    IReadOnlyList<Language> langs = OcrEngine.AvailableRecognizerLanguages;
                    Language matched = null;
                    if (langs != null)
                    {
                        for (int i = 0; i < langs.Count; i++)
                        {
                            if (string.Equals(langs[i].LanguageTag, req, StringComparison.OrdinalIgnoreCase))
                            {
                                matched = langs[i];
                                break;
                            }
                        }
                        if (matched == null)
                        {
                            for (int i = 0; i < langs.Count; i++)
                            {
                                if (langs[i].LanguageTag.StartsWith(req, StringComparison.OrdinalIgnoreCase))
                                {
                                    matched = langs[i];
                                    break;
                                }
                            }
                        }
                    }
                    if (matched == null)
                    {
                        throw new ArgumentException("Requested OCR language '" + req + "' is not installed on Windows. Installed OCR languages: " +
                            string.Join(", ", GetInstalledLanguages().ToArray()));
                    }
                    OcrEngine created = OcrEngine.TryCreateFromLanguage(matched);
                    if (created == null)
                    {
                        throw new InvalidOperationException("Failed to initialize Windows OCR engine for language '" + matched.LanguageTag + "'.");
                    }
                    EnginesByLang[req] = created;
                    EnginesByLang[matched.LanguageTag] = created;
                    languageTag = matched.LanguageTag;
                    return created;
                }

                if (!DefaultEngineInitAttempted)
                {
                    DefaultEngineInitAttempted = true;
                    try
                    {
                        OcrEngine eng = OcrEngine.TryCreateFromUserProfileLanguages();
                        if (eng == null)
                        {
                            IReadOnlyList<Language> langs = OcrEngine.AvailableRecognizerLanguages;
                            if (langs != null && langs.Count > 0)
                            {
                                eng = OcrEngine.TryCreateFromLanguage(langs[0]);
                            }
                        }
                        if (eng != null)
                        {
                            CachedDefaultEngine = eng;
                            CachedDefaultLanguageTag = eng.RecognizerLanguage != null ? eng.RecognizerLanguage.LanguageTag : "unknown";
                            EnginesByLang[CachedDefaultLanguageTag] = eng;
                        }
                    }
                    catch
                    {
                        CachedDefaultEngine = null;
                        CachedDefaultLanguageTag = "";
                    }
                }
                languageTag = CachedDefaultLanguageTag;
                return CachedDefaultEngine;
            }
        }

        private static T WaitAsync<T>(IAsyncOperation<T> op, int timeoutMs)
        {
            using (ManualResetEventSlim mre = new ManualResetEventSlim(false))
            {
                AsyncStatus finalStatus = AsyncStatus.Started;
                op.Completed = delegate(IAsyncOperation<T> asyncInfo, AsyncStatus status)
                {
                    finalStatus = status;
                    try { mre.Set(); } catch { }
                };
                if (!mre.Wait(timeoutMs))
                {
                    try { op.Cancel(); } catch { }
                    throw new TimeoutException("Windows OCR timed out after " + timeoutMs + "ms.");
                }
                if (finalStatus == AsyncStatus.Error)
                {
                    Exception err = op.ErrorCode;
                    throw new InvalidOperationException("Windows OCR failed: " + (err != null ? err.Message : "unknown error"));
                }
                return op.GetResults();
            }
        }

        private static void ResolveCaptureBounds(
            int? monitorIndex,
            int? regionX,
            int? regionY,
            int? regionW,
            int? regionH,
            long? windowHwnd,
            string windowTitle,
            out int capX,
            out int capY,
            out int capW,
            out int capH,
            out WindowInfo targetWin)
        {
            capX = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            capY = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
            capW = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            capH = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
            targetWin = null;

            if (windowHwnd.HasValue || !string.IsNullOrEmpty(windowTitle))
            {
                targetWin = WindowManager.FindWindow(windowHwnd, windowTitle, null);
                if (targetWin == null)
                {
                    throw new InvalidOperationException("Target window for OCR not found.");
                }
                if (targetWin.width <= 0 || targetWin.height <= 0)
                {
                    throw new InvalidOperationException("Target window has zero bounds (may be minimized).");
                }
                capX = targetWin.x;
                capY = targetWin.y;
                capW = targetWin.width;
                capH = targetWin.height;
            }
            else if (regionX.HasValue && regionY.HasValue && regionW.HasValue && regionH.HasValue)
            {
                if (regionW.Value <= 0 || regionH.Value <= 0)
                {
                    throw new ArgumentException("Region width and height must be positive.");
                }
                capX = regionX.Value;
                capY = regionY.Value;
                capW = regionW.Value;
                capH = regionH.Value;
            }
            else if (monitorIndex.HasValue)
            {
                Screen[] screens = Screen.AllScreens;
                if (monitorIndex.Value < 0 || monitorIndex.Value >= screens.Length)
                {
                    throw new ArgumentException("Monitor index out of range.");
                }
                Rectangle b = screens[monitorIndex.Value].Bounds;
                capX = b.X;
                capY = b.Y;
                capW = b.Width;
                capH = b.Height;
            }
        }

        public static List<OcrMatch> Scan(
            int? monitorIndex,
            int? regionX,
            int? regionY,
            int? regionW,
            int? regionH,
            long? windowHwnd,
            string windowTitle,
            string query,
            bool wordLevel,
            int maxResults,
            out WindowInfo resolvedWindow,
            out string languageTag,
            out long elapsedMs)
        {
            return Scan(
                monitorIndex, regionX, regionY, regionW, regionH,
                windowHwnd, windowTitle, query, wordLevel, maxResults,
                1.0, null,
                out resolvedWindow, out languageTag, out elapsedMs);
        }

        public static List<OcrMatch> Scan(
            int? monitorIndex,
            int? regionX,
            int? regionY,
            int? regionW,
            int? regionH,
            long? windowHwnd,
            string windowTitle,
            string query,
            bool wordLevel,
            int maxResults,
            double scale,
            string requestedLang,
            out WindowInfo resolvedWindow,
            out string languageTag,
            out long elapsedMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            OcrEngine engine = GetEngine(requestedLang, out languageTag);
            if (engine == null)
            {
                throw new InvalidOperationException("Windows OCR engine is unavailable (no OCR language packs installed).");
            }

            int capX, capY, capW, capH;
            ResolveCaptureBounds(monitorIndex, regionX, regionY, regionW, regionH, windowHwnd, windowTitle,
                out capX, out capY, out capW, out capH, out resolvedWindow);

            if (maxResults <= 0) maxResults = 150;

            double effScale = scale;
            if (effScale <= 0.0)
            {
                // Auto 2x upscale on smaller regions/dialogs for crisp 8-10pt font recognition
                effScale = (capW <= 900 && capH <= 600) ? 2.0 : 1.0;
            }
            if (effScale < 1.0) effScale = 1.0;
            if (effScale > 3.0) effScale = 3.0;
            double maxPixels = 4500000.0;
            if ((double)capW * effScale * (double)capH * effScale > maxPixels)
            {
                effScale = Math.Max(1.0, Math.Sqrt(maxPixels / Math.Max(1.0, (double)capW * (double)capH)));
            }

            int workW = Math.Max(1, (int)Math.Round(capW * effScale));
            int workH = Math.Max(1, (int)Math.Round(capH * effScale));
            bool doUpscale = (workW != capW || workH != capH);

            OcrResult ocrRes;
            using (Bitmap rawBmp = new Bitmap(capW, capH, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(rawBmp))
                {
                    bool hidOverlay = SafetyOverlayController.TemporarilyHideForCapture();
                    try
                    {
                        g.CopyFromScreen(capX, capY, 0, 0, new System.Drawing.Size(capW, capH), CopyPixelOperation.SourceCopy);
                    }
                    finally
                    {
                        SafetyOverlayController.RestoreAfterCapture(hidOverlay);
                    }
                }

                Bitmap workBmp = rawBmp;
                if (doUpscale)
                {
                    workBmp = new Bitmap(workW, workH, PixelFormat.Format32bppPArgb);
                    using (Graphics sg = Graphics.FromImage(workBmp))
                    {
                        sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        sg.DrawImage(rawBmp, 0, 0, workW, workH);
                    }
                }

                try
                {
                    BitmapData data = workBmp.LockBits(new Rectangle(0, 0, workW, workH), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                    byte[] pixels = new byte[workW * workH * 4];
                    try
                    {
                        int rowBytes = workW * 4;
                        if (data.Stride == rowBytes)
                        {
                            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                        }
                        else
                        {
                            for (int row = 0; row < workH; row++)
                            {
                                IntPtr srcRow = new IntPtr(data.Scan0.ToInt64() + (long)row * data.Stride);
                                Marshal.Copy(srcRow, pixels, row * rowBytes, rowBytes);
                            }
                        }
                    }
                    finally
                    {
                        workBmp.UnlockBits(data);
                    }

                    IBuffer buf;
                    using (DataWriter dw = new DataWriter())
                    {
                        dw.WriteBytes(pixels);
                        buf = dw.DetachBuffer();
                    }
                    using (SoftwareBitmap sb = SoftwareBitmap.CreateCopyFromBuffer(
                        buf,
                        BitmapPixelFormat.Bgra8,
                        workW,
                        workH,
                        BitmapAlphaMode.Premultiplied))
                    {
                        ocrRes = WaitAsync<OcrResult>(engine.RecognizeAsync(sb), 10000);
                    }
                }
                finally
                {
                    if (doUpscale && workBmp != null)
                    {
                        workBmp.Dispose();
                    }
                }
            }

            double invScale = 1.0 / effScale;

            List<OcrMatch> matches = new List<OcrMatch>();
            bool hasQuery = !string.IsNullOrEmpty(query);
            string qNorm = hasQuery ? query.Trim() : "";
            int nextId = 1;

            if (ocrRes != null && ocrRes.Lines != null)
            {
                for (int li = 0; li < ocrRes.Lines.Count; li++)
                {
                    OcrLine line = ocrRes.Lines[li];
                    IReadOnlyList<OcrWord> words = line.Words;
                    if (words == null || words.Count == 0) continue;

                    if (hasQuery)
                    {
                        // Build joined line string with exact character spans per word so multi-word queries
                        // return the exact tight bounding box of the matching words.
                        StringBuilder lineSb = new StringBuilder();
                        int[] wordStart = new int[words.Count];
                        int[] wordEnd = new int[words.Count];
                        for (int wi = 0; wi < words.Count; wi++)
                        {
                            if (wi > 0) lineSb.Append(' ');
                            wordStart[wi] = lineSb.Length;
                            lineSb.Append(words[wi].Text);
                            wordEnd[wi] = lineSb.Length;
                        }

                        string fullLine = lineSb.ToString();
                        int searchPos = 0;
                        while (searchPos < fullLine.Length && matches.Count < maxResults)
                        {
                            int idx = fullLine.IndexOf(qNorm, searchPos, StringComparison.OrdinalIgnoreCase);
                            if (idx < 0) break;
                            int matchEnd = idx + qNorm.Length;

                            double minX = double.MaxValue, minY = double.MaxValue;
                            double maxX = double.MinValue, maxY = double.MinValue;
                            bool anyWord = false;
                            for (int wi = 0; wi < words.Count; wi++)
                            {
                                if (wordEnd[wi] > idx && wordStart[wi] < matchEnd)
                                {
                                    Windows.Foundation.Rect r = words[wi].BoundingRect;
                                    if (r.X < minX) minX = r.X;
                                    if (r.Y < minY) minY = r.Y;
                                    if (r.X + r.Width > maxX) maxX = r.X + r.Width;
                                    if (r.Y + r.Height > maxY) maxY = r.Y + r.Height;
                                    anyWord = true;
                                }
                            }

                            if (anyWord)
                            {
                                int mx = capX + (int)Math.Round(minX * invScale);
                                int my = capY + (int)Math.Round(minY * invScale);
                                int mw = Math.Max(1, (int)Math.Round((maxX - minX) * invScale));
                                int mh = Math.Max(1, (int)Math.Round((maxY - minY) * invScale));
                                OcrMatch m = new OcrMatch();
                                m.id = nextId++;
                                m.text = fullLine.Substring(idx, qNorm.Length);
                                m.x = mx;
                                m.y = my;
                                m.width = mw;
                                m.height = mh;
                                m.cx = mx + mw / 2;
                                m.cy = my + mh / 2;
                                m.lineIndex = li;
                                matches.Add(m);
                            }

                            searchPos = matchEnd;
                        }
                    }
                    else if (wordLevel)
                    {
                        for (int wi = 0; wi < words.Count && matches.Count < maxResults; wi++)
                        {
                            OcrWord w = words[wi];
                            Windows.Foundation.Rect r = w.BoundingRect;
                            int mx = capX + (int)Math.Round(r.X * invScale);
                            int my = capY + (int)Math.Round(r.Y * invScale);
                            int mw = Math.Max(1, (int)Math.Round(r.Width * invScale));
                            int mh = Math.Max(1, (int)Math.Round(r.Height * invScale));
                            OcrMatch m = new OcrMatch();
                            m.id = nextId++;
                            m.text = w.Text;
                            m.x = mx;
                            m.y = my;
                            m.width = mw;
                            m.height = mh;
                            m.cx = mx + mw / 2;
                            m.cy = my + mh / 2;
                            m.lineIndex = li;
                            matches.Add(m);
                        }
                    }
                    else
                    {
                        if (matches.Count >= maxResults) break;
                        double minX = double.MaxValue, minY = double.MaxValue;
                        double maxX = double.MinValue, maxY = double.MinValue;
                        for (int wi = 0; wi < words.Count; wi++)
                        {
                            Windows.Foundation.Rect r = words[wi].BoundingRect;
                            if (r.X < minX) minX = r.X;
                            if (r.Y < minY) minY = r.Y;
                            if (r.X + r.Width > maxX) maxX = r.X + r.Width;
                            if (r.Y + r.Height > maxY) maxY = r.Y + r.Height;
                        }
                        int mx = capX + (int)Math.Round(minX * invScale);
                        int my = capY + (int)Math.Round(minY * invScale);
                        int mw = Math.Max(1, (int)Math.Round((maxX - minX) * invScale));
                        int mh = Math.Max(1, (int)Math.Round((maxY - minY) * invScale));
                        OcrMatch m = new OcrMatch();
                        m.id = nextId++;
                        m.text = line.Text;
                        m.x = mx;
                        m.y = my;
                        m.width = mw;
                        m.height = mh;
                        m.cx = mx + mw / 2;
                        m.cy = my + mh / 2;
                        m.lineIndex = li;
                        matches.Add(m);
                    }
                }
            }

            // Sort top-to-bottom (quantized by 8px rows), then left-to-right, and renumber IDs cleanly
            matches.Sort(delegate(OcrMatch a, OcrMatch b)
            {
                int rowA = a.y / 8;
                int rowB = b.y / 8;
                if (rowA != rowB) return rowA.CompareTo(rowB);
                return a.x.CompareTo(b.x);
            });
            for (int i = 0; i < matches.Count; i++)
            {
                matches[i].id = i + 1;
            }

            elapsedMs = sw.ElapsedMilliseconds;
            return matches;
        }

        public static string FormatCompactTable(List<OcrMatch> matches)
        {
            if (matches == null || matches.Count == 0)
            {
                return "(no OCR text found)";
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < matches.Count; i++)
            {
                if (i > 0) sb.Append("\n");
                sb.Append(matches[i].ToCompactLine());
            }
            return sb.ToString();
        }

        public static Dictionary<string, object> ClickText(
            string text,
            long? windowHwnd,
            string windowTitle,
            int? regionX,
            int? regionY,
            int? regionW,
            int? regionH,
            int occurrence,
            int offsetX,
            int offsetY,
            string button,
            int clicks,
            bool ensureFocus)
        {
            return ClickText(
                text, windowHwnd, windowTitle, regionX, regionY, regionW, regionH,
                occurrence, offsetX, offsetY, button, clicks, ensureFocus, 1.0, null);
        }

        public static Dictionary<string, object> ClickText(
            string text,
            long? windowHwnd,
            string windowTitle,
            int? regionX,
            int? regionY,
            int? regionW,
            int? regionH,
            int occurrence,
            int offsetX,
            int offsetY,
            string button,
            int clicks,
            bool ensureFocus,
            double scale,
            string requestedLang)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new ArgumentException("desktop_click_text requires non-empty 'text'.");
            }

            if (ensureFocus && (windowHwnd.HasValue || !string.IsNullOrEmpty(windowTitle)))
            {
                WindowInfo wi = WindowManager.FindWindow(windowHwnd, windowTitle, null);
                if (wi != null)
                {
                    WindowManager.FocusWindow(new IntPtr(wi.hwnd));
                    Thread.Sleep(50);
                }
            }

            WindowInfo resolvedWin;
            string lang;
            long ocrMs;
            List<OcrMatch> matches = Scan(
                null, regionX, regionY, regionW, regionH,
                windowHwnd, windowTitle,
                text, false, 100,
                scale, requestedLang,
                out resolvedWin, out lang, out ocrMs);

            if (matches.Count == 0)
            {
                throw new InvalidOperationException("OCR text '" + text + "' not found on screen (scanned in " + ocrMs + "ms).");
            }

            int idx;
            if (occurrence < 0)
            {
                idx = matches.Count + occurrence;
            }
            else if (occurrence == 0)
            {
                idx = 0;
            }
            else
            {
                idx = occurrence - 1;
            }
            if (idx < 0 || idx >= matches.Count)
            {
                throw new ArgumentOutOfRangeException("occurrence", "Requested occurrence " + occurrence + " out of " + matches.Count + " matches for '" + text + "'.");
            }

            OcrMatch chosen = matches[idx];
            int tx = chosen.cx + offsetX;
            int ty = chosen.cy + offsetY;
            InputController.Click(tx, ty, button, clicks, null);

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["query"] = text;
            res["matchedText"] = chosen.text;
            res["occurrence"] = idx + 1;
            res["totalMatches"] = matches.Count;
            res["x"] = tx;
            res["y"] = ty;
            res["clicks"] = clicks;
            res["button"] = string.IsNullOrEmpty(button) ? "left" : button.ToLowerInvariant();
            res["ocrElapsedMs"] = ocrMs;
            res["match"] = chosen.ToDict();
            return res;
        }
    }
}
