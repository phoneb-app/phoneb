using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PhoneB
{
    internal sealed class ScreenRectInfo
    {
        public string DeviceName;
        public bool Primary;
        public Rectangle Bounds;
        public Rectangle WorkingArea;
    }

    internal static class MonitorRouter
    {
        public static ScreenRectInfo[] GetCurrentScreens()
        {
            Screen[] all = Screen.AllScreens;
            ScreenRectInfo[] res = new ScreenRectInfo[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                res[i] = new ScreenRectInfo
                {
                    DeviceName = all[i].DeviceName,
                    Primary = all[i].Primary,
                    Bounds = all[i].Bounds,
                    WorkingArea = all[i].WorkingArea
                };
            }
            return res;
        }

        public static ScreenRectInfo SelectTargetMonitor(
            ScreenRectInfo[] screens,
            string policy,
            ScreenRectInfo foregroundMonitor,
            bool isOtp)
        {
            if (screens == null || screens.Length == 0)
            {
                return new ScreenRectInfo
                {
                    DeviceName = "DEFAULT",
                    Primary = true,
                    Bounds = new Rectangle(0, 0, 1920, 1080),
                    WorkingArea = new Rectangle(0, 0, 1920, 1040)
                };
            }

            ScreenRectInfo primary = screens[0];
            for (int i = 0; i < screens.Length; i++)
            {
                if (screens[i].Primary) { primary = screens[i]; break; }
            }

            if (policy == "primary") return primary;

            if (policy == "smart" && isOtp && foregroundMonitor != null)
            {
                return foregroundMonitor;
            }

            ScreenRectInfo bestTop = null;
            int bestTopGap = int.MaxValue;
            ScreenRectInfo firstNonPrimary = null;

            for (int i = 0; i < screens.Length; i++)
            {
                ScreenRectInfo s = screens[i];
                if (s.Primary) continue;
                if (firstNonPrimary == null) firstNonPrimary = s;

                if (s.Bounds.Bottom <= primary.Bounds.Top)
                {
                    int gap = primary.Bounds.Top - s.Bounds.Bottom;
                    if (gap < bestTopGap)
                    {
                        bestTopGap = gap;
                        bestTop = s;
                    }
                }
            }

            if (bestTop != null) return bestTop;
            if (firstNonPrimary != null) return firstNonPrimary;
            return primary;
        }

        public static Point ComputePopupLocation(Rectangle workArea, int width, int height, int stackOffsetY)
        {
            int x = workArea.Right - width - 16;
            int y = workArea.Bottom - height - 12 - stackOffsetY;
            if (x < workArea.Left + 8) x = workArea.Left + 8;
            if (y < workArea.Top + 8) y = workArea.Top + 8;
            return new Point(x, y);
        }

        public static ScreenRectInfo GetForegroundScreen()
        {
            try
            {
                IntPtr fg = InputHelper.GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    Screen s = Screen.FromHandle(fg);
                    if (s != null)
                    {
                        return new ScreenRectInfo
                        {
                            DeviceName = s.DeviceName,
                            Primary = s.Primary,
                            Bounds = s.Bounds,
                            WorkingArea = s.WorkingArea
                        };
                    }
                }
            }
            catch { }
            return null;
        }
    }

    internal static class DwmNative
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWCP_ROUND = 2;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyWin11FluentCard(IntPtr hwnd, Color borderColor)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

                int round = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

                // COLORREF format: 0x00BBGGRR
                int colorRef = borderColor.R | (borderColor.G << 8) | (borderColor.B << 16);
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref colorRef, sizeof(int));
            }
            catch { }
        }

        public static void ApplyWin11DarkTitleBar(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            }
            catch { }
        }
    }

    internal static class GdiRounded
    {
        public static GraphicsPath CreateRoundedRect(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    /// <summary>
    /// Smooth Windows 11 style rounded button with ClearType text, hover/press states, and zero focus-steal.
    /// </summary>
    internal sealed class FluentButton : Control
    {
        private Color _normalBg;
        private Color _hoverBg;
        private Color _pressBg;
        private Color _borderColor;
        private int _radius = 6;
        private bool _hover = false;
        private bool _pressed = false;

        public FluentButton(string text, Color normalBg, Color hoverBg, Color fg, Color borderColor, bool bold)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Text = text;
            _normalBg = normalBg;
            _hoverBg = hoverBg;
            _pressBg = Darken(normalBg, 14);
            _borderColor = borderColor;
            ForeColor = fg;
            Font = new Font("Malgun Gothic", 8.75f, bold ? FontStyle.Bold : FontStyle.Regular);
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        public void SetCornerRadius(int r)
        {
            _radius = r;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill = _pressed ? _pressBg : (_hover ? _hoverBg : _normalBg);
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);

            if (Parent != null)
            {
                using (SolidBrush parentBg = new SolidBrush(Parent.BackColor))
                {
                    g.FillRectangle(parentBg, ClientRectangle);
                }
            }

            using (GraphicsPath path = GdiRounded.CreateRoundedRect(rect, _radius))
            {
                if (fill.A > 0)
                {
                    using (SolidBrush b = new SolidBrush(fill))
                    {
                        g.FillPath(b, path);
                    }
                }
                if (_borderColor.A > 0)
                {
                    using (Pen p = new Pen(_borderColor, 1f))
                    {
                        g.DrawPath(p, path);
                    }
                }
            }

            TextRenderer.DrawText(
                g,
                Text ?? "",
                Font,
                ClientRectangle,
                ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        private static Color Darken(Color c, int delta)
        {
            if (c.A == 0) return Color.FromArgb(40, 255, 255, 255);
            return Color.FromArgb(c.A, Math.Max(0, c.R - delta), Math.Max(0, c.G - delta), Math.Max(0, c.B - delta));
        }
    }

    internal enum PopupKind
    {
        Otp,
        Call,
        Sms,
        File,
        Update,
        App
    }

    internal sealed class PopupPayload
    {
        public PopupKind Kind;
        public string Id;
        public string NotifKey;
        public string Title;
        public string Subtitle;
        public string Body;
        public string OtpCode;
        public string PhoneNumber;
        public string CallState;
        public string FilePath;
        public bool IsImage;
        public bool CanReply;
        public ReleaseInfo UpdateRelease;
        public int AutoCloseMs;
    }

    /// <summary>
    /// Native Windows 11 Fluent dark notification card:
    /// - DWM hardware-accelerated rounded corners + real soft drop shadow + crisp border
    /// - ClearType TextRenderer typography + crisp vector category icons (zero broken emoji boxes)
    /// - Strictly WS_EX_NOACTIVATE / MA_NOACTIVATE (never steals focus from games or browsers)
    /// - Smooth fade-in/fade-out and bottom remaining-time hairline bar (pauses on hover)
    /// </summary>
    internal sealed class PopupCardForm : Form
    {
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;

        // Windows 11 Fluent Dark Palette
        private static readonly Color SurfaceBg = Color.FromArgb(32, 36, 44);         // #20242C
        private static readonly Color SurfaceBorder = Color.FromArgb(56, 63, 78);   // #383F4E
        private static readonly Color SecondaryBtn = Color.FromArgb(46, 52, 64);    // #2E3440
        private static readonly Color SecondaryHover = Color.FromArgb(60, 68, 84);  // #3C4454
        private static readonly Color SecondaryBorder = Color.FromArgb(70, 79, 96); // #464F60
        private static readonly Color TextPrimary = Color.FromArgb(244, 246, 250);
        private static readonly Color TextSecondary = Color.FromArgb(164, 174, 190);
        private static readonly Color TextMuted = Color.FromArgb(128, 140, 158);

        public PopupPayload Payload { get; private set; }
        public event Action<PopupCardForm> OnClosedCard;
        public event Action<string, bool> OnOtpAutoType;
        public event Action<string> OnOtpCopy;
        public event Action<string, string> OnCallAction;
        public event Action<string> OnDismissPhoneNotif;
        public event Action<string> OnFileOpen;
        public event Action<string> OnFileCopyImage;
        public event Action<string> OnFileRevealFolder;
        public event Action<ReleaseInfo> OnUpdateApply;

        private readonly Color _accentColor;
        private readonly Color _accentSoftBg;
        private readonly Timer _lifeTimer;
        private readonly Timer _fadeTimer;
        private readonly Timer _countdownTimer;
        private readonly int _totalMs;
        private int _remainingMs;
        private int _autoTypeCountdownSec = 0;
        private bool _hovering = false;
        private bool _closing = false;

        private string _headerText = "";
        private string _titleText = "";
        private string _bodyText = "";
        private Image _thumbImage = null;
        private Rectangle _thumbRect = Rectangle.Empty;

        private FluentButton _autoTypeBtn = null;
        private FluentButton _closeBtn = null;

        private readonly Font _fontHeader = new Font("Malgun Gothic", 8.5f, FontStyle.Bold);
        private readonly Font _fontTitle = new Font("Malgun Gothic", 10.5f, FontStyle.Bold);
        private readonly Font _fontCallTitle = new Font("Malgun Gothic", 13f, FontStyle.Bold);
        private readonly Font _fontBody = new Font("Malgun Gothic", 9.25f, FontStyle.Regular);
        private readonly Font _fontSub = new Font("Malgun Gothic", 8.5f, FontStyle.Regular);
        private readonly Font _fontOtp = new Font("Consolas", 22f, FontStyle.Bold);
        private readonly Font _fontMonoSub = new Font("Consolas", 9.5f, FontStyle.Regular);

        public PopupCardForm(PopupPayload payload, bool enableCountdownAutoType, bool autoEnter)
        {
            Payload = payload;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = SurfaceBg;
            ForeColor = TextPrimary;
            Opacity = 0.0;

            switch (payload.Kind)
            {
                case PopupKind.Otp:
                    _accentColor = Color.FromArgb(16, 185, 129);
                    _accentSoftBg = Color.FromArgb(20, 58, 52);
                    Width = 360;
                    Height = 152;
                    _headerText = "인증번호  ·  " + CleanDisplayText(payload.Title, "SMS");
                    _titleText = payload.OtpCode ?? "";
                    _bodyText = CleanDisplayText(payload.Body, "");
                    break;
                case PopupKind.Call:
                    _accentColor = Color.FromArgb(244, 63, 94);
                    _accentSoftBg = Color.FromArgb(66, 28, 40);
                    Width = 360;
                    Height = 142;
                    _headerText = "수신 전화  ·  벨 울리는 중";
                    _titleText = CleanDisplayText(string.IsNullOrEmpty(payload.Title) ? payload.PhoneNumber : payload.Title, "알 수 없는 번호");
                    _bodyText = CleanDisplayText(payload.PhoneNumber, "");
                    break;
                case PopupKind.Sms:
                    _accentColor = Color.FromArgb(56, 189, 248);
                    _accentSoftBg = Color.FromArgb(22, 52, 72);
                    Width = 360;
                    Height = 122;
                    _headerText = CleanDisplayText(payload.Subtitle, "메시지")
                        + (string.IsNullOrEmpty(payload.Title) ? "" : ("  ·  " + CleanDisplayText(payload.Title, "")));
                    _bodyText = CleanDisplayText(payload.Body, "");
                    break;
                case PopupKind.File:
                    _accentColor = Color.FromArgb(129, 140, 248);
                    _accentSoftBg = Color.FromArgb(38, 42, 76);
                    Width = 368;
                    Height = 138;
                    _headerText = CleanDisplayText(payload.Subtitle, "사진 수신");
                    _titleText = CleanDisplayText(payload.Title, "이미지");
                    _bodyText = CleanDisplayText(payload.Body, "");
                    if (payload.IsImage && !string.IsNullOrEmpty(payload.FilePath) && System.IO.File.Exists(payload.FilePath))
                    {
                        _thumbImage = LoadSafeThumbnail(payload.FilePath, 60, 60);
                        if (_thumbImage != null)
                        {
                            _thumbRect = new Rectangle(16, 22, 60, 60);
                        }
                    }
                    break;
                case PopupKind.Update:
                    _accentColor = Color.FromArgb(56, 189, 248);
                    _accentSoftBg = Color.FromArgb(22, 52, 72);
                    Width = 360;
                    Height = 136;
                    _headerText = CleanDisplayText(payload.Subtitle, "PhoneB 업데이트");
                    _titleText = CleanDisplayText(payload.Title, "새 버전 출시");
                    _bodyText = CleanDisplayText(payload.Body, "");
                    break;
                default:
                    _accentColor = Color.FromArgb(148, 163, 184);
                    _accentSoftBg = Color.FromArgb(44, 50, 62);
                    Width = 336;
                    Height = 78;
                    _headerText = CleanDisplayText(payload.Subtitle, "알림")
                        + (string.IsNullOrEmpty(payload.Title) ? "" : ("  ·  " + CleanDisplayText(payload.Title, "")));
                    _bodyText = CleanDisplayText(payload.Body, "");
                    Cursor = Cursors.Hand;
                    break;
            }

            BuildButtons(enableCountdownAutoType, autoEnter);

            _totalMs = payload.AutoCloseMs > 0 ? payload.AutoCloseMs : 6000;
            _remainingMs = _totalMs;

            _lifeTimer = new Timer();
            _lifeTimer.Interval = 100;
            _lifeTimer.Tick += delegate
            {
                if (_closing || _hovering) return;
                if (Payload.Kind == PopupKind.Call && Payload.CallState == "ringing") return;
                _remainingMs -= 100;
                if (_remainingMs <= 0)
                {
                    BeginFadeOutClose();
                }
                else
                {
                    Invalidate(new Rectangle(0, Height - 4, Width, 4));
                }
            };
            _lifeTimer.Start();

            _fadeTimer = new Timer();
            _fadeTimer.Interval = 16;
            _fadeTimer.Tick += delegate
            {
                if (!_closing)
                {
                    if (Opacity < 0.99)
                    {
                        Opacity = Math.Min(1.0, Opacity + 0.14);
                    }
                    else
                    {
                        Opacity = 1.0;
                        _fadeTimer.Stop();
                    }
                }
                else
                {
                    if (Opacity > 0.08)
                    {
                        Opacity = Math.Max(0.0, Opacity - 0.16);
                    }
                    else
                    {
                        _fadeTimer.Stop();
                        FinishCloseImmediate();
                    }
                }
            };
            _fadeTimer.Start();

            _countdownTimer = new Timer();
            _countdownTimer.Interval = 1000;
            if (payload.Kind == PopupKind.Otp && enableCountdownAutoType)
            {
                _autoTypeCountdownSec = 3;
                UpdateAutoTypeBtnLabel();
                _countdownTimer.Tick += delegate
                {
                    if (_hovering || _closing) return;
                    _autoTypeCountdownSec--;
                    if (_autoTypeCountdownSec <= 0)
                    {
                        _countdownTimer.Stop();
                        TriggerOtpAutoType(autoEnter);
                    }
                    else
                    {
                        UpdateAutoTypeBtnLabel();
                    }
                };
                _countdownTimer.Start();
            }

            HookHoverEvents(this);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DwmNative.ApplyWin11FluentCard(Handle, SurfaceBorder);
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
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                // Strictly never steal focus from active game/browser!
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (Payload.Kind == PopupKind.App)
            {
                Action<string> cb = OnDismissPhoneNotif;
                if (cb != null && !string.IsNullOrEmpty(Payload.NotifKey)) cb(Payload.NotifKey);
                BeginFadeOutClose();
            }
            else if (Payload.Kind == PopupKind.File && !_thumbRect.IsEmpty && _thumbRect.Contains(e.Location))
            {
                Action<string> cb = OnFileOpen;
                if (cb != null) cb(Payload.FilePath);
                BeginFadeOutClose();
            }
        }

        private void BuildButtons(bool enableCountdownAutoType, bool autoEnter)
        {
            // Minimal native-style '✕' close button top-right
            _closeBtn = new FluentButton("✕", Color.Transparent, Color.FromArgb(52, 58, 72), TextMuted, Color.Transparent, false);
            _closeBtn.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
            _closeBtn.SetCornerRadius(5);
            _closeBtn.SetBounds(Width - 34, 10, 24, 24);
            _closeBtn.Click += delegate { BeginFadeOutClose(); };
            Controls.Add(_closeBtn);

            if (Payload.Kind == PopupKind.Otp)
            {
                int y = 108;
                _autoTypeBtn = new FluentButton("자동 입력", Color.FromArgb(16, 185, 129), Color.FromArgb(5, 150, 105),
                    Color.FromArgb(9, 20, 18), Color.Transparent, true);
                _autoTypeBtn.SetBounds(16, y, 136, 30);
                _autoTypeBtn.Click += delegate
                {
                    _countdownTimer.Stop();
                    TriggerOtpAutoType(autoEnter);
                };
                Controls.Add(_autoTypeBtn);

                FluentButton copyBtn = new FluentButton("복사", SecondaryBtn, SecondaryHover, TextPrimary, SecondaryBorder, false);
                copyBtn.SetBounds(160, y, 88, 30);
                copyBtn.Click += delegate
                {
                    _countdownTimer.Stop();
                    Action<string> cb = OnOtpCopy;
                    if (cb != null) cb(Payload.OtpCode);
                    copyBtn.Text = "복사됨 ✓";
                };
                Controls.Add(copyBtn);

                FluentButton closeBtn = new FluentButton("닫기", SecondaryBtn, SecondaryHover, TextSecondary, SecondaryBorder, false);
                closeBtn.SetBounds(256, y, 88, 30);
                closeBtn.Click += delegate { BeginFadeOutClose(); };
                Controls.Add(closeBtn);
            }
            else if (Payload.Kind == PopupKind.Call)
            {
                int y = 98;
                FluentButton muteBtn = new FluentButton("벨 무음", SecondaryBtn, SecondaryHover, TextPrimary, SecondaryBorder, false);
                muteBtn.SetBounds(16, y, 96, 30);
                muteBtn.Click += delegate
                {
                    Action<string, string> cb = OnCallAction;
                    if (cb != null) cb("silence", Payload.PhoneNumber);
                    muteBtn.Text = "무음 처리됨";
                };
                Controls.Add(muteBtn);

                FluentButton rejectBtn = new FluentButton("거절", Color.FromArgb(225, 29, 72), Color.FromArgb(190, 18, 60),
                    Color.White, Color.Transparent, true);
                rejectBtn.SetBounds(120, y, 96, 30);
                rejectBtn.Click += delegate
                {
                    Action<string, string> cb = OnCallAction;
                    if (cb != null) cb("reject", Payload.PhoneNumber);
                    BeginFadeOutClose();
                };
                Controls.Add(rejectBtn);

                FluentButton smsBtn = new FluentButton("문자 회신", SecondaryBtn, SecondaryHover, Color.FromArgb(125, 211, 252), SecondaryBorder, false);
                smsBtn.SetBounds(224, y, 120, 30);
                smsBtn.Click += delegate
                {
                    Action<string, string> cb = OnCallAction;
                    if (cb != null) cb("reject_with_sms", Payload.PhoneNumber);
                    BeginFadeOutClose();
                };
                Controls.Add(smsBtn);
            }
            else if (Payload.Kind == PopupKind.Sms)
            {
                int y = 80;
                FluentButton dismissPhoneBtn = new FluentButton("폰 알림 지우기", SecondaryBtn, SecondaryHover, TextPrimary, SecondaryBorder, false);
                dismissPhoneBtn.SetBounds(16, y, 186, 28);
                dismissPhoneBtn.Click += delegate
                {
                    Action<string> cb = OnDismissPhoneNotif;
                    if (cb != null && !string.IsNullOrEmpty(Payload.NotifKey)) cb(Payload.NotifKey);
                    BeginFadeOutClose();
                };
                Controls.Add(dismissPhoneBtn);

                FluentButton closeBtn = new FluentButton("닫기", SecondaryBtn, SecondaryHover, TextSecondary, SecondaryBorder, false);
                closeBtn.SetBounds(210, y, 134, 28);
                closeBtn.Click += delegate { BeginFadeOutClose(); };
                Controls.Add(closeBtn);
            }
            else if (Payload.Kind == PopupKind.File)
            {
                int y = 94;
                FluentButton viewBtn = new FluentButton("바로 보기", Color.FromArgb(99, 102, 241), Color.FromArgb(79, 70, 229),
                    Color.White, Color.Transparent, true);
                viewBtn.SetBounds(16, y, 114, 30);
                viewBtn.Click += delegate
                {
                    Action<string> cb = OnFileOpen;
                    if (cb != null) cb(Payload.FilePath);
                    BeginFadeOutClose();
                };
                Controls.Add(viewBtn);

                FluentButton copyImgBtn = new FluentButton("이미지 복사", SecondaryBtn, SecondaryHover, Color.FromArgb(110, 231, 183), SecondaryBorder, false);
                copyImgBtn.SetBounds(138, y, 118, 30);
                copyImgBtn.Click += delegate
                {
                    Action<string> cb = OnFileCopyImage;
                    if (cb != null) cb(Payload.FilePath);
                    copyImgBtn.Text = "복사됨 ✓";
                };
                Controls.Add(copyImgBtn);

                FluentButton folderBtn = new FluentButton("폴더", SecondaryBtn, SecondaryHover, TextPrimary, SecondaryBorder, false);
                folderBtn.SetBounds(264, y, 88, 30);
                folderBtn.Click += delegate
                {
                    Action<string> cb = OnFileRevealFolder;
                    if (cb != null) cb(Payload.FilePath);
                    BeginFadeOutClose();
                };
                Controls.Add(folderBtn);
            }
            else if (Payload.Kind == PopupKind.Update)
            {
                int y = 92;
                FluentButton updBtn = new FluentButton("지금 자동 업데이트", Color.FromArgb(14, 165, 233), Color.FromArgb(2, 132, 199),
                    Color.White, Color.Transparent, true);
                updBtn.SetBounds(16, y, 210, 30);
                updBtn.Click += delegate
                {
                    updBtn.Text = "다운로드 중...";
                    Action<ReleaseInfo> cb = OnUpdateApply;
                    if (cb != null) cb(Payload.UpdateRelease);
                };
                Controls.Add(updBtn);

                FluentButton laterBtn = new FluentButton("나중에", SecondaryBtn, SecondaryHover, TextSecondary, SecondaryBorder, false);
                laterBtn.SetBounds(234, y, 110, 30);
                laterBtn.Click += delegate { BeginFadeOutClose(); };
                Controls.Add(laterBtn);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(SurfaceBg);

            // Subtle Windows 11 top specular highlight line
            using (Pen topHi = new Pen(Color.FromArgb(24, 255, 255, 255), 1f))
            {
                g.DrawLine(topHi, 0, 0, Width, 0);
            }

            if (Payload.Kind == PopupKind.File)
            {
                int textX = 16;
                if (_thumbImage != null && !_thumbRect.IsEmpty)
                {
                    using (GraphicsPath tp = GdiRounded.CreateRoundedRect(_thumbRect, 8))
                    {
                        using (SolidBrush tb = new SolidBrush(Color.FromArgb(20, 24, 30)))
                        {
                            g.FillPath(tb, tp);
                        }
                        Region oldClip = g.Clip;
                        g.SetClip(tp);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(_thumbImage, _thumbRect);
                        g.Clip = oldClip;
                        using (Pen borderPen = new Pen(SurfaceBorder, 1f))
                        {
                            g.DrawPath(borderPen, tp);
                        }
                    }
                    textX = _thumbRect.Right + 12;
                }

                DrawCategoryIcon(g, textX, 13, 20, Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(textX + 26, 13, Width - textX - 66, 20),
                    _accentColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _titleText, _fontTitle,
                    new Rectangle(textX, 37, Width - textX - 18, 22),
                    TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontSub,
                    new Rectangle(textX, 61, Width - textX - 18, 22),
                    TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else if (Payload.Kind == PopupKind.Otp)
            {
                DrawCategoryIcon(g, 16, 12, 22, Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(46, 12, Width - 88, 22),
                    _accentColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _titleText, _fontOtp,
                    new Rectangle(16, 38, Width - 32, 38),
                    TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontSub,
                    new Rectangle(16, 78, Width - 32, 22),
                    TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else if (Payload.Kind == PopupKind.Call)
            {
                DrawCategoryIcon(g, 16, 12, 22, Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(46, 12, Width - 88, 22),
                    _accentColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _titleText, _fontCallTitle,
                    new Rectangle(16, 39, Width - 32, 28),
                    TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontMonoSub,
                    new Rectangle(16, 68, Width - 32, 20),
                    TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else if (Payload.Kind == PopupKind.Sms)
            {
                DrawCategoryIcon(g, 16, 12, 22, Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(46, 12, Width - 88, 22),
                    _accentColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontBody,
                    new Rectangle(16, 39, Width - 32, 36),
                    TextPrimary, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else if (Payload.Kind == PopupKind.Update)
            {
                DrawCategoryIcon(g, 16, 12, 22, Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(46, 12, Width - 88, 22),
                    _accentColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _titleText, _fontTitle,
                    new Rectangle(16, 38, Width - 32, 22),
                    TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontSub,
                    new Rectangle(16, 62, Width - 32, 22),
                    TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else
            {
                // Slim native toast
                DrawCategoryIcon(g, 14, 15, 22, Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(44, 13, Width - 84, 20),
                    TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontBody,
                    new Rectangle(44, 35, Width - 58, 34),
                    TextPrimary, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            // Bottom subtle remaining-time hairline bar
            if (_totalMs > 0 && !(Payload.Kind == PopupKind.Call && Payload.CallState == "ringing"))
            {
                double frac = Math.Max(0.0, Math.Min(1.0, (double)_remainingMs / _totalMs));
                int barW = (int)(Width * frac);
                using (SolidBrush track = new SolidBrush(Color.FromArgb(42, 47, 58)))
                {
                    g.FillRectangle(track, 0, Height - 2, Width, 2);
                }
                if (barW > 0)
                {
                    using (SolidBrush prog = new SolidBrush(_accentColor))
                    {
                        g.FillRectangle(prog, 0, Height - 2, barW, 2);
                    }
                }
            }
        }

        /// <summary>
        /// Draws crisp vector category icons with anti-aliased GDI+ (no broken font emoji glyphs!).
        /// </summary>
        private void DrawCategoryIcon(Graphics g, int x, int y, int size, PopupKind kind)
        {
            Rectangle badge = new Rectangle(x, y, size, size);
            using (GraphicsPath bp = GdiRounded.CreateRoundedRect(badge, 6))
            using (SolidBrush bg = new SolidBrush(_accentSoftBg))
            {
                g.FillPath(bg, bp);
            }

            float cx = x + size / 2f;
            float cy = y + size / 2f;
            using (Pen p = new Pen(_accentColor, 1.6f))
            using (SolidBrush b = new SolidBrush(_accentColor))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;

                if (kind == PopupKind.Otp)
                {
                    // Padlock vector glyph
                    g.DrawArc(p, cx - 3f, cy - 5.5f, 6f, 6f, 180, 180);
                    g.DrawRectangle(p, cx - 4.5f, cy - 1.5f, 9f, 6.5f);
                }
                else if (kind == PopupKind.Call)
                {
                    // Phone handset curve
                    g.DrawArc(p, cx - 5f, cy - 5f, 10f, 10f, 200, 140);
                    g.FillEllipse(b, cx - 5.5f, cy + 0.5f, 3.2f, 3.2f);
                    g.FillEllipse(b, cx + 2.3f, cy + 0.5f, 3.2f, 3.2f);
                }
                else if (kind == PopupKind.Sms)
                {
                    // Clean speech bubble
                    Rectangle r = new Rectangle((int)(cx - 5.5f), (int)(cy - 4.5f), 11, 8);
                    using (GraphicsPath sp = GdiRounded.CreateRoundedRect(r, 3))
                    {
                        g.DrawPath(p, sp);
                    }
                    g.DrawLine(p, cx - 2.5f, cy + 3.5f, cx - 4.5f, cy + 6f);
                }
                else if (kind == PopupKind.File)
                {
                    // Photo frame + mountain peak
                    g.DrawRectangle(p, cx - 5f, cy - 4.5f, 10f, 9f);
                    g.DrawLines(p, new PointF[]
                    {
                        new PointF(cx - 4f, cy + 3f),
                        new PointF(cx - 1.2f, cy - 0.5f),
                        new PointF(cx + 1.2f, cy + 1.5f),
                        new PointF(cx + 3f, cy - 1f),
                        new PointF(cx + 4.5f, cy + 3f)
                    });
                }
                else if (kind == PopupKind.Update)
                {
                    // Download arrow into bar
                    g.DrawLine(p, cx, cy - 4.5f, cx, cy + 2f);
                    g.DrawLine(p, cx - 3.2f, cy - 0.8f, cx, cy + 2.4f);
                    g.DrawLine(p, cx + 3.2f, cy - 0.8f, cx, cy + 2.4f);
                    g.DrawLine(p, cx - 4.5f, cy + 4.5f, cx + 4.5f, cy + 4.5f);
                }
                else
                {
                    // Clean bell glyph
                    g.DrawArc(p, cx - 4f, cy - 4.5f, 8f, 8f, 180, 180);
                    g.DrawLine(p, cx - 4f, cy - 0.5f, cx - 5f, cy + 3f);
                    g.DrawLine(p, cx + 4f, cy - 0.5f, cx + 5f, cy + 3f);
                    g.DrawLine(p, cx - 5f, cy + 3f, cx + 5f, cy + 3f);
                    g.FillEllipse(b, cx - 1.3f, cy + 3.6f, 2.6f, 2.6f);
                }
            }
        }

        private static string CleanDisplayText(string raw, string fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            // Strip surrogate emoji pairs & variation selectors that turn into ugly boxes in Win32 non-DirectWrite controls
            System.Text.StringBuilder sb = new System.Text.StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsSurrogate(c)) continue;
                if (c == '\uFE0F' || c == '\u200D') continue;
                sb.Append(c);
            }
            string cleaned = sb.ToString().Trim();
            return string.IsNullOrEmpty(cleaned) ? fallback : cleaned;
        }

        private void UpdateAutoTypeBtnLabel()
        {
            if (_autoTypeBtn != null)
            {
                _autoTypeBtn.Text = string.Format("자동 입력 ({0}초)", _autoTypeCountdownSec);
            }
        }

        private void TriggerOtpAutoType(bool autoEnter)
        {
            Action<string, bool> cb = OnOtpAutoType;
            if (cb != null) cb(Payload.OtpCode, autoEnter);
            BeginFadeOutClose();
        }

        public void UpdateCallState(string state, string title, string number)
        {
            Payload.CallState = state;
            if (!string.IsNullOrEmpty(title)) _titleText = CleanDisplayText(title, _titleText);
            if (!string.IsNullOrEmpty(number)) _bodyText = CleanDisplayText(number, _bodyText);
            if (state == "ringing") _headerText = "수신 전화  ·  벨 울리는 중";
            else if (state == "offhook")
            {
                _headerText = "수신 전화  ·  통화 중";
                _remainingMs = 3000;
            }
            else if (state == "missed")
            {
                _headerText = "부재중 전화";
                _remainingMs = 6000;
            }
            else
            {
                _headerText = "통화 종료";
                _remainingMs = 2000;
            }
            Invalidate();
        }

        public void BeginFadeOutClose()
        {
            if (_closing) return;
            _closing = true;
            try { _lifeTimer.Stop(); } catch { }
            try { _countdownTimer.Stop(); } catch { }
            _fadeTimer.Start();
        }

        public void CloseCard()
        {
            FinishCloseImmediate();
        }

        private void FinishCloseImmediate()
        {
            try { _lifeTimer.Stop(); _lifeTimer.Dispose(); } catch { }
            try { _fadeTimer.Stop(); _fadeTimer.Dispose(); } catch { }
            try { _countdownTimer.Stop(); _countdownTimer.Dispose(); } catch { }
            try { if (_thumbImage != null) { _thumbImage.Dispose(); _thumbImage = null; } } catch { }
            try { _fontHeader.Dispose(); _fontTitle.Dispose(); _fontCallTitle.Dispose(); _fontBody.Dispose(); _fontSub.Dispose(); _fontOtp.Dispose(); _fontMonoSub.Dispose(); } catch { }
            if (!IsDisposed)
            {
                Action<PopupCardForm> cb = OnClosedCard;
                if (cb != null) cb(this);
                Close();
            }
        }

        private void HookHoverEvents(Control ctrl)
        {
            ctrl.MouseEnter += delegate { _hovering = true; };
            ctrl.MouseLeave += delegate
            {
                Point p = PointToClient(Cursor.Position);
                _hovering = ClientRectangle.Contains(p);
            };
            foreach (Control child in ctrl.Controls) HookHoverEvents(child);
        }

        private static Image LoadSafeThumbnail(string path, int maxW, int maxH)
        {
            try
            {
                byte[] bytes = System.IO.File.ReadAllBytes(path);
                using (System.IO.MemoryStream ms = new System.IO.MemoryStream(bytes))
                using (Image src = Image.FromStream(ms))
                {
                    double ratio = Math.Min((double)maxW / Math.Max(1, src.Width), (double)maxH / Math.Max(1, src.Height));
                    int nw = Math.Max(1, (int)(src.Width * ratio));
                    int nh = Math.Max(1, (int)(src.Height * ratio));
                    Bitmap bmp = new Bitmap(nw, nh);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(src, 0, 0, nw, nh);
                    }
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }
    }

    internal sealed class PopupManager : IDisposable
    {
        private const int MaxStack = 3;
        private readonly ConfigStore _store;
        private readonly List<PopupCardForm> _cards = new List<PopupCardForm>();

        public event Action<string, bool> OnOtpAutoType;
        public event Action<string> OnOtpCopy;
        public event Action<string, string> OnCallAction;
        public event Action<string> OnDismissPhoneNotif;
        public event Action<string> OnFileOpen;
        public event Action<string> OnFileCopyImage;
        public event Action<string> OnFileRevealFolder;
        public event Action<ReleaseInfo> OnUpdateApply;

        public PopupManager(ConfigStore store)
        {
            _store = store;
        }

        public void ShowPopup(PopupPayload payload)
        {
            if (payload.Kind == PopupKind.Call)
            {
                for (int i = 0; i < _cards.Count; i++)
                {
                    if (_cards[i].Payload.Kind == PopupKind.Call)
                    {
                        _cards[i].UpdateCallState(payload.CallState, payload.Title, payload.PhoneNumber);
                        return;
                    }
                }
                if (payload.CallState == "idle") return;
            }

            while (_cards.Count >= MaxStack)
            {
                int evictIdx = 0;
                for (int i = 0; i < _cards.Count; i++)
                {
                    if (_cards[i].Payload.Kind == PopupKind.App || _cards[i].Payload.Kind == PopupKind.Sms)
                    {
                        evictIdx = i;
                        break;
                    }
                }
                PopupCardForm old = _cards[evictIdx];
                _cards.RemoveAt(evictIdx);
                old.CloseCard();
            }

            bool countdownMode = _store.Data.otp_auto_type_mode == "countdown_3s";
            PopupCardForm card = new PopupCardForm(payload, countdownMode, _store.Data.otp_auto_enter);
            card.OnClosedCard += OnCardClosed;
            card.OnOtpAutoType += delegate(string code, bool enter)
            {
                Action<string, bool> cb = OnOtpAutoType;
                if (cb != null) cb(code, enter);
            };
            card.OnOtpCopy += delegate(string code)
            {
                Action<string> cb = OnOtpCopy;
                if (cb != null) cb(code);
            };
            card.OnCallAction += delegate(string cmd, string num)
            {
                Action<string, string> cb = OnCallAction;
                if (cb != null) cb(cmd, num);
            };
            card.OnDismissPhoneNotif += delegate(string key)
            {
                Action<string> cb = OnDismissPhoneNotif;
                if (cb != null) cb(key);
            };
            card.OnFileOpen += delegate(string p)
            {
                Action<string> cb = OnFileOpen;
                if (cb != null) cb(p);
            };
            card.OnFileCopyImage += delegate(string p)
            {
                Action<string> cb = OnFileCopyImage;
                if (cb != null) cb(p);
            };
            card.OnFileRevealFolder += delegate(string p)
            {
                Action<string> cb = OnFileRevealFolder;
                if (cb != null) cb(p);
            };
            card.OnUpdateApply += delegate(ReleaseInfo r)
            {
                Action<ReleaseInfo> cb = OnUpdateApply;
                if (cb != null) cb(r);
            };

            _cards.Add(card);
            RepositionCards();
            card.Show();
        }

        public void DismissByNotifKey(string notifKey)
        {
            if (string.IsNullOrEmpty(notifKey)) return;
            for (int i = _cards.Count - 1; i >= 0; i--)
            {
                if (_cards[i].Payload.NotifKey == notifKey)
                {
                    _cards[i].BeginFadeOutClose();
                }
            }
        }

        private void OnCardClosed(PopupCardForm card)
        {
            _cards.Remove(card);
            RepositionCards();
        }

        private void RepositionCards()
        {
            ScreenRectInfo[] screens = MonitorRouter.GetCurrentScreens();
            ScreenRectInfo fgMon = MonitorRouter.GetForegroundScreen();

            int offsetSecondary = 0;
            int offsetSmart = 0;

            for (int i = 0; i < _cards.Count; i++)
            {
                PopupCardForm c = _cards[i];
                bool isOtp = c.Payload.Kind == PopupKind.Otp;
                ScreenRectInfo target = MonitorRouter.SelectTargetMonitor(
                    screens, _store.Data.monitor_policy, fgMon, isOtp);

                bool isSmartOverride = _store.Data.monitor_policy == "smart" && isOtp && fgMon != null
                    && target.DeviceName == fgMon.DeviceName;

                int stackOffset = isSmartOverride ? offsetSmart : offsetSecondary;
                Point pt = MonitorRouter.ComputePopupLocation(target.WorkingArea, c.Width, c.Height, stackOffset);
                c.Location = pt;

                if (isSmartOverride) offsetSmart += c.Height + 10;
                else offsetSecondary += c.Height + 10;
            }
        }

        public void Dispose()
        {
            List<PopupCardForm> snap = new List<PopupCardForm>(_cards);
            _cards.Clear();
            for (int i = 0; i < snap.Count; i++)
            {
                try { snap[i].CloseCard(); } catch { }
            }
        }
    }
}
