using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PhoneB
{
    internal static class InputHelper
    {
        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private const ushort VK_RETURN = 0x0D;
        private const int PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const int WS_CAPTION = 0x00C00000;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const uint EM_SETCUEBANNER = 0x1501;
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int MDT_EFFECTIVE_DPI = 0;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int pquns);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        public static void EnablePerMonitorDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
                if (!SetProcessDpiAwarenessContext(new IntPtr(-4)))
                {
                    SetProcessDPIAware();
                }
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }
        }

        public static float GetDpiScaleAtPoint(int x, int y)
        {
            try
            {
                POINT pt = new POINT { X = x, Y = y };
                IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
                if (hMon != IntPtr.Zero)
                {
                    uint dx, dy;
                    if (GetDpiForMonitor(hMon, MDT_EFFECTIVE_DPI, out dx, out dy) == 0 && dx >= 96 && dx <= 384)
                    {
                        return dx / 96.0f;
                    }
                }
            }
            catch { }
            return 1.0f;
        }

        public static string GetWindowClassName(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            try
            {
                System.Text.StringBuilder sb = new System.Text.StringBuilder(128);
                int len = GetClassName(hwnd, sb, sb.Capacity);
                return len > 0 ? sb.ToString() : "";
            }
            catch { return ""; }
        }

        public static bool HasWindowCaption(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return true;
            try
            {
                int style = GetWindowLong(hwnd, GWL_STYLE);
                return (style & WS_CAPTION) == WS_CAPTION;
            }
            catch { return true; }
        }

        public static void SetNoActivateExStyle(IntPtr hwnd, bool noActivate)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                int next = noActivate ? (ex | WS_EX_NOACTIVATE) : (ex & ~WS_EX_NOACTIVATE);
                if (next != ex)
                {
                    SetWindowLong(hwnd, GWL_EXSTYLE, next);
                }
            }
            catch { }
        }

        public static void SetTextBoxPlaceholder(IntPtr textBoxHwnd, string placeholder)
        {
            if (textBoxHwnd == IntPtr.Zero) return;
            try
            {
                // wParam = 1 keeps cue banner visible even when focused until first character is typed
                SendMessage(textBoxHwnd, EM_SETCUEBANNER, (IntPtr)1, placeholder ?? "");
            }
            catch { }
        }

        public static bool IsShellFullscreenBusy()
        {
            try
            {
                int state;
                if (SHQueryUserNotificationState(out state) == 0)
                {
                    // 2 = QUNS_BUSY, 3 = QUNS_RUNNING_D3D_FULL_SCREEN, 4 = QUNS_PRESENTATION_MODE
                    return state == 2 || state == 3 || state == 4;
                }
            }
            catch { }
            return false;
        }

        public static string GetForegroundProcessName()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return "";
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return "";
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return p.ProcessName ?? "";
                }
            }
            catch
            {
                return "";
            }
        }

        public static void RestoreForegroundWindow(IntPtr targetHwnd)
        {
            if (targetHwnd == IntPtr.Zero || !IsWindow(targetHwnd)) return;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == targetHwnd) return;
                uint dummy;
                uint fgTid = GetWindowThreadProcessId(fg, out dummy);
                uint curTid = GetCurrentThreadId();
                bool attached = false;
                if (fgTid != 0 && fgTid != curTid)
                {
                    attached = AttachThreadInput(curTid, fgTid, true);
                }
                SetForegroundWindow(targetHwnd);
                if (attached)
                {
                    AttachThreadInput(curTid, fgTid, false);
                }
            }
            catch { }
        }

        /// <summary>
        /// Types ASCII/Unicode OTP text directly into the currently focused window via SendInput.
        /// Returns true if all key events were injected.
        /// </summary>
        public static bool TypeText(string text, bool pressEnter)
        {
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                int totalKeys = text.Length + (pressEnter ? 1 : 0);
                INPUT[] inputs = new INPUT[totalKeys * 2];
                int idx = 0;

                for (int i = 0; i < text.Length; i++)
                {
                    char ch = text[i];
                    inputs[idx++] = MakeUnicodeKey(ch, false);
                    inputs[idx++] = MakeUnicodeKey(ch, true);
                }

                if (pressEnter)
                {
                    inputs[idx++] = MakeVkKey(VK_RETURN, false);
                    inputs[idx++] = MakeVkKey(VK_RETURN, true);
                }

                uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
                return sent == (uint)inputs.Length;
            }
            catch
            {
                return false;
            }
        }

        private static INPUT MakeUnicodeKey(char ch, bool keyUp)
        {
            INPUT inp = new INPUT();
            inp.type = INPUT_KEYBOARD;
            inp.U.ki.wVk = 0;
            inp.U.ki.wScan = (ushort)ch;
            inp.U.ki.dwFlags = KEYEVENTF_UNICODE | (keyUp ? KEYEVENTF_KEYUP : 0);
            inp.U.ki.time = 0;
            inp.U.ki.dwExtraInfo = IntPtr.Zero;
            return inp;
        }

        private static INPUT MakeVkKey(ushort vk, bool keyUp)
        {
            INPUT inp = new INPUT();
            inp.type = INPUT_KEYBOARD;
            inp.U.ki.wVk = vk;
            inp.U.ki.wScan = 0;
            inp.U.ki.dwFlags = keyUp ? KEYEVENTF_KEYUP : 0;
            inp.U.ki.time = 0;
            inp.U.ki.dwExtraInfo = IntPtr.Zero;
            return inp;
        }
    }
}
