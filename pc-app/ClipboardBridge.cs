using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PhoneB
{
    internal sealed class ClipboardBridge : NativeWindow, IDisposable
    {
        private const int WM_CLIPBOARDUPDATE = 0x031D;
        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_HANDOFF_ID = 0x4801;
        private const int HOTKEY_SEND_CLIP_ID = 0x4802;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint VK_H = 0x48;
        private const uint VK_C = 0x43;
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

        public ClipboardBridge(ConfigStore store)
        {
            _store = store;
            _fmtExcludeMonitor = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
            _fmtExcludeHistory = RegisterClipboardFormat("CanIncludeInClipboardHistory");

            CreateParams cp = new CreateParams();
            cp.Caption = "PhoneBClipboardSink";
            CreateHandle(cp);

            AddClipboardFormatListener(Handle);
            InputHelper.RegisterHotKey(Handle, HOTKEY_HANDOFF_ID, MOD_CONTROL | MOD_ALT, VK_H);
            InputHelper.RegisterHotKey(Handle, HOTKEY_SEND_CLIP_ID, MOD_CONTROL | MOD_ALT, VK_C);

            _otpRestoreTimer = new Timer();
            _otpRestoreTimer.Tick += OnOtpRestoreTimerTick;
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
                try { DestroyHandle(); } catch { }
            }
        }
    }
}
