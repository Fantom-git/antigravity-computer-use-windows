using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ComputerUse
{
    internal enum OverlayVisualState
    {
        Hidden,
        Active,
        Paused,
        Stopped
    }

    internal class BorderOverlayForm : Form
    {
        private const int BorderThickness = 8;
        private Color _borderColor = Color.FromArgb(0, 212, 255);

        public BorderOverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = _borderColor;
            Opacity = 0.85;
            UpdateBoundsToScreen(Screen.PrimaryScreen);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_TOPMOST
                            | NativeMethods.WS_EX_TOOLWINDOW
                            | NativeMethods.WS_EX_NOACTIVATE
                            | NativeMethods.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
        }

        public void ApplyCaptureExclusion(bool exclude)
        {
            if (!IsHandleCreated) return;
            try
            {
                NativeMethods.SetWindowDisplayAffinity(
                    Handle,
                    exclude ? NativeMethods.WDA_EXCLUDEFROMCAPTURE : NativeMethods.WDA_NONE);
            }
            catch
            {
            }
        }

        public void UpdateBoundsToScreen(Screen targetScreen)
        {
            Screen scr = targetScreen ?? Screen.PrimaryScreen;
            Rectangle b = scr != null
                ? scr.Bounds
                : new Rectangle(0, 0,
                    NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN),
                    NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN));

            if (Bounds == b && Region != null) return;
            Bounds = b;
            Region outer = new Region(new Rectangle(0, 0, b.Width, b.Height));
            outer.Exclude(new Rectangle(
                BorderThickness,
                BorderThickness,
                Math.Max(1, b.Width - BorderThickness * 2),
                Math.Max(1, b.Height - BorderThickness * 2)));
            Region = outer;
        }

        public void SetColor(Color c)
        {
            if (_borderColor != c)
            {
                _borderColor = c;
                BackColor = c;
                Invalidate();
            }
        }
    }

    internal class StatusPillForm : Form
    {
        private Color _accent = Color.FromArgb(0, 212, 255);
        private string _statusText = "Computer Use Active · 3×ESC to STOP";
        private Rectangle _stopBtnRect;
        private bool _showStopBtn = true;
        private readonly Action _onStopClicked;

        private Screen _currentScreen;

        public StatusPillForm(Action onStopClicked)
        {
            _onStopClicked = onStopClicked;
            _currentScreen = Screen.PrimaryScreen;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(15, 23, 42);
            Opacity = 0.92;
            Cursor = Cursors.Arrow;
            Size = new Size(340, 32);
            RepositionTopCenter(_currentScreen);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_TOPMOST
                            | NativeMethods.WS_EX_TOOLWINDOW
                            | NativeMethods.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyRoundedRegion();
        }

        private void ApplyRoundedRegion()
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                int r = 14;
                int w = Width;
                int h = Height;
                path.AddArc(0, 0, r, r, 180, 90);
                path.AddArc(w - r, 0, r, r, 270, 90);
                path.AddArc(w - r, h - r, r, r, 0, 90);
                path.AddArc(0, h - r, r, r, 90, 90);
                path.CloseFigure();
                Region = new Region(path);
            }
        }

        public void ApplyCaptureExclusion(bool exclude)
        {
            if (!IsHandleCreated) return;
            try
            {
                NativeMethods.SetWindowDisplayAffinity(
                    Handle,
                    exclude ? NativeMethods.WDA_EXCLUDEFROMCAPTURE : NativeMethods.WDA_NONE);
            }
            catch
            {
            }
        }

        public void RepositionTopCenter(Screen targetScreen)
        {
            if (targetScreen != null) _currentScreen = targetScreen;
            Screen scr = _currentScreen ?? Screen.PrimaryScreen;
            Rectangle b = scr != null
                ? scr.Bounds
                : new Rectangle(0, 0, 1366, 768);
            Location = new Point(b.X + (b.Width - Width) / 2, b.Y + 8);
        }

        public void UpdateStatus(Color accent, string text, bool showStopButton)
        {
            _accent = accent;
            _statusText = text ?? "";
            _showStopBtn = showStopButton;

            using (Graphics g = CreateGraphics())
            using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
            {
                SizeF sz = g.MeasureString(_statusText, f);
                int desiredW = Math.Max(220, Math.Min(540, (int)Math.Ceiling(sz.Width) + (showStopButton ? 102 : 42)));
                if (Math.Abs(Width - desiredW) > 6)
                {
                    Width = desiredW;
                    ApplyRoundedRegion();
                    RepositionTopCenter(_currentScreen);
                }
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // Dark pill background + colored border
            using (Brush bg = new SolidBrush(Color.FromArgb(15, 23, 42)))
            {
                g.FillRectangle(bg, 0, 0, Width, Height);
            }
            using (Pen borderPen = new Pen(_accent, 2f))
            {
                g.DrawRectangle(borderPen, 1, 1, Width - 3, Height - 3);
            }

            // Status indicator dot
            using (Brush dotBrush = new SolidBrush(_accent))
            {
                g.FillEllipse(dotBrush, 12, 11, 10, 10);
            }

            // Status text
            using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (Brush txtBrush = new SolidBrush(Color.FromArgb(241, 245, 249)))
            {
                g.DrawString(_statusText, f, txtBrush, 28, 7);
            }

            // Clickable red STOP button
            if (_showStopBtn)
            {
                _stopBtnRect = new Rectangle(Width - 62, 5, 52, 22);
                using (Brush btnBg = new SolidBrush(Color.FromArgb(220, 38, 38)))
                using (Font bf = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                using (Brush bfBrush = new SolidBrush(Color.White))
                {
                    g.FillRectangle(btnBg, _stopBtnRect);
                    SizeF bsz = g.MeasureString("STOP", bf);
                    float bx = _stopBtnRect.X + (_stopBtnRect.Width - bsz.Width) / 2f;
                    float by = _stopBtnRect.Y + (_stopBtnRect.Height - bsz.Height) / 2f;
                    g.DrawString("STOP", bf, bfBrush, bx, by);
                }
            }
            else
            {
                _stopBtnRect = Rectangle.Empty;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_showStopBtn && _stopBtnRect.Contains(e.Location) && _onStopClicked != null)
            {
                _onStopClicked();
            }
        }
    }

    internal static class SafetyOverlayController
    {
        private static BorderOverlayForm _border;
        private static StatusPillForm _pill;
        private static System.Windows.Forms.Timer _pulseTimer;
        private static OverlayVisualState _state = OverlayVisualState.Hidden;
        private static string _message = "";
        private static double _phase = 0.0;
        private static int _tickCount = 0;
        private static DateTime _autoHideUtc = DateTime.MaxValue;
        private static volatile bool _excludeFromCapture = false;
        private static IntPtr _targetHwndHint = IntPtr.Zero;
        private static volatile bool _promptActive = false;

        public static bool IsPromptActive
        {
            get { return _promptActive; }
        }

        public static bool RequestResumeApproval(string stopReason, int timeoutSeconds)
        {
            if (_border == null || !_border.IsHandleCreated) return true;
            if (timeoutSeconds <= 0) timeoutSeconds = 45;

            bool approved = false;
            using (System.Threading.ManualResetEventSlim done = new System.Threading.ManualResetEventSlim(false))
            {
                _promptActive = true;
                try
                {
                    _border.BeginInvoke((MethodInvoker)delegate
                    {
                        Form dlg = new Form();
                        dlg.FormBorderStyle = FormBorderStyle.None;
                        dlg.ShowInTaskbar = false;
                        dlg.TopMost = true;
                        dlg.StartPosition = FormStartPosition.Manual;
                        dlg.BackColor = Color.FromArgb(15, 23, 42);
                        dlg.ForeColor = Color.FromArgb(241, 245, 249);
                        dlg.Size = new Size(440, 126);

                        Screen scr = ResolveActiveScreen() ?? Screen.PrimaryScreen;
                        Rectangle b = scr != null ? scr.Bounds : new Rectangle(0, 0, 1366, 768);
                        dlg.Location = new Point(b.X + (b.Width - dlg.Width) / 2, b.Y + 52);

                        Label title = new Label();
                        title.Text = "Emergency Brake Active — Resume Computer Use?";
                        title.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
                        title.ForeColor = Color.FromArgb(248, 113, 113);
                        title.SetBounds(16, 12, 408, 22);
                        dlg.Controls.Add(title);

                        Label sub = new Label();
                        sub.Text = "Stopped by: " + (string.IsNullOrEmpty(stopReason) ? "User" : stopReason);
                        sub.Font = new Font("Segoe UI", 9f, FontStyle.Regular);
                        sub.ForeColor = Color.FromArgb(203, 213, 225);
                        sub.SetBounds(16, 38, 408, 22);
                        dlg.Controls.Add(sub);

                        int remaining = timeoutSeconds;
                        Button btnResume = new Button();
                        btnResume.Text = "Resume";
                        btnResume.BackColor = Color.FromArgb(14, 165, 233);
                        btnResume.ForeColor = Color.White;
                        btnResume.FlatStyle = FlatStyle.Flat;
                        btnResume.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                        btnResume.SetBounds(16, 74, 130, 34);

                        Button btnDeny = new Button();
                        btnDeny.Text = "Keep stopped (" + remaining + "s)";
                        btnDeny.BackColor = Color.FromArgb(51, 65, 85);
                        btnDeny.ForeColor = Color.White;
                        btnDeny.FlatStyle = FlatStyle.Flat;
                        btnDeny.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                        btnDeny.SetBounds(158, 74, 180, 34);

                        System.Windows.Forms.Timer cd = new System.Windows.Forms.Timer();
                        cd.Interval = 1000;
                        cd.Tick += delegate
                        {
                            remaining--;
                            if (remaining <= 0)
                            {
                                cd.Stop();
                                approved = false;
                                dlg.Close();
                            }
                            else
                            {
                                btnDeny.Text = "Keep stopped (" + remaining + "s)";
                            }
                        };

                        btnResume.Click += delegate
                        {
                            cd.Stop();
                            approved = true;
                            dlg.Close();
                        };
                        btnDeny.Click += delegate
                        {
                            cd.Stop();
                            approved = false;
                            dlg.Close();
                        };
                        dlg.FormClosed += delegate
                        {
                            try { cd.Stop(); cd.Dispose(); } catch { }
                            try { done.Set(); } catch { }
                        };

                        dlg.Controls.Add(btnResume);
                        dlg.Controls.Add(btnDeny);
                        dlg.Show();
                        RaiseAboveTopmost(dlg);
                        cd.Start();
                    });

                    done.Wait((timeoutSeconds + 3) * 1000);
                }
                catch
                {
                    approved = false;
                }
                finally
                {
                    _promptActive = false;
                }
            }
            return approved;
        }

        public static bool ExcludeFromCapture
        {
            get { return _excludeFromCapture; }
        }

        public static void SetExcludeFromCapture(bool exclude)
        {
            _excludeFromCapture = exclude;
            if (_border == null || !_border.IsHandleCreated) return;
            try
            {
                _border.BeginInvoke((MethodInvoker)delegate
                {
                    _border.ApplyCaptureExclusion(exclude);
                    if (_pill != null) _pill.ApplyCaptureExclusion(exclude);
                });
            }
            catch
            {
            }
        }

        public static void SetTargetHwndHint(IntPtr hwnd)
        {
            _targetHwndHint = hwnd;
        }

        private static Screen ResolveActiveScreen()
        {
            try
            {
                if (_targetHwndHint != IntPtr.Zero && NativeMethods.IsWindow(_targetHwndHint))
                {
                    return Screen.FromHandle(_targetHwndHint);
                }
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg != IntPtr.Zero && !IsOverlayHwnd(fg))
                {
                    return Screen.FromHandle(fg);
                }
                return Screen.FromPoint(Cursor.Position);
            }
            catch
            {
                return Screen.PrimaryScreen;
            }
        }

        private static void RaiseAboveTopmost(Form f)
        {
            if (f == null || !f.IsHandleCreated) return;
            try
            {
                NativeMethods.SetWindowPos(
                    f.Handle,
                    NativeMethods.HWND_TOPMOST,
                    0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            }
            catch
            {
            }
        }

        public static void InitOnUiThread(Action onStopClicked)
        {
            _border = new BorderOverlayForm();
            _pill = new StatusPillForm(onStopClicked);

            // Force handle creation so Invoke works immediately
            IntPtr h1 = _border.Handle;
            IntPtr h2 = _pill.Handle;
            if (h1 == IntPtr.Zero || h2 == IntPtr.Zero) return;

            _pulseTimer = new System.Windows.Forms.Timer();
            _pulseTimer.Interval = 50;
            _pulseTimer.Tick += OnPulseTick;
            _pulseTimer.Start();
        }

        public static bool IsOverlayHwnd(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                if (_border != null && _border.IsHandleCreated && _border.Handle == hwnd) return true;
                if (_pill != null && _pill.IsHandleCreated && _pill.Handle == hwnd) return true;
            }
            catch
            {
            }
            return false;
        }

        public static bool TemporarilyHideForCapture()
        {
            if (_excludeFromCapture)
            {
                // WDA_EXCLUDEFROMCAPTURE is enabled on local monitor; zero hide needed!
                return false;
            }
            if (_border == null || !_border.IsHandleCreated || _state == OverlayVisualState.Hidden)
            {
                return false;
            }
            try
            {
                _border.Invoke((MethodInvoker)delegate
                {
                    if (_border.Visible) _border.Hide();
                    if (_pill != null && _pill.Visible) _pill.Hide();
                });
                System.Threading.Thread.Sleep(25);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void RestoreAfterCapture(bool wasHidden)
        {
            if (!wasHidden || _border == null || !_border.IsHandleCreated || _state == OverlayVisualState.Hidden)
            {
                return;
            }
            try
            {
                _border.BeginInvoke((MethodInvoker)delegate
                {
                    if (_state != OverlayVisualState.Hidden)
                    {
                        if (!_border.Visible) _border.Show();
                        RaiseAboveTopmost(_border);
                        if (_pill != null)
                        {
                            if (!_pill.Visible) _pill.Show();
                            RaiseAboveTopmost(_pill);
                        }
                    }
                });
            }
            catch
            {
            }
        }

        public static void SetState(OverlayVisualState state, string message, int autoHideMs)
        {
            if (_border == null || !_border.IsHandleCreated) return;
            try
            {
                _border.BeginInvoke((MethodInvoker)delegate
                {
                    ApplyStateOnUiThread(state, message, autoHideMs);
                });
            }
            catch
            {
            }
        }

        private static void ApplyStateOnUiThread(OverlayVisualState state, string message, int autoHideMs)
        {
            _state = state;
            _message = message ?? "";
            _autoHideUtc = (autoHideMs > 0) ? DateTime.UtcNow.AddMilliseconds(autoHideMs) : DateTime.MaxValue;

            if (state == OverlayVisualState.Hidden)
            {
                if (_border.Visible) _border.Hide();
                if (_pill.Visible) _pill.Hide();
                return;
            }

            Color c;
            string pillText;
            bool showStop;

            if (state == OverlayVisualState.Active)
            {
                c = Color.FromArgb(0, 212, 255); // Electric cyan
                pillText = string.IsNullOrEmpty(_message)
                    ? "Computer Use Active · 3×ESC to STOP"
                    : _message + " · 3×ESC to STOP";
                showStop = true;
            }
            else if (state == OverlayVisualState.Paused)
            {
                c = Color.FromArgb(245, 158, 11); // Warm amber
                pillText = string.IsNullOrEmpty(_message)
                    ? "Paused · Waiting for you"
                    : "Paused · " + _message;
                showStop = false;
            }
            else
            {
                c = Color.FromArgb(239, 68, 68); // Bright red
                pillText = string.IsNullOrEmpty(_message)
                    ? "STOPPED by Emergency Brake"
                    : "STOPPED · " + _message;
                showStop = false;
            }

            Screen activeScr = ResolveActiveScreen();
            _border.UpdateBoundsToScreen(activeScr);
            _border.SetColor(c);
            _border.Opacity = 0.88;
            if (!_border.Visible) _border.Show();
            RaiseAboveTopmost(_border);

            _pill.UpdateStatus(c, pillText, showStop);
            _pill.RepositionTopCenter(activeScr);
            if (!_pill.Visible) _pill.Show();
            RaiseAboveTopmost(_pill);
        }

        private static void OnPulseTick(object sender, EventArgs e)
        {
            if (_state == OverlayVisualState.Hidden) return;

            if (DateTime.UtcNow >= _autoHideUtc)
            {
                ApplyStateOnUiThread(OverlayVisualState.Hidden, "", 0);
                return;
            }

            // Re-assert HWND_TOPMOST every ~250ms (5 ticks) without activating so overlay
            // stays visibly on top even over fullscreen always-on-top apps like INFINITT PACS.
            _tickCount++;
            if (_tickCount % 5 == 0)
            {
                Screen activeScr = ResolveActiveScreen();
                _border.UpdateBoundsToScreen(activeScr);
                _pill.RepositionTopCenter(activeScr);
                RaiseAboveTopmost(_border);
                RaiseAboveTopmost(_pill);
            }

            _phase += 0.16;
            if (_phase > Math.PI * 2.0) _phase -= Math.PI * 2.0;

            if (_state == OverlayVisualState.Active)
            {
                // Smooth breathing glow (0.45..0.92)
                double op = 0.68 + 0.24 * Math.Sin(_phase);
                _border.Opacity = op;
            }
            else if (_state == OverlayVisualState.Paused)
            {
                double op = 0.72 + 0.15 * Math.Sin(_phase * 0.6);
                _border.Opacity = op;
            }
            else if (_state == OverlayVisualState.Stopped)
            {
                // Faster red alert flash
                double op = 0.60 + 0.35 * Math.Sin(_phase * 2.2);
                _border.Opacity = op;
            }
        }
    }
}
