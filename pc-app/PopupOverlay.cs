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

    internal sealed class PopupTheme
    {
        public string Id;
        public string DisplayName;
        public bool IsLight;

        public Color SurfaceBg;
        public Color SurfaceBorder;
        public Color TopHighlight;
        public Color SecondaryBtn;
        public Color SecondaryHover;
        public Color SecondaryBorder;
        public Color CloseHover;
        public Color TextPrimary;
        public Color TextSecondary;
        public Color TextMuted;
        public Color ProgressTrack;
        public Color ThumbBg;

        public Color OtpAccent;
        public Color OtpSoftBg;
        public Color OtpBtnBg;
        public Color OtpBtnHover;
        public Color OtpBtnFg;

        public Color CallAccent;
        public Color CallSoftBg;
        public Color CallRejectBg;
        public Color CallRejectHover;
        public Color CallRejectFg;
        public Color CallSmsFg;

        public Color SmsAccent;
        public Color SmsSoftBg;
        public Color SmsBtnBg;
        public Color SmsBtnHover;
        public Color SmsBtnFg;

        public Color FileAccent;
        public Color FileSoftBg;
        public Color FileBtnBg;
        public Color FileBtnHover;
        public Color FileBtnFg;
        public Color FileCopyFg;

        public Color UpdateAccent;
        public Color UpdateSoftBg;
        public Color UpdateBtnBg;
        public Color UpdateBtnHover;
        public Color UpdateBtnFg;

        public Color AppAccent;
        public Color AppSoftBg;

        public static readonly string[] ThemeOrder = new string[]
        {
            "fluent_dark",
            "fluent_light",
            "midnight_oled",
            "nord_slate",
            "rose_mocha",
            "warm_ivory"
        };

        public static PopupTheme Resolve(string id)
        {
            string key = (id ?? "fluent_dark").Trim().ToLowerInvariant();
            if (key == "fluent_light") return CreateFluentLight();
            if (key == "midnight_oled") return CreateMidnightOled();
            if (key == "nord_slate") return CreateNordSlate();
            if (key == "rose_mocha") return CreateRoseMocha();
            if (key == "warm_ivory") return CreateWarmIvory();
            return CreateFluentDark();
        }

        private static PopupTheme CreateFluentDark()
        {
            return new PopupTheme
            {
                Id = "fluent_dark",
                DisplayName = "Windows 11 다크 (기본)",
                IsLight = false,
                SurfaceBg = Color.FromArgb(32, 36, 44),
                SurfaceBorder = Color.FromArgb(56, 63, 78),
                TopHighlight = Color.FromArgb(24, 255, 255, 255),
                SecondaryBtn = Color.FromArgb(46, 52, 64),
                SecondaryHover = Color.FromArgb(60, 68, 84),
                SecondaryBorder = Color.FromArgb(70, 79, 96),
                CloseHover = Color.FromArgb(52, 58, 72),
                TextPrimary = Color.FromArgb(244, 246, 250),
                TextSecondary = Color.FromArgb(164, 174, 190),
                TextMuted = Color.FromArgb(128, 140, 158),
                ProgressTrack = Color.FromArgb(42, 47, 58),
                ThumbBg = Color.FromArgb(20, 24, 30),

                OtpAccent = Color.FromArgb(16, 185, 129),
                OtpSoftBg = Color.FromArgb(20, 58, 52),
                OtpBtnBg = Color.FromArgb(16, 185, 129),
                OtpBtnHover = Color.FromArgb(5, 150, 105),
                OtpBtnFg = Color.FromArgb(9, 20, 18),

                CallAccent = Color.FromArgb(244, 63, 94),
                CallSoftBg = Color.FromArgb(66, 28, 40),
                CallRejectBg = Color.FromArgb(225, 29, 72),
                CallRejectHover = Color.FromArgb(190, 18, 60),
                CallRejectFg = Color.White,
                CallSmsFg = Color.FromArgb(125, 211, 252),

                SmsAccent = Color.FromArgb(56, 189, 248),
                SmsSoftBg = Color.FromArgb(22, 52, 72),
                SmsBtnBg = Color.FromArgb(14, 165, 233),
                SmsBtnHover = Color.FromArgb(2, 132, 199),
                SmsBtnFg = Color.White,

                FileAccent = Color.FromArgb(129, 140, 248),
                FileSoftBg = Color.FromArgb(38, 42, 76),
                FileBtnBg = Color.FromArgb(99, 102, 241),
                FileBtnHover = Color.FromArgb(79, 70, 229),
                FileBtnFg = Color.White,
                FileCopyFg = Color.FromArgb(110, 231, 183),

                UpdateAccent = Color.FromArgb(56, 189, 248),
                UpdateSoftBg = Color.FromArgb(22, 52, 72),
                UpdateBtnBg = Color.FromArgb(14, 165, 233),
                UpdateBtnHover = Color.FromArgb(2, 132, 199),
                UpdateBtnFg = Color.White,

                AppAccent = Color.FromArgb(148, 163, 184),
                AppSoftBg = Color.FromArgb(44, 50, 62)
            };
        }

        private static PopupTheme CreateFluentLight()
        {
            return new PopupTheme
            {
                Id = "fluent_light",
                DisplayName = "Windows 11 라이트",
                IsLight = true,
                SurfaceBg = Color.FromArgb(250, 251, 253),
                SurfaceBorder = Color.FromArgb(212, 220, 232),
                TopHighlight = Color.FromArgb(180, 255, 255, 255),
                SecondaryBtn = Color.FromArgb(238, 242, 248),
                SecondaryHover = Color.FromArgb(224, 231, 241),
                SecondaryBorder = Color.FromArgb(203, 213, 225),
                CloseHover = Color.FromArgb(230, 235, 243),
                TextPrimary = Color.FromArgb(15, 23, 42),
                TextSecondary = Color.FromArgb(71, 85, 105),
                TextMuted = Color.FromArgb(100, 116, 139),
                ProgressTrack = Color.FromArgb(226, 232, 240),
                ThumbBg = Color.FromArgb(236, 240, 246),

                OtpAccent = Color.FromArgb(5, 150, 105),
                OtpSoftBg = Color.FromArgb(222, 247, 236),
                OtpBtnBg = Color.FromArgb(5, 150, 105),
                OtpBtnHover = Color.FromArgb(4, 120, 87),
                OtpBtnFg = Color.White,

                CallAccent = Color.FromArgb(225, 29, 72),
                CallSoftBg = Color.FromArgb(254, 226, 234),
                CallRejectBg = Color.FromArgb(225, 29, 72),
                CallRejectHover = Color.FromArgb(190, 18, 60),
                CallRejectFg = Color.White,
                CallSmsFg = Color.FromArgb(2, 132, 199),

                SmsAccent = Color.FromArgb(2, 132, 199),
                SmsSoftBg = Color.FromArgb(224, 242, 254),
                SmsBtnBg = Color.FromArgb(2, 132, 199),
                SmsBtnHover = Color.FromArgb(3, 105, 161),
                SmsBtnFg = Color.White,

                FileAccent = Color.FromArgb(79, 70, 229),
                FileSoftBg = Color.FromArgb(232, 234, 254),
                FileBtnBg = Color.FromArgb(79, 70, 229),
                FileBtnHover = Color.FromArgb(67, 56, 202),
                FileBtnFg = Color.White,
                FileCopyFg = Color.FromArgb(5, 150, 105),

                UpdateAccent = Color.FromArgb(2, 132, 199),
                UpdateSoftBg = Color.FromArgb(224, 242, 254),
                UpdateBtnBg = Color.FromArgb(2, 132, 199),
                UpdateBtnHover = Color.FromArgb(3, 105, 161),
                UpdateBtnFg = Color.White,

                AppAccent = Color.FromArgb(71, 85, 105),
                AppSoftBg = Color.FromArgb(232, 238, 246)
            };
        }

        private static PopupTheme CreateMidnightOled()
        {
            return new PopupTheme
            {
                Id = "midnight_oled",
                DisplayName = "미드나잇 OLED 블랙",
                IsLight = false,
                SurfaceBg = Color.FromArgb(11, 13, 18),
                SurfaceBorder = Color.FromArgb(38, 44, 58),
                TopHighlight = Color.FromArgb(28, 255, 255, 255),
                SecondaryBtn = Color.FromArgb(23, 27, 37),
                SecondaryHover = Color.FromArgb(34, 40, 54),
                SecondaryBorder = Color.FromArgb(48, 56, 74),
                CloseHover = Color.FromArgb(32, 37, 49),
                TextPrimary = Color.FromArgb(248, 250, 252),
                TextSecondary = Color.FromArgb(156, 168, 186),
                TextMuted = Color.FromArgb(116, 128, 148),
                ProgressTrack = Color.FromArgb(24, 28, 38),
                ThumbBg = Color.FromArgb(6, 8, 12),

                OtpAccent = Color.FromArgb(52, 211, 153),
                OtpSoftBg = Color.FromArgb(12, 46, 38),
                OtpBtnBg = Color.FromArgb(16, 185, 129),
                OtpBtnHover = Color.FromArgb(5, 150, 105),
                OtpBtnFg = Color.FromArgb(6, 18, 14),

                CallAccent = Color.FromArgb(251, 113, 133),
                CallSoftBg = Color.FromArgb(56, 18, 30),
                CallRejectBg = Color.FromArgb(225, 29, 72),
                CallRejectHover = Color.FromArgb(190, 18, 60),
                CallRejectFg = Color.White,
                CallSmsFg = Color.FromArgb(125, 211, 252),

                SmsAccent = Color.FromArgb(56, 189, 248),
                SmsSoftBg = Color.FromArgb(14, 42, 62),
                SmsBtnBg = Color.FromArgb(14, 165, 233),
                SmsBtnHover = Color.FromArgb(2, 132, 199),
                SmsBtnFg = Color.White,

                FileAccent = Color.FromArgb(165, 180, 252),
                FileSoftBg = Color.FromArgb(30, 32, 68),
                FileBtnBg = Color.FromArgb(99, 102, 241),
                FileBtnHover = Color.FromArgb(79, 70, 229),
                FileBtnFg = Color.White,
                FileCopyFg = Color.FromArgb(110, 231, 183),

                UpdateAccent = Color.FromArgb(56, 189, 248),
                UpdateSoftBg = Color.FromArgb(14, 42, 62),
                UpdateBtnBg = Color.FromArgb(14, 165, 233),
                UpdateBtnHover = Color.FromArgb(2, 132, 199),
                UpdateBtnFg = Color.White,

                AppAccent = Color.FromArgb(148, 163, 184),
                AppSoftBg = Color.FromArgb(26, 31, 42)
            };
        }

        private static PopupTheme CreateNordSlate()
        {
            return new PopupTheme
            {
                Id = "nord_slate",
                DisplayName = "노르드 슬레이트",
                IsLight = false,
                SurfaceBg = Color.FromArgb(46, 52, 64),
                SurfaceBorder = Color.FromArgb(76, 86, 106),
                TopHighlight = Color.FromArgb(26, 236, 239, 244),
                SecondaryBtn = Color.FromArgb(59, 66, 82),
                SecondaryHover = Color.FromArgb(67, 76, 94),
                SecondaryBorder = Color.FromArgb(84, 95, 118),
                CloseHover = Color.FromArgb(67, 76, 94),
                TextPrimary = Color.FromArgb(236, 239, 244),
                TextSecondary = Color.FromArgb(204, 212, 224),
                TextMuted = Color.FromArgb(158, 170, 190),
                ProgressTrack = Color.FromArgb(59, 66, 82),
                ThumbBg = Color.FromArgb(36, 41, 51),

                OtpAccent = Color.FromArgb(163, 190, 140),
                OtpSoftBg = Color.FromArgb(56, 68, 62),
                OtpBtnBg = Color.FromArgb(163, 190, 140),
                OtpBtnHover = Color.FromArgb(142, 172, 118),
                OtpBtnFg = Color.FromArgb(32, 38, 44),

                CallAccent = Color.FromArgb(191, 97, 106),
                CallSoftBg = Color.FromArgb(74, 52, 60),
                CallRejectBg = Color.FromArgb(191, 97, 106),
                CallRejectHover = Color.FromArgb(168, 78, 88),
                CallRejectFg = Color.White,
                CallSmsFg = Color.FromArgb(136, 192, 208),

                SmsAccent = Color.FromArgb(136, 192, 208),
                SmsSoftBg = Color.FromArgb(50, 68, 82),
                SmsBtnBg = Color.FromArgb(136, 192, 208),
                SmsBtnHover = Color.FromArgb(114, 172, 190),
                SmsBtnFg = Color.FromArgb(32, 38, 46),

                FileAccent = Color.FromArgb(180, 142, 173),
                FileSoftBg = Color.FromArgb(66, 58, 76),
                FileBtnBg = Color.FromArgb(129, 161, 193),
                FileBtnHover = Color.FromArgb(108, 142, 176),
                FileBtnFg = Color.FromArgb(32, 38, 46),
                FileCopyFg = Color.FromArgb(163, 190, 140),

                UpdateAccent = Color.FromArgb(136, 192, 208),
                UpdateSoftBg = Color.FromArgb(50, 68, 82),
                UpdateBtnBg = Color.FromArgb(136, 192, 208),
                UpdateBtnHover = Color.FromArgb(114, 172, 190),
                UpdateBtnFg = Color.FromArgb(32, 38, 46),

                AppAccent = Color.FromArgb(184, 196, 214),
                AppSoftBg = Color.FromArgb(59, 66, 82)
            };
        }

        private static PopupTheme CreateRoseMocha()
        {
            return new PopupTheme
            {
                Id = "rose_mocha",
                DisplayName = "로즈 모카 (감성 파스텔)",
                IsLight = false,
                SurfaceBg = Color.FromArgb(30, 30, 46),
                SurfaceBorder = Color.FromArgb(69, 71, 90),
                TopHighlight = Color.FromArgb(24, 245, 224, 220),
                SecondaryBtn = Color.FromArgb(49, 50, 68),
                SecondaryHover = Color.FromArgb(62, 64, 86),
                SecondaryBorder = Color.FromArgb(82, 85, 110),
                CloseHover = Color.FromArgb(58, 60, 80),
                TextPrimary = Color.FromArgb(205, 214, 244),
                TextSecondary = Color.FromArgb(166, 173, 200),
                TextMuted = Color.FromArgb(136, 142, 168),
                ProgressTrack = Color.FromArgb(49, 50, 68),
                ThumbBg = Color.FromArgb(20, 20, 32),

                OtpAccent = Color.FromArgb(166, 227, 161),
                OtpSoftBg = Color.FromArgb(40, 58, 52),
                OtpBtnBg = Color.FromArgb(166, 227, 161),
                OtpBtnHover = Color.FromArgb(142, 208, 138),
                OtpBtnFg = Color.FromArgb(24, 24, 37),

                CallAccent = Color.FromArgb(243, 139, 168),
                CallSoftBg = Color.FromArgb(66, 38, 54),
                CallRejectBg = Color.FromArgb(243, 139, 168),
                CallRejectHover = Color.FromArgb(224, 114, 146),
                CallRejectFg = Color.FromArgb(24, 24, 37),
                CallSmsFg = Color.FromArgb(137, 180, 250),

                SmsAccent = Color.FromArgb(137, 180, 250),
                SmsSoftBg = Color.FromArgb(38, 48, 76),
                SmsBtnBg = Color.FromArgb(137, 180, 250),
                SmsBtnHover = Color.FromArgb(116, 162, 236),
                SmsBtnFg = Color.FromArgb(24, 24, 37),

                FileAccent = Color.FromArgb(203, 166, 247),
                FileSoftBg = Color.FromArgb(54, 42, 76),
                FileBtnBg = Color.FromArgb(203, 166, 247),
                FileBtnHover = Color.FromArgb(182, 142, 232),
                FileBtnFg = Color.FromArgb(24, 24, 37),
                FileCopyFg = Color.FromArgb(166, 227, 161),

                UpdateAccent = Color.FromArgb(137, 220, 235),
                UpdateSoftBg = Color.FromArgb(36, 54, 68),
                UpdateBtnBg = Color.FromArgb(137, 180, 250),
                UpdateBtnHover = Color.FromArgb(116, 162, 236),
                UpdateBtnFg = Color.FromArgb(24, 24, 37),

                AppAccent = Color.FromArgb(186, 194, 222),
                AppSoftBg = Color.FromArgb(49, 50, 68)
            };
        }

        private static PopupTheme CreateWarmIvory()
        {
            return new PopupTheme
            {
                Id = "warm_ivory",
                DisplayName = "웜 아이보리 (눈 편한 라이트)",
                IsLight = true,
                SurfaceBg = Color.FromArgb(251, 248, 243),
                SurfaceBorder = Color.FromArgb(226, 217, 204),
                TopHighlight = Color.FromArgb(200, 255, 255, 255),
                SecondaryBtn = Color.FromArgb(242, 236, 226),
                SecondaryHover = Color.FromArgb(232, 223, 210),
                SecondaryBorder = Color.FromArgb(214, 203, 188),
                CloseHover = Color.FromArgb(235, 227, 215),
                TextPrimary = Color.FromArgb(44, 36, 30),
                TextSecondary = Color.FromArgb(102, 89, 78),
                TextMuted = Color.FromArgb(138, 124, 111),
                ProgressTrack = Color.FromArgb(234, 226, 214),
                ThumbBg = Color.FromArgb(238, 232, 222),

                OtpAccent = Color.FromArgb(15, 138, 95),
                OtpSoftBg = Color.FromArgb(224, 244, 234),
                OtpBtnBg = Color.FromArgb(15, 138, 95),
                OtpBtnHover = Color.FromArgb(10, 114, 77),
                OtpBtnFg = Color.White,

                CallAccent = Color.FromArgb(205, 58, 72),
                CallSoftBg = Color.FromArgb(250, 228, 228),
                CallRejectBg = Color.FromArgb(205, 58, 72),
                CallRejectHover = Color.FromArgb(178, 42, 56),
                CallRejectFg = Color.White,
                CallSmsFg = Color.FromArgb(28, 116, 178),

                SmsAccent = Color.FromArgb(28, 116, 178),
                SmsSoftBg = Color.FromArgb(224, 239, 249),
                SmsBtnBg = Color.FromArgb(28, 116, 178),
                SmsBtnHover = Color.FromArgb(20, 96, 150),
                SmsBtnFg = Color.White,

                FileAccent = Color.FromArgb(106, 82, 196),
                FileSoftBg = Color.FromArgb(236, 232, 250),
                FileBtnBg = Color.FromArgb(106, 82, 196),
                FileBtnHover = Color.FromArgb(88, 66, 172),
                FileBtnFg = Color.White,
                FileCopyFg = Color.FromArgb(15, 138, 95),

                UpdateAccent = Color.FromArgb(180, 108, 36),
                UpdateSoftBg = Color.FromArgb(248, 236, 218),
                UpdateBtnBg = Color.FromArgb(180, 108, 36),
                UpdateBtnHover = Color.FromArgb(154, 90, 26),
                UpdateBtnFg = Color.White,

                AppAccent = Color.FromArgb(116, 102, 88),
                AppSoftBg = Color.FromArgb(238, 231, 221)
            };
        }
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

        public static float GetMonitorDpiScale(ScreenRectInfo target)
        {
            if (target == null) return 1.0f;
            int cx = target.WorkingArea.Left + target.WorkingArea.Width / 2;
            int cy = target.WorkingArea.Top + target.WorkingArea.Height / 2;
            float s = InputHelper.GetDpiScaleAtPoint(cx, cy);
            if (s < 1.0f) return 1.0f;
            if (s > 2.5f) return 2.5f;
            return s;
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
            return ComputePopupLocation(workArea, width, height, stackOffsetY, "bottom_right", 1.0f);
        }

        public static Point ComputePopupLocation(
            Rectangle workArea,
            int width,
            int height,
            int stackOffsetY,
            string position,
            float dpiScale)
        {
            int marginX = (int)Math.Round(16 * dpiScale);
            int marginY = (int)Math.Round(12 * dpiScale);
            int edgePad = (int)Math.Round(8 * dpiScale);
            string pos = (position ?? "bottom_right").Trim().ToLowerInvariant();

            int x;
            int y;
            if (pos == "top_right")
            {
                x = workArea.Right - width - marginX;
                y = workArea.Top + marginY + stackOffsetY;
            }
            else if (pos == "top_left")
            {
                x = workArea.Left + marginX;
                y = workArea.Top + marginY + stackOffsetY;
            }
            else if (pos == "bottom_left")
            {
                x = workArea.Left + marginX;
                y = workArea.Bottom - height - marginY - stackOffsetY;
            }
            else
            {
                x = workArea.Right - width - marginX;
                y = workArea.Bottom - height - marginY - stackOffsetY;
            }

            if (x < workArea.Left + edgePad) x = workArea.Left + edgePad;
            if (x + width > workArea.Right - edgePad) x = Math.Max(workArea.Left + edgePad, workArea.Right - width - edgePad);
            if (y < workArea.Top + edgePad) y = workArea.Top + edgePad;
            if (y + height > workArea.Bottom - edgePad) y = Math.Max(workArea.Top + edgePad, workArea.Bottom - height - edgePad);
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

        /// <summary>
        /// Checks whether the specific target monitor is currently covered by a fullscreen game or video.
        /// On dual-monitor setups where a game is on Primary and popups go to Secondary, this returns false!
        /// On single-monitor setups (where popups target Primary), this cleanly protects fullscreen games/videos.
        /// </summary>
        public static bool IsMonitorRunningFullscreenApp(ScreenRectInfo target)
        {
            if (target == null) return false;
            try
            {
                IntPtr fg = InputHelper.GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;

                string cls = InputHelper.GetWindowClassName(fg);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd")
                {
                    return false;
                }

                Screen fgScreen = Screen.FromHandle(fg);
                if (fgScreen == null || !string.Equals(fgScreen.DeviceName, target.DeviceName, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (InputHelper.IsShellFullscreenBusy())
                {
                    return true;
                }

                InputHelper.RECT r;
                if (!InputHelper.GetWindowRect(fg, out r)) return false;

                bool coversFullBounds =
                    r.Left <= target.Bounds.Left + 2 &&
                    r.Top <= target.Bounds.Top + 2 &&
                    r.Right >= target.Bounds.Right - 2 &&
                    r.Bottom >= target.Bounds.Bottom - 2;

                if (!coversFullBounds) return false;

                // Distinguish true borderless game / fullscreen video from a normal maximized window with auto-hide taskbar
                bool coversTaskbar = target.WorkingArea.Height < target.Bounds.Height - 4
                    || target.WorkingArea.Width < target.Bounds.Width - 4;
                bool borderless = !InputHelper.HasWindowCaption(fg);
                return coversTaskbar || borderless;
            }
            catch
            {
                return false;
            }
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

        public static void ApplyWin11FluentCard(IntPtr hwnd, Color borderColor, bool isLight)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int dark = isLight ? 0 : 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

                int round = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

                // COLORREF format: 0x00BBGGRR
                int colorRef = borderColor.R | (borderColor.G << 8) | (borderColor.B << 16);
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref colorRef, sizeof(int));
            }
            catch { }
        }

        public static void ApplyWin11TitleBarTheme(IntPtr hwnd, bool isLight)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int dark = isLight ? 0 : 1;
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
    /// Smooth Windows 11 style rounded button with ClearType text, hover/press states, DPI scaling, and zero focus-steal.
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

        public FluentButton(string text, Color normalBg, Color hoverBg, Color fg, Color borderColor, bool bold, float dpiScale)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Text = text;
            _normalBg = normalBg;
            _hoverBg = hoverBg;
            _pressBg = Darken(normalBg, 14);
            _borderColor = borderColor;
            _radius = Math.Max(4, (int)Math.Round(6 * dpiScale));
            ForeColor = fg;
            Font = new Font("Malgun Gothic", 8.75f * (96f / 72f) * dpiScale, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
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
            if (c.A == 0) return Color.FromArgb(40, 128, 128, 128);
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
        Welcome,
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
        public bool BypassFullscreenQuiet;
        public ReleaseInfo UpdateRelease;
        public int AutoCloseMs;
    }

    /// <summary>
    /// Native Windows 11 Fluent notification card with 6 selectable themes and Per-Monitor DPI v2 scaling.
    /// Strictly WS_EX_NOACTIVATE / MA_NOACTIVATE (never steals focus from games or browsers).
    /// </summary>
    internal sealed class PopupCardForm : Form
    {
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_ACTIVATE = 1;
        private const int MA_NOACTIVATE = 3;

        public PopupPayload Payload { get; private set; }
        public float DpiScale { get; private set; }
        public bool IsTypingReply { get { return _replyActive; } }
        public event Action<PopupCardForm> OnClosedCard;
        public event Action<string, bool> OnOtpAutoType;
        public event Action<string> OnOtpCopy;
        public event Action<string, string> OnCallAction;
        public event Action<string> OnDismissPhoneNotif;
        public event Action<string> OnFileOpen;
        public event Action<string> OnFileCopyImage;
        public event Action<string> OnFileRevealFolder;
        public event Action<ReleaseInfo> OnUpdateApply;
        public event Action OnOpenQrRequested;
        public event Action<string, string, string> OnSendInlineReply;
        public event Action<PopupCardForm> OnReplyTypingChanged;

        private readonly PopupTheme _theme;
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
        private bool _replyActive = false;
        private bool _replySubmitted = false;
        private IntPtr _selfHwnd = IntPtr.Zero;
        private IntPtr _prevFgBeforeReply = IntPtr.Zero;

        private string _headerText = "";
        private string _titleText = "";
        private string _bodyText = "";
        private Image _thumbImage = null;
        private Rectangle _thumbRect = Rectangle.Empty;

        private FluentButton _autoTypeBtn = null;
        private FluentButton _closeBtn = null;
        private TextBox _replyInput = null;
        private Rectangle _replyFrameRect = Rectangle.Empty;

        private readonly Font _fontHeader;
        private readonly Font _fontTitle;
        private readonly Font _fontCallTitle;
        private readonly Font _fontBody;
        private readonly Font _fontSub;
        private readonly Font _fontOtp;
        private readonly Font _fontMonoSub;

        private int S(int px)
        {
            return (int)Math.Round(px * DpiScale);
        }

        private Font MakeFont(string family, float pt, FontStyle style)
        {
            return new Font(family, pt * (96f / 72f) * DpiScale, style, GraphicsUnit.Pixel);
        }

        public PopupCardForm(PopupPayload payload, PopupTheme theme, float dpiScale, bool enableCountdownAutoType, bool autoEnter)
        {
            Payload = payload;
            _theme = theme ?? PopupTheme.Resolve("fluent_dark");
            DpiScale = (dpiScale >= 1.0f && dpiScale <= 2.5f) ? dpiScale : 1.0f;

            _fontHeader = MakeFont("Malgun Gothic", 8.5f, FontStyle.Bold);
            _fontTitle = MakeFont("Malgun Gothic", 10.5f, FontStyle.Bold);
            _fontCallTitle = MakeFont("Malgun Gothic", 13f, FontStyle.Bold);
            _fontBody = MakeFont("Malgun Gothic", 9.25f, FontStyle.Regular);
            _fontSub = MakeFont("Malgun Gothic", 8.5f, FontStyle.Regular);
            _fontOtp = MakeFont("Consolas", 22f, FontStyle.Bold);
            _fontMonoSub = MakeFont("Consolas", 9.5f, FontStyle.Regular);

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = _theme.SurfaceBg;
            ForeColor = _theme.TextPrimary;
            Opacity = 0.0;

            switch (payload.Kind)
            {
                case PopupKind.Otp:
                    _accentColor = _theme.OtpAccent;
                    _accentSoftBg = _theme.OtpSoftBg;
                    Width = S(360);
                    Height = S(152);
                    _headerText = "인증번호  ·  " + CleanDisplayText(payload.Title, "SMS");
                    _titleText = payload.OtpCode ?? "";
                    _bodyText = CleanDisplayText(payload.Body, "");
                    break;
                case PopupKind.Call:
                    _accentColor = _theme.CallAccent;
                    _accentSoftBg = _theme.CallSoftBg;
                    Width = S(360);
                    Height = S(142);
                    _headerText = payload.CallState == "missed" ? "부재중 전화" : "수신 전화  ·  벨 울리는 중";
                    _titleText = CleanDisplayText(string.IsNullOrEmpty(payload.Title) ? payload.PhoneNumber : payload.Title, "알 수 없는 번호");
                    _bodyText = CleanDisplayText(payload.PhoneNumber, "");
                    if (string.Equals(_titleText, _bodyText, StringComparison.OrdinalIgnoreCase)) _bodyText = "";
                    break;
                case PopupKind.Sms:
                    _accentColor = _theme.SmsAccent;
                    _accentSoftBg = _theme.SmsSoftBg;
                    Width = S(364);
                    Height = (payload.CanReply && !string.IsNullOrEmpty(payload.NotifKey)) ? S(162) : S(132);
                    _headerText = FormatHeader(payload.Subtitle, "메시지", payload.Title);
                    _bodyText = CleanDisplayText(payload.Body, "");
                    break;
                case PopupKind.File:
                    _accentColor = _theme.FileAccent;
                    _accentSoftBg = _theme.FileSoftBg;
                    Width = S(368);
                    Height = S(138);
                    _headerText = CleanDisplayText(payload.Subtitle, "사진 수신");
                    _titleText = CleanDisplayText(payload.Title, "이미지");
                    _bodyText = CleanDisplayText(payload.Body, "");
                    if (payload.IsImage && !string.IsNullOrEmpty(payload.FilePath) && System.IO.File.Exists(payload.FilePath))
                    {
                        int thumbPx = S(60);
                        _thumbImage = LoadSafeThumbnail(payload.FilePath, thumbPx, thumbPx);
                        if (_thumbImage != null)
                        {
                            _thumbRect = new Rectangle(S(16), S(22), thumbPx, thumbPx);
                        }
                    }
                    break;
                case PopupKind.Update:
                    _accentColor = _theme.UpdateAccent;
                    _accentSoftBg = _theme.UpdateSoftBg;
                    Width = S(360);
                    Height = S(136);
                    _headerText = CleanDisplayText(payload.Subtitle, "PhoneB 업데이트");
                    _titleText = CleanDisplayText(payload.Title, "새 버전 출시");
                    _bodyText = CleanDisplayText(payload.Body, "");
                    break;
                case PopupKind.Welcome:
                    _accentColor = _theme.SmsAccent;
                    _accentSoftBg = _theme.SmsSoftBg;
                    Width = S(368);
                    Height = S(138);
                    _headerText = CleanDisplayText(payload.Subtitle, "PhoneB 시작됨");
                    _titleText = CleanDisplayText(payload.Title, "트레이에서 실행 중입니다");
                    _bodyText = CleanDisplayText(payload.Body, "");
                    break;
                default:
                    _accentColor = _theme.AppAccent;
                    _accentSoftBg = _theme.AppSoftBg;
                    Width = S(336);
                    Height = S(78);
                    _headerText = FormatHeader(payload.Subtitle, "알림", payload.Title);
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
                if (_closing || _hovering || _replyActive) return;
                if (Payload.Kind == PopupKind.Call && Payload.CallState == "ringing") return;
                _remainingMs -= 100;
                if (_remainingMs <= 0)
                {
                    BeginFadeOutClose();
                }
                else
                {
                    int barH = Math.Max(3, S(4));
                    Invalidate(new Rectangle(0, Height - barH, Width, barH));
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
            _selfHwnd = Handle;
            DwmNative.ApplyWin11FluentCard(Handle, _theme.SurfaceBorder, _theme.IsLight);
            if (_replyInput != null && !_replyInput.IsDisposed && _replyInput.IsHandleCreated)
            {
                InputHelper.SetTextBoxPlaceholder(_replyInput.Handle, "답장 입력 후 Enter...");
            }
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
                if (_replyInput != null && !_replyInput.IsDisposed && !_replyFrameRect.IsEmpty)
                {
                    Point pt = PointToClient(Cursor.Position);
                    if (_replyFrameRect.Contains(pt))
                    {
                        ActivateForInlineReply();
                        m.Result = (IntPtr)MA_ACTIVATE;
                        return;
                    }
                }
                if (!_replyActive)
                {
                    m.Result = (IntPtr)MA_NOACTIVATE;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        private void ActivateForInlineReply()
        {
            if (_closing || IsDisposed || _replyInput == null || _replyInput.IsDisposed) return;
            if (!_replyActive)
            {
                IntPtr fg = InputHelper.GetForegroundWindow();
                if (fg != IntPtr.Zero && fg != _selfHwnd)
                {
                    _prevFgBeforeReply = fg;
                }
                _replyActive = true;
                // Dynamically strip WS_EX_NOACTIVATE so Windows Korean IME attaches 100% natively!
                InputHelper.SetNoActivateExStyle(_selfHwnd, false);
                DwmNative.ApplyWin11FluentCard(_selfHwnd, _theme.SmsAccent, _theme.IsLight);
                Invalidate();
                Action<PopupCardForm> cb = OnReplyTypingChanged;
                if (cb != null) cb(this);
            }
            if (!IsDisposed && IsHandleCreated)
            {
                BeginInvoke((Action)delegate
                {
                    if (_closing || IsDisposed || _replyInput == null || _replyInput.IsDisposed) return;
                    InputHelper.RestoreForegroundWindow(_selfHwnd);
                    Activate();
                    _replyInput.Focus();
                });
            }
        }

        private void SubmitInlineReply()
        {
            if (_replySubmitted || _closing || IsDisposed || _replyInput == null || _replyInput.IsDisposed) return;
            string text = (_replyInput.Text ?? "").Trim();
            if (string.IsNullOrEmpty(text))
            {
                _replyInput.Focus();
                return;
            }
            _replySubmitted = true;
            IntPtr prev = _prevFgBeforeReply;
            IntPtr self = _selfHwnd;
            string senderLabel = CleanDisplayText(Payload.Title, CleanDisplayText(Payload.Subtitle, "메시지"));
            Action<string, string, string> cb = OnSendInlineReply;
            if (cb != null) cb(Payload.NotifKey ?? "", text, senderLabel);
            FinishCloseImmediate();
            if (prev != IntPtr.Zero && prev != self)
            {
                InputHelper.RestoreForegroundWindow(prev);
            }
        }

        private void CancelInlineReplyAndRestoreFocus()
        {
            IntPtr prev = _prevFgBeforeReply;
            IntPtr self = _selfHwnd;
            FinishCloseImmediate();
            if (prev != IntPtr.Zero && prev != self)
            {
                InputHelper.RestoreForegroundWindow(prev);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && !_replyFrameRect.IsEmpty && _replyFrameRect.Contains(e.Location))
            {
                ActivateForInlineReply();
            }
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
            _closeBtn = new FluentButton("✕", Color.Transparent, _theme.CloseHover, _theme.TextMuted, Color.Transparent, false, DpiScale);
            _closeBtn.Font = MakeFont("Segoe UI", 8.5f, FontStyle.Regular);
            _closeBtn.SetCornerRadius(Math.Max(4, S(5)));
            _closeBtn.SetBounds(Width - S(34), S(10), S(24), S(24));
            _closeBtn.Click += delegate
            {
                if (_replyActive) CancelInlineReplyAndRestoreFocus();
                else BeginFadeOutClose();
            };
            Controls.Add(_closeBtn);

            if (Payload.Kind == PopupKind.Otp)
            {
                int y = S(108);
                _autoTypeBtn = new FluentButton("자동 입력", _theme.OtpBtnBg, _theme.OtpBtnHover,
                    _theme.OtpBtnFg, Color.Transparent, true, DpiScale);
                _autoTypeBtn.SetBounds(S(16), y, S(136), S(30));
                _autoTypeBtn.Click += delegate
                {
                    _countdownTimer.Stop();
                    TriggerOtpAutoType(autoEnter);
                };
                Controls.Add(_autoTypeBtn);

                FluentButton copyBtn = new FluentButton("복사", _theme.SecondaryBtn, _theme.SecondaryHover,
                    _theme.TextPrimary, _theme.SecondaryBorder, false, DpiScale);
                copyBtn.SetBounds(S(160), y, S(88), S(30));
                copyBtn.Click += delegate
                {
                    _countdownTimer.Stop();
                    Action<string> cb = OnOtpCopy;
                    if (cb != null) cb(Payload.OtpCode);
                    copyBtn.Text = "복사됨 ✓";
                };
                Controls.Add(copyBtn);

                FluentButton closeBtn = new FluentButton("닫기", _theme.SecondaryBtn, _theme.SecondaryHover,
                    _theme.TextSecondary, _theme.SecondaryBorder, false, DpiScale);
                closeBtn.SetBounds(S(256), y, S(88), S(30));
                closeBtn.Click += delegate { BeginFadeOutClose(); };
                Controls.Add(closeBtn);
            }
            else if (Payload.Kind == PopupKind.Call)
            {
                int y = S(98);
                FluentButton muteBtn = new FluentButton("벨 무음", _theme.SecondaryBtn, _theme.SecondaryHover,
                    _theme.TextPrimary, _theme.SecondaryBorder, false, DpiScale);
                muteBtn.SetBounds(S(16), y, S(96), S(30));
                muteBtn.Click += delegate
                {
                    Action<string, string> cb = OnCallAction;
                    if (cb != null) cb("silence", Payload.PhoneNumber);
                    muteBtn.Text = "무음 처리됨";
                };
                Controls.Add(muteBtn);

                FluentButton rejectBtn = new FluentButton("거절", _theme.CallRejectBg, _theme.CallRejectHover,
                    _theme.CallRejectFg, Color.Transparent, true, DpiScale);
                rejectBtn.SetBounds(S(120), y, S(96), S(30));
                rejectBtn.Click += delegate
                {
                    Action<string, string> cb = OnCallAction;
                    if (cb != null) cb("reject", Payload.PhoneNumber);
                    BeginFadeOutClose();
                };
                Controls.Add(rejectBtn);

                FluentButton smsBtn = new FluentButton("문자 회신", _theme.SecondaryBtn, _theme.SecondaryHover,
                    _theme.CallSmsFg, _theme.SecondaryBorder, false, DpiScale);
                smsBtn.SetBounds(S(224), y, S(120), S(30));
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
                if (Payload.CanReply && !string.IsNullOrEmpty(Payload.NotifKey))
                {
                    // Native inline reply box directly on the card (0% focus steal on appear; activates with full Korean IME on click!)
                    _replyFrameRect = new Rectangle(S(16), S(84), S(256), S(32));

                    _replyInput = new TextBox();
                    _replyInput.BorderStyle = BorderStyle.None;
                    _replyInput.BackColor = _theme.SecondaryBtn;
                    _replyInput.ForeColor = _theme.TextPrimary;
                    _replyInput.Font = _fontBody;
                    _replyInput.ImeMode = ImeMode.NoControl;
                    _replyInput.MaxLength = 500;
                    _replyInput.SetBounds(S(24), S(92), S(240), S(18));
                    _replyInput.HandleCreated += delegate
                    {
                        InputHelper.SetTextBoxPlaceholder(_replyInput.Handle, "답장 입력 후 Enter...");
                    };
                    _replyInput.MouseDown += delegate
                    {
                        ActivateForInlineReply();
                    };
                    _replyInput.KeyDown += delegate(object s, KeyEventArgs e)
                    {
                        if (e.KeyCode == Keys.Enter)
                        {
                            e.SuppressKeyPress = true;
                            e.Handled = true;
                            if (!IsDisposed && IsHandleCreated)
                            {
                                BeginInvoke((Action)SubmitInlineReply);
                            }
                        }
                        else if (e.KeyCode == Keys.Escape)
                        {
                            e.SuppressKeyPress = true;
                            e.Handled = true;
                            CancelInlineReplyAndRestoreFocus();
                        }
                    };
                    Controls.Add(_replyInput);

                    FluentButton sendBtn = new FluentButton("전송", _theme.SmsBtnBg, _theme.SmsBtnHover,
                        _theme.SmsBtnFg, Color.Transparent, true, DpiScale);
                    sendBtn.SetBounds(S(280), S(84), S(68), S(32));
                    sendBtn.Click += delegate { SubmitInlineReply(); };
                    Controls.Add(sendBtn);

                    int y2 = S(122);
                    FluentButton dismissPhoneBtn = new FluentButton("폰 알림 지우기", _theme.SecondaryBtn, _theme.SecondaryHover,
                        _theme.TextPrimary, _theme.SecondaryBorder, false, DpiScale);
                    dismissPhoneBtn.SetBounds(S(16), y2, S(188), S(28));
                    dismissPhoneBtn.Click += delegate
                    {
                        Action<string> cb = OnDismissPhoneNotif;
                        if (cb != null && !string.IsNullOrEmpty(Payload.NotifKey)) cb(Payload.NotifKey);
                        BeginFadeOutClose();
                    };
                    Controls.Add(dismissPhoneBtn);

                    FluentButton closeBtn = new FluentButton("닫기", _theme.SecondaryBtn, _theme.SecondaryHover,
                        _theme.TextSecondary, _theme.SecondaryBorder, false, DpiScale);
                    closeBtn.SetBounds(S(212), y2, S(136), S(28));
                    closeBtn.Click += delegate
                    {
                        if (_replyActive) CancelInlineReplyAndRestoreFocus();
                        else BeginFadeOutClose();
                    };
                    Controls.Add(closeBtn);
                }
                else
                {
                    int y = S(88);
                    FluentButton dismissPhoneBtn = new FluentButton("폰 알림 지우기", _theme.SecondaryBtn, _theme.SecondaryHover,
                        _theme.TextPrimary, _theme.SecondaryBorder, false, DpiScale);
                    dismissPhoneBtn.SetBounds(S(16), y, S(188), S(30));
                    dismissPhoneBtn.Click += delegate
                    {
                        Action<string> cb = OnDismissPhoneNotif;
                        if (cb != null && !string.IsNullOrEmpty(Payload.NotifKey)) cb(Payload.NotifKey);
                        BeginFadeOutClose();
                    };
                    Controls.Add(dismissPhoneBtn);

                    FluentButton closeBtn = new FluentButton("닫기", _theme.SecondaryBtn, _theme.SecondaryHover,
                        _theme.TextSecondary, _theme.SecondaryBorder, false, DpiScale);
                    closeBtn.SetBounds(S(212), y, S(136), S(30));
                    closeBtn.Click += delegate { BeginFadeOutClose(); };
                    Controls.Add(closeBtn);
                }
            }
            else if (Payload.Kind == PopupKind.File)
            {
                int y = S(94);
                if (Payload.IsImage)
                {
                    FluentButton viewBtn = new FluentButton("바로 보기", _theme.FileBtnBg, _theme.FileBtnHover,
                        _theme.FileBtnFg, Color.Transparent, true, DpiScale);
                    viewBtn.SetBounds(S(16), y, S(114), S(30));
                    viewBtn.Click += delegate
                    {
                        Action<string> cb = OnFileOpen;
                        if (cb != null) cb(Payload.FilePath);
                        BeginFadeOutClose();
                    };
                    Controls.Add(viewBtn);

                    FluentButton copyImgBtn = new FluentButton("이미지 복사", _theme.SecondaryBtn, _theme.SecondaryHover,
                        _theme.FileCopyFg, _theme.SecondaryBorder, false, DpiScale);
                    copyImgBtn.SetBounds(S(138), y, S(118), S(30));
                    copyImgBtn.Click += delegate
                    {
                        Action<string> cb = OnFileCopyImage;
                        if (cb != null) cb(Payload.FilePath);
                        copyImgBtn.Text = "복사됨 ✓";
                    };
                    Controls.Add(copyImgBtn);

                    FluentButton folderBtn = new FluentButton("폴더", _theme.SecondaryBtn, _theme.SecondaryHover,
                        _theme.TextPrimary, _theme.SecondaryBorder, false, DpiScale);
                    folderBtn.SetBounds(S(264), y, S(88), S(30));
                    folderBtn.Click += delegate
                    {
                        Action<string> cb = OnFileRevealFolder;
                        if (cb != null) cb(Payload.FilePath);
                        BeginFadeOutClose();
                    };
                    Controls.Add(folderBtn);
                }
                else
                {
                    FluentButton openBtn = new FluentButton("파일 열기", _theme.FileBtnBg, _theme.FileBtnHover,
                        _theme.FileBtnFg, Color.Transparent, true, DpiScale);
                    openBtn.SetBounds(S(16), y, S(164), S(30));
                    openBtn.Click += delegate
                    {
                        Action<string> cb = OnFileOpen;
                        if (cb != null) cb(Payload.FilePath);
                        BeginFadeOutClose();
                    };
                    Controls.Add(openBtn);

                    FluentButton folderBtn = new FluentButton("폴더 열기", _theme.SecondaryBtn, _theme.SecondaryHover,
                        _theme.TextPrimary, _theme.SecondaryBorder, false, DpiScale);
                    folderBtn.SetBounds(S(188), y, S(164), S(30));
                    folderBtn.Click += delegate
                    {
                        Action<string> cb = OnFileRevealFolder;
                        if (cb != null) cb(Payload.FilePath);
                        BeginFadeOutClose();
                    };
                    Controls.Add(folderBtn);
                }
            }
            else if (Payload.Kind == PopupKind.Update)
            {
                int y = S(92);
                FluentButton updBtn = new FluentButton("지금 자동 업데이트", _theme.UpdateBtnBg, _theme.UpdateBtnHover,
                    _theme.UpdateBtnFg, Color.Transparent, true, DpiScale);
                updBtn.SetBounds(S(16), y, S(210), S(30));
                updBtn.Click += delegate
                {
                    updBtn.Text = "다운로드 중...";
                    Action<ReleaseInfo> cb = OnUpdateApply;
                    if (cb != null) cb(Payload.UpdateRelease);
                };
                Controls.Add(updBtn);

                FluentButton laterBtn = new FluentButton("나중에", _theme.SecondaryBtn, _theme.SecondaryHover,
                    _theme.TextSecondary, _theme.SecondaryBorder, false, DpiScale);
                laterBtn.SetBounds(S(234), y, S(110), S(30));
                laterBtn.Click += delegate { BeginFadeOutClose(); };
                Controls.Add(laterBtn);
            }
            else if (Payload.Kind == PopupKind.Welcome)
            {
                int y = S(94);
                FluentButton qrBtn = new FluentButton("QR 연결 창 열기", _theme.UpdateBtnBg, _theme.UpdateBtnHover,
                    _theme.UpdateBtnFg, Color.Transparent, true, DpiScale);
                qrBtn.SetBounds(S(16), y, S(214), S(30));
                qrBtn.Click += delegate
                {
                    Action cb = OnOpenQrRequested;
                    if (cb != null) cb();
                    BeginFadeOutClose();
                };
                Controls.Add(qrBtn);

                FluentButton okBtn = new FluentButton("닫기", _theme.SecondaryBtn, _theme.SecondaryHover,
                    _theme.TextSecondary, _theme.SecondaryBorder, false, DpiScale);
                okBtn.SetBounds(S(238), y, S(114), S(30));
                okBtn.Click += delegate { BeginFadeOutClose(); };
                Controls.Add(okBtn);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(_theme.SurfaceBg);

            // Subtle Windows 11 top specular highlight line
            using (Pen topHi = new Pen(_theme.TopHighlight, 1f))
            {
                g.DrawLine(topHi, 0, 0, Width, 0);
            }

            if (Payload.Kind == PopupKind.File)
            {
                int textX = S(16);
                if (_thumbImage != null && !_thumbRect.IsEmpty)
                {
                    using (GraphicsPath tp = GdiRounded.CreateRoundedRect(_thumbRect, S(8)))
                    {
                        using (SolidBrush tb = new SolidBrush(_theme.ThumbBg))
                        {
                            g.FillPath(tb, tp);
                        }
                        Region oldClip = g.Clip;
                        g.SetClip(tp);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(_thumbImage, _thumbRect);
                        g.Clip = oldClip;
                        using (Pen borderPen = new Pen(_theme.SurfaceBorder, 1f))
                        {
                            g.DrawPath(borderPen, tp);
                        }
                    }
                    textX = _thumbRect.Right + S(12);
                }

                DrawCategoryIcon(g, textX, S(13), S(20), Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(textX + S(26), S(13), Width - textX - S(66), S(20)),
                    _accentColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _titleText, _fontTitle,
                    new Rectangle(textX, S(37), Width - textX - S(18), S(22)),
                    _theme.TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontSub,
                    new Rectangle(textX, S(61), Width - textX - S(18), S(22)),
                    _theme.TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else if (Payload.Kind == PopupKind.Otp)
            {
                DrawCategoryIcon(g, S(16), S(12), S(22), Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(S(46), S(12), Width - S(88), S(22)),
                    _accentColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _titleText, _fontOtp,
                    new Rectangle(S(16), S(38), Width - S(32), S(38)),
                    _theme.TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontSub,
                    new Rectangle(S(16), S(78), Width - S(32), S(22)),
                    _theme.TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else if (Payload.Kind == PopupKind.Call)
            {
                DrawCategoryIcon(g, S(16), S(12), S(22), Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(S(46), S(12), Width - S(88), S(22)),
                    _accentColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _titleText, _fontCallTitle,
                    new Rectangle(S(16), S(39), Width - S(32), S(28)),
                    _theme.TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontMonoSub,
                    new Rectangle(S(16), S(68), Width - S(32), S(20)),
                    _theme.TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else if (Payload.Kind == PopupKind.Sms)
            {
                DrawCategoryIcon(g, S(16), S(12), S(22), Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(S(46), S(12), Width - S(88), S(22)),
                    _accentColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontBody,
                    new Rectangle(S(16), S(38), Width - S(32), S(40)),
                    _theme.TextPrimary, TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                if (!_replyFrameRect.IsEmpty)
                {
                    using (GraphicsPath inpPath = GdiRounded.CreateRoundedRect(_replyFrameRect, Math.Max(4, S(6))))
                    {
                        using (SolidBrush bg = new SolidBrush(_theme.SecondaryBtn))
                        {
                            g.FillPath(bg, inpPath);
                        }
                        Color bCol = _replyActive ? _theme.SmsAccent : _theme.SecondaryBorder;
                        using (Pen bp = new Pen(bCol, _replyActive ? 1.4f : 1f))
                        {
                            g.DrawPath(bp, inpPath);
                        }
                    }
                }
            }
            else if (Payload.Kind == PopupKind.Update || Payload.Kind == PopupKind.Welcome)
            {
                DrawCategoryIcon(g, S(16), S(12), S(22), Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(S(46), S(12), Width - S(88), S(22)),
                    _accentColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _titleText, _fontTitle,
                    new Rectangle(S(16), S(38), Width - S(32), S(22)),
                    _theme.TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontSub,
                    new Rectangle(S(16), S(62), Width - S(32), S(24)),
                    _theme.TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else
            {
                DrawCategoryIcon(g, S(14), S(15), S(22), Payload.Kind);
                TextRenderer.DrawText(g, _headerText, _fontHeader,
                    new Rectangle(S(44), S(13), Width - S(84), S(20)),
                    _theme.TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, _bodyText, _fontBody,
                    new Rectangle(S(44), S(35), Width - S(58), S(34)),
                    _theme.TextPrimary, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            // Bottom subtle remaining-time hairline bar
            if (_totalMs > 0 && !(Payload.Kind == PopupKind.Call && Payload.CallState == "ringing"))
            {
                double frac = Math.Max(0.0, Math.Min(1.0, (double)_remainingMs / _totalMs));
                int barW = (int)(Width * frac);
                int barH = Math.Max(2, S(2));
                using (SolidBrush track = new SolidBrush(_theme.ProgressTrack))
                {
                    g.FillRectangle(track, 0, Height - barH, Width, barH);
                }
                if (barW > 0)
                {
                    using (SolidBrush prog = new SolidBrush(_accentColor))
                    {
                        g.FillRectangle(prog, 0, Height - barH, barW, barH);
                    }
                }
            }
        }

        private void DrawCategoryIcon(Graphics g, int x, int y, int size, PopupKind kind)
        {
            Rectangle badge = new Rectangle(x, y, size, size);
            using (GraphicsPath bp = GdiRounded.CreateRoundedRect(badge, Math.Max(4, S(6))))
            using (SolidBrush bg = new SolidBrush(_accentSoftBg))
            {
                g.FillPath(bg, bp);
            }

            float cx = x + size / 2f;
            float cy = y + size / 2f;
            float sc = size / 22f;
            using (Pen p = new Pen(_accentColor, Math.Max(1.4f, 1.6f * sc)))
            using (SolidBrush b = new SolidBrush(_accentColor))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;

                if (kind == PopupKind.Otp)
                {
                    g.DrawArc(p, cx - 3f * sc, cy - 5.5f * sc, 6f * sc, 6f * sc, 180, 180);
                    g.DrawRectangle(p, cx - 4.5f * sc, cy - 1.5f * sc, 9f * sc, 6.5f * sc);
                }
                else if (kind == PopupKind.Call)
                {
                    g.DrawArc(p, cx - 5f * sc, cy - 5f * sc, 10f * sc, 10f * sc, 200, 140);
                    g.FillEllipse(b, cx - 5.5f * sc, cy + 0.5f * sc, 3.2f * sc, 3.2f * sc);
                    g.FillEllipse(b, cx + 2.3f * sc, cy + 0.5f * sc, 3.2f * sc, 3.2f * sc);
                }
                else if (kind == PopupKind.Sms)
                {
                    Rectangle r = new Rectangle((int)(cx - 5.5f * sc), (int)(cy - 4.5f * sc), (int)(11 * sc), (int)(8 * sc));
                    using (GraphicsPath sp = GdiRounded.CreateRoundedRect(r, Math.Max(2, (int)(3 * sc))))
                    {
                        g.DrawPath(p, sp);
                    }
                    g.DrawLine(p, cx - 2.5f * sc, cy + 3.5f * sc, cx - 4.5f * sc, cy + 6f * sc);
                }
                else if (kind == PopupKind.File)
                {
                    if (Payload != null && !Payload.IsImage)
                    {
                        // Clean document icon for general files
                        g.DrawRectangle(p, cx - 4.2f * sc, cy - 5.2f * sc, 8.4f * sc, 10.4f * sc);
                        g.DrawLine(p, cx - 2.2f * sc, cy - 1.5f * sc, cx + 2.2f * sc, cy - 1.5f * sc);
                        g.DrawLine(p, cx - 2.2f * sc, cy + 1.2f * sc, cx + 2.2f * sc, cy + 1.2f * sc);
                        g.DrawLine(p, cx - 2.2f * sc, cy + 3.5f * sc, cx + 0.8f * sc, cy + 3.5f * sc);
                    }
                    else
                    {
                        g.DrawRectangle(p, cx - 5f * sc, cy - 4.5f * sc, 10f * sc, 9f * sc);
                        g.DrawLines(p, new PointF[]
                        {
                            new PointF(cx - 4f * sc, cy + 3f * sc),
                            new PointF(cx - 1.2f * sc, cy - 0.5f * sc),
                            new PointF(cx + 1.2f * sc, cy + 1.5f * sc),
                            new PointF(cx + 3f * sc, cy - 1f * sc),
                            new PointF(cx + 4.5f * sc, cy + 3f * sc)
                        });
                    }
                }
                else if (kind == PopupKind.Update)
                {
                    g.DrawLine(p, cx, cy - 4.5f * sc, cx, cy + 2f * sc);
                    g.DrawLine(p, cx - 3.2f * sc, cy - 0.8f * sc, cx, cy + 2.4f * sc);
                    g.DrawLine(p, cx + 3.2f * sc, cy - 0.8f * sc, cx, cy + 2.4f * sc);
                    g.DrawLine(p, cx - 4.5f * sc, cy + 4.5f * sc, cx + 4.5f * sc, cy + 4.5f * sc);
                }
                else if (kind == PopupKind.Welcome)
                {
                    // Clean phone frame + center dot
                    g.DrawRectangle(p, cx - 3.8f * sc, cy - 5.2f * sc, 7.6f * sc, 10.4f * sc);
                    g.FillEllipse(b, cx - 1.5f * sc, cy - 1.5f * sc, 3f * sc, 3f * sc);
                }
                else
                {
                    g.DrawArc(p, cx - 4f * sc, cy - 4.5f * sc, 8f * sc, 8f * sc, 180, 180);
                    g.DrawLine(p, cx - 4f * sc, cy - 0.5f * sc, cx - 5f * sc, cy + 3f * sc);
                    g.DrawLine(p, cx + 4f * sc, cy - 0.5f * sc, cx + 5f * sc, cy + 3f * sc);
                    g.DrawLine(p, cx - 5f * sc, cy + 3f * sc, cx + 5f * sc, cy + 3f * sc);
                    g.FillEllipse(b, cx - 1.3f * sc, cy + 3.6f * sc, 2.6f * sc, 2.6f * sc);
                }
            }
        }

        public static string CleanDisplayText(string raw, string fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(raw.Length);
            bool prevSpace = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsSurrogate(c)) continue;
                if (c == '\uFE0E' || c == '\uFE0F' || c == '\uFFFC' || c == '\uFFFD') continue;
                System.Globalization.UnicodeCategory cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat == System.Globalization.UnicodeCategory.Format) continue;
                if (cat == System.Globalization.UnicodeCategory.Control || c == '\u3000' || char.IsWhiteSpace(c))
                {
                    if (sb.Length > 0 && !prevSpace)
                    {
                        sb.Append(' ');
                        prevSpace = true;
                    }
                    continue;
                }
                sb.Append(c);
                prevSpace = false;
            }
            string cleaned = sb.ToString().Trim();
            return string.IsNullOrEmpty(cleaned) ? fallback : cleaned;
        }

        public static string FormatHeader(string subtitle, string defaultSubtitle, string title)
        {
            string sub = CleanDisplayText(subtitle, defaultSubtitle);
            string ttl = CleanDisplayText(title, "");
            if (string.IsNullOrEmpty(ttl) || string.Equals(sub, ttl, StringComparison.OrdinalIgnoreCase))
            {
                return sub;
            }
            return sub + "  ·  " + ttl;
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
            string cleanNum = CleanDisplayText(number, "");
            string cleanTitle = CleanDisplayText(title, "");
            if (!string.IsNullOrEmpty(cleanNum))
            {
                Payload.PhoneNumber = cleanNum;
                _bodyText = cleanNum;
            }
            if (!string.IsNullOrEmpty(cleanTitle))
            {
                _titleText = cleanTitle;
            }
            else if (!string.IsNullOrEmpty(cleanNum) && _titleText == "알 수 없는 번호")
            {
                _titleText = cleanNum;
            }
            if (string.Equals(_titleText, _bodyText, StringComparison.OrdinalIgnoreCase)) _bodyText = "";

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

        public void UpdateIncomingMessage(string subtitle, string title, string body)
        {
            if (!string.IsNullOrEmpty(subtitle) || !string.IsNullOrEmpty(title))
            {
                _headerText = FormatHeader(
                    string.IsNullOrEmpty(subtitle) ? Payload.Subtitle : subtitle,
                    "메시지",
                    string.IsNullOrEmpty(title) ? Payload.Title : title);
            }
            if (!string.IsNullOrEmpty(body))
            {
                Payload.Body = body;
                _bodyText = CleanDisplayText(body, _bodyText);
            }
            _remainingMs = _totalMs;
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
        public event Action<string, string, string> OnSendQuickReply;
        public event Action<string> OnFileOpen;
        public event Action<string> OnFileCopyImage;
        public event Action<string> OnFileRevealFolder;
        public event Action<ReleaseInfo> OnUpdateApply;
        public event Action OnOpenQrRequested;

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
                if (payload.CallState != "ringing" && payload.CallState != "missed") return;
            }

            // If a follow-up message arrives from the exact same chat notification currently open, update it in-place
            // so the user never loses typed text and never gets duplicate stacked cards for the same room!
            if (payload.Kind == PopupKind.Sms && !string.IsNullOrEmpty(payload.NotifKey))
            {
                for (int i = 0; i < _cards.Count; i++)
                {
                    if (_cards[i].Payload.Kind == PopupKind.Sms
                        && string.Equals(_cards[i].Payload.NotifKey, payload.NotifKey, StringComparison.Ordinal))
                    {
                        _cards[i].UpdateIncomingMessage(payload.Subtitle, payload.Title, payload.Body);
                        return;
                    }
                }
            }

            ScreenRectInfo[] screens = MonitorRouter.GetCurrentScreens();
            ScreenRectInfo fgMon = MonitorRouter.GetForegroundScreen();
            bool isOtp = payload.Kind == PopupKind.Otp;
            ScreenRectInfo target = MonitorRouter.SelectTargetMonitor(
                screens, _store.Data.monitor_policy, fgMon, isOtp);

            // Smart single-monitor fullscreen quiet mode: suppress general App/SMS toasts if the target monitor is covered by a fullscreen game/video
            bool isNonCritical = payload.Kind == PopupKind.App || payload.Kind == PopupKind.Sms;
            if (isNonCritical && !payload.BypassFullscreenQuiet && _store.Data.fullscreen_quiet_mode)
            {
                if (MonitorRouter.IsMonitorRunningFullscreenApp(target))
                {
                    return;
                }
            }

            while (_cards.Count >= MaxStack)
            {
                int evictIdx = -1;
                for (int i = 0; i < _cards.Count; i++)
                {
                    if (_cards[i].IsTypingReply) continue;
                    if (_cards[i].Payload.Kind == PopupKind.App || _cards[i].Payload.Kind == PopupKind.Sms)
                    {
                        evictIdx = i;
                        break;
                    }
                }
                if (evictIdx < 0)
                {
                    for (int i = 0; i < _cards.Count; i++)
                    {
                        if (!_cards[i].IsTypingReply) { evictIdx = i; break; }
                    }
                }
                if (evictIdx < 0) break;
                PopupCardForm old = _cards[evictIdx];
                _cards.RemoveAt(evictIdx);
                old.CloseCard();
            }

            float dpiScale = MonitorRouter.GetMonitorDpiScale(target);
            PopupTheme theme = PopupTheme.Resolve(_store.Data.ui_theme);
            bool countdownMode = _store.Data.otp_auto_type_mode == "countdown_3s";
            PopupCardForm card = new PopupCardForm(payload, theme, dpiScale, countdownMode, _store.Data.otp_auto_enter);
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
            card.OnOpenQrRequested += delegate
            {
                Action cb = OnOpenQrRequested;
                if (cb != null) cb();
            };
            card.OnSendInlineReply += delegate(string key, string text, string senderLabel)
            {
                Action<string, string, string> cb = OnSendQuickReply;
                if (cb != null) cb(key, text, senderLabel);
            };
            card.OnReplyTypingChanged += delegate(PopupCardForm typingCard)
            {
                RepositionCards();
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
                if (_cards[i].IsTypingReply) continue;
                if (_cards[i].Payload.NotifKey == notifKey)
                {
                    _cards[i].BeginFadeOutClose();
                }
            }
        }

        public void DismissAll()
        {
            List<PopupCardForm> snap = new List<PopupCardForm>(_cards);
            _cards.Clear();
            for (int i = 0; i < snap.Count; i++)
            {
                try { snap[i].CloseCard(); } catch { }
            }
        }

        public void RefreshLayout()
        {
            RepositionCards();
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
            string pos = _store.Data.popup_position;

            Dictionary<string, int> offsetByMon = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            // Pass 1: Pin any card currently being typed in at the base slot so incoming cards NEVER cover or bump it!
            for (int pass = 0; pass < 2; pass++)
            {
                bool wantTyping = (pass == 0);
                for (int i = 0; i < _cards.Count; i++)
                {
                    PopupCardForm c = _cards[i];
                    if (c.IsTypingReply != wantTyping) continue;

                    bool isOtp = c.Payload.Kind == PopupKind.Otp;
                    ScreenRectInfo target = MonitorRouter.SelectTargetMonitor(
                        screens, _store.Data.monitor_policy, fgMon, isOtp);

                    string key = target.DeviceName ?? "DEFAULT";
                    int stackOffset = 0;
                    offsetByMon.TryGetValue(key, out stackOffset);

                    Point pt = MonitorRouter.ComputePopupLocation(target.WorkingArea, c.Width, c.Height, stackOffset, pos, c.DpiScale);
                    c.Location = pt;

                    int gap = Math.Max(8, (int)Math.Round(10 * c.DpiScale));
                    offsetByMon[key] = stackOffset + c.Height + gap;
                }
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
