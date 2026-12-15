using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace ComputerUse
{
    internal class CaptureResult
    {
        public byte[] ImageBytes;
        public string MimeType;
        public string Format;
        public string SavedPath;
        public Dictionary<string, object> Metadata;
        public string CompactElementsText;
    }

    internal static class ScreenCapture
    {
        private static ImageCodecInfo GetEncoder(ImageFormat format)
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            foreach (ImageCodecInfo codec in codecs)
            {
                if (codec.FormatID == format.Guid)
                {
                    return codec;
                }
            }
            return null;
        }

        private static void DrawCoordinateGrid(Graphics g, int originX, int originY, int width, int height, int step)
        {
            if (step < 40) step = 100;

            using (Pen linePen = new Pen(Color.FromArgb(130, 0, 210, 255), 1f))
            using (Pen subPen = new Pen(Color.FromArgb(55, 255, 255, 255), 1f))
            using (Font labelFont = new Font("Consolas", 9f, FontStyle.Bold))
            using (Font innerFont = new Font("Consolas", 7.5f, FontStyle.Bold))
            using (Brush bgBrush = new SolidBrush(Color.FromArgb(215, 15, 23, 42)))
            using (Brush innerBgBrush = new SolidBrush(Color.FromArgb(175, 15, 23, 42)))
            using (Brush textBrush = new SolidBrush(Color.FromArgb(255, 56, 189, 248)))
            using (Brush innerTextBrush = new SolidBrush(Color.FromArgb(235, 250, 204, 21)))
            {
                if (step >= 100)
                {
                    int half = step / 2;
                    for (int px = ((originX + half - 1) / half) * half; px < originX + width; px += half)
                    {
                        if (px % step == 0) continue;
                        int lx = px - originX;
                        g.DrawLine(subPen, lx, 0, lx, height);
                    }
                    for (int py = ((originY + half - 1) / half) * half; py < originY + height; py += half)
                    {
                        if (py % step == 0) continue;
                        int ly = py - originY;
                        g.DrawLine(subPen, 0, ly, width, ly);
                    }
                }

                int firstX = ((originX + step - 1) / step) * step;
                for (int px = firstX; px < originX + width; px += step)
                {
                    int lx = px - originX;
                    g.DrawLine(linePen, lx, 0, lx, height);
                    string lbl = px.ToString();
                    SizeF sz = g.MeasureString(lbl, labelFont);
                    int boxX = Math.Max(0, Math.Min(width - (int)sz.Width - 4, lx + 2));
                    // Top edge label
                    g.FillRectangle(bgBrush, boxX, 2, sz.Width + 2, sz.Height);
                    g.DrawString(lbl, labelFont, textBrush, boxX + 1, 2);
                    // Bottom edge label
                    int botY = Math.Max(0, height - (int)sz.Height - 2);
                    g.FillRectangle(bgBrush, boxX, botY, sz.Width + 2, sz.Height);
                    g.DrawString(lbl, labelFont, textBrush, boxX + 1, botY);
                }

                int firstY = ((originY + step - 1) / step) * step;
                for (int py = firstY; py < originY + height; py += step)
                {
                    int ly = py - originY;
                    g.DrawLine(linePen, 0, ly, width, ly);
                    string lbl = py.ToString();
                    SizeF sz = g.MeasureString(lbl, labelFont);
                    int boxY = Math.Max(0, Math.Min(height - (int)sz.Height - 2, ly + 2));
                    // Left edge label
                    g.FillRectangle(bgBrush, 2, boxY, sz.Width + 2, sz.Height);
                    g.DrawString(lbl, labelFont, textBrush, 3, boxY);
                    // Right edge label
                    int rightX = Math.Max(0, width - (int)sz.Width - 4);
                    g.FillRectangle(bgBrush, rightX, boxY, sz.Width + 2, sz.Height);
                    g.DrawString(lbl, labelFont, textBrush, rightX + 1, boxY);
                }

                // Interior intersection pills every 2*step so coordinates can be read locally anywhere on screen
                int innerStep = step * 2;
                int innerFirstX = ((originX + innerStep - 1) / innerStep) * innerStep;
                int innerFirstY = ((originY + innerStep - 1) / innerStep) * innerStep;
                for (int py = innerFirstY; py < originY + height - 30; py += innerStep)
                {
                    int ly = py - originY;
                    if (ly < 30) continue;
                    for (int px = innerFirstX; px < originX + width - 60; px += innerStep)
                    {
                        int lx = px - originX;
                        if (lx < 45) continue;
                        string tag = px + "," + py;
                        SizeF isz = g.MeasureString(tag, innerFont);
                        g.FillRectangle(innerBgBrush, lx + 2, ly + 2, isz.Width, isz.Height - 1);
                        g.DrawString(tag, innerFont, innerTextBrush, lx + 2, ly + 2);
                    }
                }
            }
        }

        public static byte[] CaptureLumaSample(int capX, int capY, int capW, int capH)
        {
            const int sw = 48;
            const int sh = 27;

            // Inset past the 8px glowing border and 32px top-center status pill so pulsing opacity
            // never triggers false motion diffs during desktop_wait(waitForChange/waitUntilStable).
            int sx = capX;
            int sy = capY;
            int sW = capW;
            int sH = capH;
            if (sW >= 320 && sH >= 200)
            {
                sx += 12;
                sy += 46;
                sW -= 24;
                sH -= 58;
            }

            using (Bitmap full = new Bitmap(sW, sH, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(full))
                {
                    g.CopyFromScreen(sx, sy, 0, 0, new Size(sW, sH), CopyPixelOperation.SourceCopy);
                }
                using (Bitmap small = new Bitmap(sw, sh, PixelFormat.Format24bppRgb))
                {
                    using (Graphics sg = Graphics.FromImage(small))
                    {
                        sg.InterpolationMode = InterpolationMode.Low;
                        sg.DrawImage(full, 0, 0, sw, sh);
                    }
                    BitmapData bd = small.LockBits(new Rectangle(0, 0, sw, sh), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                    byte[] luma = new byte[sw * sh];
                    try
                    {
                        byte[] rowBuf = new byte[bd.Stride];
                        for (int y = 0; y < sh; y++)
                        {
                            System.Runtime.InteropServices.Marshal.Copy(
                                new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), rowBuf, 0, rowBuf.Length);
                            for (int x = 0; x < sw; x++)
                            {
                                int idx = x * 3;
                                int b = rowBuf[idx];
                                int gr = rowBuf[idx + 1];
                                int r = rowBuf[idx + 2];
                                luma[y * sw + x] = (byte)((r * 77 + gr * 150 + b * 29) >> 8);
                            }
                        }
                    }
                    finally
                    {
                        small.UnlockBits(bd);
                    }
                    return luma;
                }
            }
        }

        public static double ComputeMeanAbsDiff(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length || a.Length == 0) return 255.0;
            long sum = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int d = a[i] - b[i];
                sum += (d < 0 ? -d : d);
            }
            return (double)sum / (double)a.Length;
        }

        private static void DrawSomOverlays(Graphics g, List<UiElementInfo> elements, int originX, int originY, int width, int height)
        {
            if (elements == null || elements.Count == 0) return;

            Color[] palette = new Color[]
            {
                Color.FromArgb(220, 239, 68, 68),
                Color.FromArgb(220, 34, 197, 94),
                Color.FromArgb(220, 59, 130, 246),
                Color.FromArgb(220, 245, 158, 11),
                Color.FromArgb(220, 168, 85, 247),
                Color.FromArgb(220, 20, 184, 166)
            };

            using (Font badgeFont = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            using (Brush badgeBg = new SolidBrush(Color.FromArgb(230, 15, 23, 42)))
            using (Brush badgeFg = new SolidBrush(Color.White))
            {
                foreach (UiElementInfo el in elements)
                {
                    int rx = el.x - originX;
                    int ry = el.y - originY;
                    int rw = el.width;
                    int rh = el.height;

                    if (rx + rw < 0 || ry + rh < 0 || rx >= width || ry >= height)
                    {
                        continue;
                    }

                    Color c = palette[(el.id - 1) % palette.Length];
                    using (Pen boxPen = new Pen(c, 2f))
                    {
                        int drawX = Math.Max(0, rx);
                        int drawY = Math.Max(0, ry);
                        int drawW = Math.Min(width - drawX - 1, rw - (drawX - rx));
                        int drawH = Math.Min(height - drawY - 1, rh - (drawY - ry));
                        if (drawW > 1 && drawH > 1)
                        {
                            g.DrawRectangle(boxPen, drawX, drawY, drawW, drawH);
                        }
                    }

                    string tag = el.id.ToString();
                    SizeF tsz = g.MeasureString(tag, badgeFont);
                    int bw = (int)Math.Ceiling(tsz.Width) + 4;
                    int bh = (int)Math.Ceiling(tsz.Height);
                    int bx = Math.Max(0, Math.Min(width - bw, rx));
                    int by = (ry - bh >= 0) ? (ry - bh) : Math.Max(0, Math.Min(height - bh, ry));

                    g.FillRectangle(badgeBg, bx, by, bw, bh);
                    using (Pen borderPen = new Pen(c, 1.5f))
                    {
                        g.DrawRectangle(borderPen, bx, by, bw, bh);
                    }
                    g.DrawString(tag, badgeFont, badgeFg, bx + 2, by);
                }
            }
        }

        private static void DrawCursorMarker(Graphics g, int originX, int originY, int width, int height)
        {
            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;
            int cx = pt.X - originX;
            int cy = pt.Y - originY;
            if (cx < 0 || cy < 0 || cx >= width || cy >= height) return;

            using (Pen outerPen = new Pen(Color.White, 3f))
            using (Pen innerPen = new Pen(Color.Red, 1.5f))
            {
                g.DrawEllipse(outerPen, cx - 7, cy - 7, 14, 14);
                g.DrawLine(outerPen, cx - 11, cy, cx + 11, cy);
                g.DrawLine(outerPen, cx, cy - 11, cx, cy + 11);

                g.DrawEllipse(innerPen, cx - 7, cy - 7, 14, 14);
                g.DrawLine(innerPen, cx - 11, cy, cx + 11, cy);
                g.DrawLine(innerPen, cx, cy - 11, cx, cy + 11);
            }
        }

        public static CaptureResult Capture(
            int? monitorIndex,
            int? regionX,
            int? regionY,
            int? regionW,
            int? regionH,
            long? windowHwnd,
            string windowTitle,
            bool som,
            bool grid,
            int gridStep,
            bool showCursor,
            int maxWidth,
            string format,
            int quality,
            string savePath,
            int somMaxElements,
            bool compactElements)
        {
            int capX = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            int capY = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
            int capW = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            int capH = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
            string targetMode = "virtual_desktop";
            WindowInfo targetWin = null;

            if (windowHwnd.HasValue || !string.IsNullOrEmpty(windowTitle))
            {
                targetWin = WindowManager.FindWindow(windowHwnd, windowTitle, null);
                if (targetWin == null)
                {
                    throw new InvalidOperationException("Target window for screenshot not found.");
                }
                if (targetWin.width <= 0 || targetWin.height <= 0)
                {
                    throw new InvalidOperationException("Target window has zero bounds (may be minimized).");
                }
                capX = targetWin.x;
                capY = targetWin.y;
                capW = targetWin.width;
                capH = targetWin.height;
                targetMode = "window";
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
                targetMode = "region";
            }
            else if (monitorIndex.HasValue)
            {
                Screen[] screens = Screen.AllScreens;
                if (monitorIndex.Value < 0 || monitorIndex.Value >= screens.Length)
                {
                    throw new ArgumentException("Monitor index out of range (0.." + (screens.Length - 1) + ").");
                }
                Rectangle b = screens[monitorIndex.Value].Bounds;
                capX = b.X;
                capY = b.Y;
                capW = b.Width;
                capH = b.Height;
                targetMode = "monitor";
            }

            List<UiElementInfo> somElements = null;
            bool somTimedOut = false;
            WindowInfo somWindow = null;
            long somElapsedMs = 0;

            if (som)
            {
                IntPtr? somHwnd = (targetWin != null) ? (IntPtr?)new IntPtr(targetWin.hwnd) : null;
                somElements = UiAutomationHelper.Inspect(
                    somHwnd,
                    null,
                    true,
                    8,
                    somMaxElements > 0 ? somMaxElements : 80,
                    2000,
                    out somTimedOut,
                    out somWindow,
                    out somElapsedMs);
            }

            Bitmap bmp = new Bitmap(capW, capH, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    bool hidOverlay = SafetyOverlayController.TemporarilyHideForCapture();
                    try
                    {
                        g.CopyFromScreen(capX, capY, 0, 0, new Size(capW, capH), CopyPixelOperation.SourceCopy);
                    }
                    finally
                    {
                        SafetyOverlayController.RestoreAfterCapture(hidOverlay);
                    }
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                    if (grid)
                    {
                        DrawCoordinateGrid(g, capX, capY, capW, capH, gridStep > 0 ? gridStep : 100);
                    }
                    if (som && somElements != null)
                    {
                        DrawSomOverlays(g, somElements, capX, capY, capW, capH);
                    }
                    if (showCursor)
                    {
                        DrawCursorMarker(g, capX, capY, capW, capH);
                    }
                }

                Bitmap outputBmp = bmp;
                bool resized = false;
                if (maxWidth > 0 && capW > maxWidth)
                {
                    int outW = maxWidth;
                    int outH = Math.Max(1, (int)Math.Round((double)capH * ((double)outW / (double)capW)));
                    Bitmap scaled = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
                    using (Graphics sg = Graphics.FromImage(scaled))
                    {
                        sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        sg.SmoothingMode = SmoothingMode.HighQuality;
                        sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        sg.DrawImage(bmp, 0, 0, outW, outH);
                    }
                    outputBmp = scaled;
                    resized = true;
                }

                try
                {
                    string fmt = string.IsNullOrEmpty(format) ? "jpeg" : format.Trim().ToLowerInvariant();
                    if (fmt == "jpg") fmt = "jpeg";

                    byte[] bytes;
                    string mime;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        if (fmt == "png")
                        {
                            outputBmp.Save(ms, ImageFormat.Png);
                            mime = "image/png";
                        }
                        else
                        {
                            fmt = "jpeg";
                            ImageCodecInfo jpgEncoder = GetEncoder(ImageFormat.Jpeg);
                            EncoderParameters eps = new EncoderParameters(1);
                            long q = (quality >= 10 && quality <= 100) ? quality : 75;
                            eps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, q);
                            outputBmp.Save(ms, jpgEncoder, eps);
                            mime = "image/jpeg";
                        }
                        bytes = ms.ToArray();
                    }

                    string writtenPath = null;
                    if (!string.IsNullOrEmpty(savePath))
                    {
                        string dir = Path.GetDirectoryName(savePath);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        {
                            Directory.CreateDirectory(dir);
                        }
                        File.WriteAllBytes(savePath, bytes);
                        writtenPath = Path.GetFullPath(savePath);
                    }

                    NativeMethods.POINT cursorPt;
                    NativeMethods.GetCursorPos(out cursorPt);

                    Dictionary<string, object> meta = new Dictionary<string, object>();
                    meta["ok"] = true;
                    meta["mode"] = targetMode;
                    meta["originX"] = capX;
                    meta["originY"] = capY;
                    meta["captureWidth"] = capW;
                    meta["captureHeight"] = capH;
                    meta["imageWidth"] = outputBmp.Width;
                    meta["imageHeight"] = outputBmp.Height;
                    meta["scaleX"] = (double)capW / (double)outputBmp.Width;
                    meta["scaleY"] = (double)capH / (double)outputBmp.Height;
                    meta["format"] = fmt;
                    meta["byteSize"] = bytes.Length;
                    meta["grid"] = grid;
                    meta["som"] = som;
                    meta["cursorX"] = cursorPt.X;
                    meta["cursorY"] = cursorPt.Y;
                    if (!string.IsNullOrEmpty(writtenPath))
                    {
                        meta["path"] = writtenPath;
                    }
                    if (targetWin != null)
                    {
                        meta["window"] = targetWin.ToDict();
                    }

                    string compactText = null;
                    if (som && somElements != null)
                    {
                        meta["somTimedOut"] = somTimedOut;
                        meta["somElapsedMs"] = somElapsedMs;
                        meta["elementCount"] = somElements.Count;
                        if (somWindow != null)
                        {
                            meta["somWindowTitle"] = somWindow.title;
                            meta["somWindowHwnd"] = somWindow.hwnd;
                        }
                        if (compactElements)
                        {
                            compactText = UiAutomationHelper.FormatCompactTable(somElements);
                        }
                        else
                        {
                            List<object> elList = new List<object>();
                            foreach (UiElementInfo el in somElements)
                            {
                                elList.Add(el.ToDict());
                            }
                            meta["elements"] = elList;
                        }
                    }

                    CaptureResult result = new CaptureResult();
                    result.ImageBytes = bytes;
                    result.MimeType = mime;
                    result.Format = fmt;
                    result.SavedPath = writtenPath;
                    result.Metadata = meta;
                    result.CompactElementsText = compactText;
                    return result;
                }
                finally
                {
                    if (resized && outputBmp != null)
                    {
                        outputBmp.Dispose();
                    }
                }
            }
            finally
            {
                bmp.Dispose();
            }
        }
    }
}
