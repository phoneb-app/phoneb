using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PhoneB
{
    internal static class HotkeySpec
    {
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;

        public static bool IsDisabled(string spec)
        {
            if (string.IsNullOrWhiteSpace(spec)) return true;
            string s = spec.Trim();
            return string.Equals(s, "none", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase)
                || s == "없음";
        }

        public static bool IsStandaloneAllowedKey(Keys key)
        {
            return (key >= Keys.F1 && key <= Keys.F12)
                || key == Keys.Pause
                || key == Keys.Scroll
                || key == Keys.Insert;
        }

        public static bool TryParse(string spec, out uint mods, out uint vk, out string normalized)
        {
            mods = 0;
            vk = 0;
            normalized = "";
            if (IsDisabled(spec)) return false;

            string[] parts = spec.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            Keys mainKey = Keys.None;
            for (int i = 0; i < parts.Length; i++)
            {
                string tok = parts[i].Trim();
                if (string.IsNullOrEmpty(tok)) continue;
                string low = tok.ToLowerInvariant();
                if (low == "ctrl" || low == "control") { mods |= MOD_CONTROL; continue; }
                if (low == "alt") { mods |= MOD_ALT; continue; }
                if (low == "shift") { mods |= MOD_SHIFT; continue; }
                if (low == "win" || low == "windows") { mods |= MOD_WIN; continue; }

                if (tok.Length == 1 && tok[0] >= '0' && tok[0] <= '9')
                {
                    mainKey = (Keys)((int)Keys.D0 + (tok[0] - '0'));
                }
                else
                {
                    try
                    {
                        mainKey = (Keys)Enum.Parse(typeof(Keys), tok, true);
                    }
                    catch
                    {
                        return false;
                    }
                }
            }

            if (mainKey == Keys.None || IsModifierKey(mainKey)) return false;
            if (mods == 0 && !IsStandaloneAllowedKey(mainKey)) return false;

            vk = (uint)mainKey;
            normalized = Format(mods, mainKey);
            return true;
        }

        public static bool IsModifierKey(Keys k)
        {
            return k == Keys.ControlKey || k == Keys.LControlKey || k == Keys.RControlKey
                || k == Keys.ShiftKey || k == Keys.LShiftKey || k == Keys.RShiftKey
                || k == Keys.Menu || k == Keys.LMenu || k == Keys.RMenu
                || k == Keys.LWin || k == Keys.RWin;
        }

        public static string Format(uint mods, Keys key)
        {
            List<string> parts = new List<string>();
            if ((mods & MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((mods & MOD_ALT) != 0) parts.Add("Alt");
            if ((mods & MOD_SHIFT) != 0) parts.Add("Shift");
            if ((mods & MOD_WIN) != 0) parts.Add("Win");

            string keyName;
            if (key >= Keys.D0 && key <= Keys.D9)
            {
                keyName = ((char)('0' + (key - Keys.D0))).ToString();
            }
            else
            {
                keyName = key.ToString();
            }
            parts.Add(keyName);
            return string.Join("+", parts.ToArray());
        }

        public static string FormatDisplay(string spec)
        {
            uint m, v;
            string norm;
            if (TryParse(spec, out m, out v, out norm)) return norm;
            return "없음";
        }
    }

    internal sealed class ClipboardBridge : NativeWindow, IDisposable
    {
        private const int WM_CLIPBOARDUPDATE = 0x031D;
        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_HANDOFF_ID = 0x4801;
        private const int HOTKEY_SEND_CLIP_ID = 0x4802;
        private const int HOTKEY_PRIVACY_ID = 0x4803;
        private const int MaxTextBytes = 256 * 1024;
        private const int MaxImageBytes = 5 * 1024 * 1024;

        private static readonly HashSet<string> PasswordManagers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "keepass", "keepassxc", "bitwarden", "1password", "lastpass", "dashlane", "enpass", "roboform"
        };

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterClipboardFormat(string lpszFormat);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsClipboardFormatAvailable(uint format);

        private readonly uint _fmtExcludeMonitor;
        private readonly uint _fmtExcludeHistory;
        private readonly ConfigStore _store;

        private string _lastSuppressedHash = "";
        private long _suppressUntilMs = 0;

        // OTP safe restore state
        private string _activeOtpCode = null;
        private string _prevClipboardText = null;
        private bool _prevWasText = false;
        private readonly Timer _otpRestoreTimer;

        public event Action<string, string, string, string> OnLocalClipboardChanged; // kind, text, imageB64, sha256
        public event Action OnHandoffHotkeyPressed;
        public event Action OnSendClipboardHotkeyPressed;
        public event Action OnPrivacyHotkeyPressed;

        public ClipboardBridge(ConfigStore store)
        {
            _store = store;
            _fmtExcludeMonitor = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
            _fmtExcludeHistory = RegisterClipboardFormat("CanIncludeInClipboardHistory");

            CreateParams cp = new CreateParams();
            cp.Caption = "PhoneBClipboardSink";
            CreateHandle(cp);

            AddClipboardFormatListener(Handle);
            ApplyHotkeys(out _lastHotkeyError);

            _otpRestoreTimer = new Timer();
            _otpRestoreTimer.Tick += OnOtpRestoreTimerTick;
        }

        private string _lastHotkeyError = "";
        public string LastHotkeyError { get { return _lastHotkeyError; } }

        public void SuspendHotkeys()
        {
            if (Handle == IntPtr.Zero) return;
            try { InputHelper.UnregisterHotKey(Handle, HOTKEY_SEND_CLIP_ID); } catch { }
            try { InputHelper.UnregisterHotKey(Handle, HOTKEY_HANDOFF_ID); } catch { }
            try { InputHelper.UnregisterHotKey(Handle, HOTKEY_PRIVACY_ID); } catch { }
        }

        public bool ApplyHotkeys(out string errorMessage)
        {
            errorMessage = "";
            if (Handle == IntPtr.Zero) return true;

            try { InputHelper.UnregisterHotKey(Handle, HOTKEY_SEND_CLIP_ID); } catch { }
            try { InputHelper.UnregisterHotKey(Handle, HOTKEY_HANDOFF_ID); } catch { }
            try { InputHelper.UnregisterHotKey(Handle, HOTKEY_PRIVACY_ID); } catch { }

            List<string> failed = new List<string>();
            uint sendMods, sendVk;
            string sendNorm;
            if (HotkeySpec.TryParse(_store.Data.hotkey_send_clipboard, out sendMods, out sendVk, out sendNorm))
            {
                if (!InputHelper.RegisterHotKey(Handle, HOTKEY_SEND_CLIP_ID, sendMods, sendVk))
                {
                    failed.Add("클립보드 전송(" + sendNorm + ")");
                }
            }

            uint urlMods, urlVk;
            string urlNorm;
            if (HotkeySpec.TryParse(_store.Data.hotkey_handoff_url, out urlMods, out urlVk, out urlNorm))
            {
                if (!InputHelper.RegisterHotKey(Handle, HOTKEY_HANDOFF_ID, urlMods, urlVk))
                {
                    failed.Add("URL 열기(" + urlNorm + ")");
                }
            }

            uint privMods, privVk;
            string privNorm;
            if (HotkeySpec.TryParse(_store.Data.hotkey_toggle_privacy, out privMods, out privVk, out privNorm))
            {
                if (!InputHelper.RegisterHotKey(Handle, HOTKEY_PRIVACY_ID, privMods, privVk))
                {
                    failed.Add("프라이버시 모드(" + privNorm + ")");
                }
            }

            if (failed.Count > 0)
            {
                errorMessage = "다른 프로그램에서 이미 사용 중: " + string.Join(", ", failed.ToArray());
                _lastHotkeyError = errorMessage;
                return false;
            }
            _lastHotkeyError = "";
            return true;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_CLIPBOARDUPDATE)
            {
                HandleClipboardUpdate();
            }
            else if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_HANDOFF_ID)
                {
                    Action cb = OnHandoffHotkeyPressed;
                    if (cb != null) cb();
                }
                else if (id == HOTKEY_SEND_CLIP_ID)
                {
                    Action cb = OnSendClipboardHotkeyPressed;
                    if (cb != null) cb();
                }
                else if (id == HOTKEY_PRIVACY_ID)
                {
                    Action cb = OnPrivacyHotkeyPressed;
                    if (cb != null) cb();
                }
            }
            base.WndProc(ref m);
        }

        private void HandleClipboardUpdate()
        {
            if (!_store.Data.pc_to_phone_clipboard_auto) return;

            try
            {
                // Respect Windows privacy exclusion formats
                if (_fmtExcludeMonitor != 0 && IsClipboardFormatAvailable(_fmtExcludeMonitor))
                {
                    return;
                }

                // Skip password managers
                string fgProc = InputHelper.GetForegroundProcessName();
                if (!string.IsNullOrEmpty(fgProc) && PasswordManagers.Contains(fgProc))
                {
                    return;
                }

                long now = CryptoUtil.UnixTimeMilliseconds();

                if (Clipboard.ContainsText())
                {
                    string text = Clipboard.GetText();
                    if (string.IsNullOrEmpty(text)) return;
                    if (text.Length > MaxTextBytes) return;

                    // Do not echo back active OTP to phone
                    if (!string.IsNullOrEmpty(_activeOtpCode) && text == _activeOtpCode) return;

                    string hash = CryptoUtil.Sha256Hex(text);
                    if (hash == _lastSuppressedHash && now <= _suppressUntilMs) return;
                    if (hash == _lastSuppressedHash) return;

                    _lastSuppressedHash = hash;
                    Action<string, string, string, string> cb = OnLocalClipboardChanged;
                    if (cb != null) cb("text", text, null, hash);
                }
                else if (_store.Data.clipboard_image_enabled && Clipboard.ContainsImage())
                {
                    using (Image img = Clipboard.GetImage())
                    {
                        if (img == null) return;
                        using (MemoryStream ms = new MemoryStream())
                        {
                            img.Save(ms, ImageFormat.Png);
                            byte[] png = ms.ToArray();
                            if (png.Length == 0 || png.Length > MaxImageBytes) return;
                            string hash = CryptoUtil.Sha256Hex(png);
                            if (hash == _lastSuppressedHash && now <= _suppressUntilMs) return;
                            if (hash == _lastSuppressedHash) return;

                            _lastSuppressedHash = hash;
                            string b64 = Convert.ToBase64String(png);
                            Action<string, string, string, string> cb = OnLocalClipboardChanged;
                            if (cb != null) cb("image", null, b64, hash);
                        }
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// Copies OTP to Windows clipboard while preserving pre-OTP user text and scheduling safe conditional restore.
        /// </summary>
        public void SetOtpWithAutoRestore(string otpCode, int restoreSeconds)
        {
            if (string.IsNullOrEmpty(otpCode)) return;
            try
            {
                // Preserve original pre-OTP clipboard only if no OTP is already active
                if (string.IsNullOrEmpty(_activeOtpCode))
                {
                    if (Clipboard.ContainsText())
                    {
                        _prevClipboardText = Clipboard.GetText();
                        _prevWasText = true;
                    }
                    else
                    {
                        _prevClipboardText = null;
                        _prevWasText = false;
                    }
                }

                _activeOtpCode = otpCode;
                SetClipboardTextSuppressed(otpCode);

                _otpRestoreTimer.Stop();
                _otpRestoreTimer.Interval = Math.Max(1000, restoreSeconds * 1000);
                _otpRestoreTimer.Start();
            }
            catch { }
        }

        public void TriggerEarlyOtpRestore(int delaySec)
        {
            if (string.IsNullOrEmpty(_activeOtpCode)) return;
            _otpRestoreTimer.Stop();
            _otpRestoreTimer.Interval = Math.Max(500, delaySec * 1000);
            _otpRestoreTimer.Start();
        }

        private void OnOtpRestoreTimerTick(object sender, EventArgs e)
        {
            _otpRestoreTimer.Stop();
            string expectedOtp = _activeOtpCode;
            string prevText = _prevClipboardText;
            bool prevWasText = _prevWasText;

            // Immediately wipe OTP reference from memory
            _activeOtpCode = null;
            _prevClipboardText = null;
            _prevWasText = false;

            if (string.IsNullOrEmpty(expectedOtp)) return;

            try
            {
                // Safety guard: ONLY restore/clear if current clipboard STILL contains the OTP!
                if (Clipboard.ContainsText())
                {
                    string current = Clipboard.GetText();
                    if (current == expectedOtp)
                    {
                        if (prevWasText && !string.IsNullOrEmpty(prevText))
                        {
                            SetClipboardTextSuppressed(prevText);
                        }
                        else
                        {
                            _suppressUntilMs = CryptoUtil.UnixTimeMilliseconds() + 600;
                            Clipboard.Clear();
                        }
                    }
                }
            }
            catch { }
        }

        public bool ApplyIncomingImageBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 20 * 1024 * 1024) return false;
            try
            {
                _lastSuppressedHash = CryptoUtil.Sha256Hex(bytes);
                _suppressUntilMs = CryptoUtil.UnixTimeMilliseconds() + 1000;
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image img = Image.FromStream(ms))
                using (Bitmap bmp = new Bitmap(img))
                {
                    Clipboard.SetImage(bmp);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool ApplyIncomingImageFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;
            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                return ApplyIncomingImageBytes(bytes);
            }
            catch
            {
                return false;
            }
        }

        public void ApplyIncomingClipboard(string kind, string text, string imageB64)
        {
            try
            {
                if (kind == "text" && !string.IsNullOrEmpty(text))
                {
                    SetClipboardTextSuppressed(text);
                }
                else if (kind == "image" && !string.IsNullOrEmpty(imageB64))
                {
                    byte[] bytes = Convert.FromBase64String(imageB64);
                    ApplyIncomingImageBytes(bytes);
                }
            }
            catch { }
        }

        public void SetClipboardTextSuppressed(string text)
        {
            if (text == null) return;
            _lastSuppressedHash = CryptoUtil.Sha256Hex(text);
            _suppressUntilMs = CryptoUtil.UnixTimeMilliseconds() + 800;
            try
            {
                Clipboard.SetText(text);
            }
            catch
            {
                // Retry once in case another app briefly holds clipboard lock
                try
                {
                    System.Threading.Thread.Sleep(40);
                    Clipboard.SetText(text);
                }
                catch { }
            }
        }

        public string GetCurrentClipboardText()
        {
            try
            {
                if (!Clipboard.ContainsText()) return null;
                string txt = Clipboard.GetText();
                if (string.IsNullOrEmpty(txt) || txt.Length > MaxTextBytes) return null;
                return txt;
            }
            catch { }
            return null;
        }

        public List<string> GetCurrentClipboardFiles()
        {
            List<string> files = new List<string>();
            try
            {
                if (!Clipboard.ContainsFileDropList()) return files;
                System.Collections.Specialized.StringCollection list = Clipboard.GetFileDropList();
                if (list == null) return files;
                for (int i = 0; i < list.Count; i++)
                {
                    string path = list[i];
                    if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                    files.Add(path);
                }
            }
            catch { }
            return files;
        }

        public List<string> GetCurrentClipboardImageFiles()
        {
            List<string> files = new List<string>();
            try
            {
                if (!Clipboard.ContainsFileDropList()) return files;
                System.Collections.Specialized.StringCollection list = Clipboard.GetFileDropList();
                if (list == null) return files;
                for (int i = 0; i < list.Count; i++)
                {
                    string path = list[i];
                    if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                    string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
                    if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".webp"
                        || ext == ".gif" || ext == ".bmp" || ext == ".heic")
                    {
                        files.Add(path);
                    }
                }
            }
            catch { }
            return files;
        }

        public byte[] GetCurrentClipboardImagePng()
        {
            try
            {
                if (!Clipboard.ContainsImage()) return null;
                using (Image img = Clipboard.GetImage())
                {
                    if (img == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        img.Save(ms, ImageFormat.Png);
                        byte[] png = ms.ToArray();
                        if (png.Length > 0 && png.Length <= 20 * 1024 * 1024) return png;
                    }
                }
            }
            catch { }
            return null;
        }

        public string GetCurrentClipboardUrl()
        {
            try
            {
                if (!Clipboard.ContainsText()) return null;
                string txt = Clipboard.GetText().Trim();
                if (txt.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || txt.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    int nl = txt.IndexOfAny(new char[] { '\r', '\n', ' ' });
                    if (nl > 0) txt = txt.Substring(0, nl);
                    return txt;
                }
            }
            catch { }
            return null;
        }

        public void Dispose()
        {
            try { _otpRestoreTimer.Stop(); _otpRestoreTimer.Dispose(); } catch { }
            if (Handle != IntPtr.Zero)
            {
                try { RemoveClipboardFormatListener(Handle); } catch { }
                try { InputHelper.UnregisterHotKey(Handle, HOTKEY_HANDOFF_ID); } catch { }
                try { InputHelper.UnregisterHotKey(Handle, HOTKEY_SEND_CLIP_ID); } catch { }
                try { InputHelper.UnregisterHotKey(Handle, HOTKEY_PRIVACY_ID); } catch { }
                try { DestroyHandle(); } catch { }
            }
        }
    }
}
