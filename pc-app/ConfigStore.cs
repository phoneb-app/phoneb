using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PhoneB
{
    internal static class AppMeta
    {
        public const string AppName = "PhoneB";
        public const string Version = "1.3.0";
        public const string GitHubRepo = "phoneb-app/phoneb";
        public const string WebsiteUrl = "https://phoneb-app.github.io/phoneb/";
        public const string LatestReleaseApi = "https://api.github.com/repos/phoneb-app/phoneb/releases/latest";
    }

    internal sealed class ConfigData
    {
        public int port = 3910;
        public string secret_slug = "";
        public string auth_token = "";
        public string hmac_secret = "";
        public string ext_token = "";
        public string ext_secret = "";
        public string funnel_base_url = ""; // Auto-detected via Tailscale Funnel when available; empty = LAN/Tailscale mode
        public bool lan_bind_enabled = true; // Bind private RFC1918 Wi-Fi/LAN IP (NEVER public IP / 0.0.0.0)
        public bool remote_enabled = true;
        public string monitor_policy = "secondary"; // secondary | primary | smart
        public string popup_position = "bottom_right"; // bottom_right | top_right | top_left | bottom_left
        public string ui_theme = "fluent_dark"; // fluent_dark | fluent_light | midnight_oled | nord_slate | rose_mocha | warm_ivory
        public bool fullscreen_quiet_mode = true; // Suppress general App/SMS popups when target monitor runs a fullscreen game/video (OTP/Call still shown)
        public bool otp_auto_copy = true;
        public int otp_restore_sec = 20;
        public string otp_auto_type_mode = "popup_and_ext"; // popup_and_ext | countdown_3s
        public bool otp_auto_enter = false;
        public bool clipboard_sync_enabled = true;
        public bool pc_to_phone_clipboard_auto = false;
        public bool clipboard_image_enabled = true;
        public string hotkey_send_clipboard = "Ctrl+Alt+B"; // Customizable (empty or "None" = disabled; avoids PoE2/Photoshop Ctrl+Alt+C conflict)
        public string hotkey_handoff_url = "Ctrl+Alt+H"; // Customizable (empty or "None" = disabled)
        public string hotkey_toggle_privacy = ""; // Customizable (empty or "None" = disabled by default)
        public bool dnd_mode = false;
        public string reject_sms_text = "잠시 후 연락드릴게요";
        public string inbox_dir = "";
        public bool auto_open_shared_image = false;
        public bool auto_copy_shared_image = true;
        public bool auto_check_updates = true;
        public List<string> blocked_packages = new List<string> { "com.kakao.talk" };
    }

    internal static class KnownFolders
    {
        private static readonly Guid DownloadsGuid = new Guid("374DE290-123F-4565-9164-39C4925E467B");

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath(
            [MarshalAs(UnmanagedType.LPStruct)] Guid rfid,
            uint dwFlags,
            IntPtr hToken,
            out IntPtr ppszPath);

        public static string GetDownloadsPath()
        {
            IntPtr ptr = IntPtr.Zero;
            try
            {
                if (SHGetKnownFolderPath(DownloadsGuid, 0, IntPtr.Zero, out ptr) == 0 && ptr != IntPtr.Zero)
                {
                    string path = Marshal.PtrToStringUni(ptr);
                    if (!string.IsNullOrEmpty(path)) return path;
                }
            }
            catch { }
            finally
            {
                if (ptr != IntPtr.Zero) Marshal.FreeCoTaskMem(ptr);
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }

    internal static class CryptoUtil
    {
        public static string RandomHex(int byteLen)
        {
            byte[] buf = new byte[byteLen];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(buf);
            }
            return ToHex(buf);
        }

        public static string Sha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return ToHex(sha.ComputeHash(data));
            }
        }

        public static string Sha256Hex(string text)
        {
            return Sha256Hex(Encoding.UTF8.GetBytes(text ?? ""));
        }

        public static string HmacSha256Hex(string secret, string payload)
        {
            byte[] key = Encoding.UTF8.GetBytes(secret ?? "");
            byte[] msg = Encoding.UTF8.GetBytes(payload ?? "");
            using (HMACSHA256 hmac = new HMACSHA256(key))
            {
                return ToHex(hmac.ComputeHash(msg));
            }
        }

        public static bool ConstantTimeEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            byte[] ba = Encoding.UTF8.GetBytes(a);
            byte[] bb = Encoding.UTF8.GetBytes(b);
            if (ba.Length != bb.Length) return false;
            int diff = 0;
            for (int i = 0; i < ba.Length; i++)
            {
                diff |= (ba[i] ^ bb[i]);
            }
            return diff == 0;
        }

        public static string ToHex(byte[] bytes)
        {
            StringBuilder sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++)
            {
                sb.Append(bytes[i].ToString("x2"));
            }
            return sb.ToString();
        }

        public static long UnixTimeSeconds()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        public static long UnixTimeMilliseconds()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }
    }

    internal static class SafeLog
    {
        private static readonly object LogLock = new object();
        private static string _logPath = null;
        private const long MaxLogBytes = 2 * 1024 * 1024;

        public static void Init(string baseDir)
        {
            try
            {
                _logPath = Path.Combine(baseDir, "server.log");
            }
            catch { }
        }

        public static void Info(string msg) { Write("INFO", msg); }
        public static void Warn(string msg) { Write("WARN", msg); }
        public static void Error(string msg) { Write("ERR", msg); }

        private static void Write(string level, string msg)
        {
            if (string.IsNullOrEmpty(_logPath)) return;
            lock (LogLock)
            {
                try
                {
                    if (File.Exists(_logPath))
                    {
                        FileInfo fi = new FileInfo(_logPath);
                        if (fi.Length > MaxLogBytes)
                        {
                            string oldPath = _logPath + ".1";
                            if (File.Exists(oldPath)) File.Delete(oldPath);
                            File.Move(_logPath, oldPath);
                        }
                    }
                    string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] {2}{3}",
                        DateTime.Now, level, msg ?? "", Environment.NewLine);
                    File.AppendAllText(_logPath, line, new UTF8Encoding(false));
                }
                catch { }
            }
        }
    }

    internal sealed class ConfigStore
    {
        public string ConfigPath { get; private set; }
        public ConfigData Data { get; private set; }
        private readonly object _lock = new object();

        public static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 40 * 1024 * 1024;
            return ser;
        }

        public ConfigStore(string configPath)
        {
            ConfigPath = configPath;
            LoadOrCreate();
        }

        public void LoadOrCreate()
        {
            lock (_lock)
            {
                ConfigData cfg = null;
                if (File.Exists(ConfigPath))
                {
                    try
                    {
                        string raw = File.ReadAllText(ConfigPath, Encoding.UTF8);
                        cfg = CreateSerializer().Deserialize<ConfigData>(raw);
                    }
                    catch (Exception ex)
                    {
                        SafeLog.Warn("config.json parse failed, regenerating defaults: " + ex.Message);
                    }
                }
                bool dirty = false;
                if (cfg == null) { cfg = new ConfigData(); dirty = true; }
                if (cfg.port <= 0 || cfg.port > 65535) { cfg.port = 3910; dirty = true; }
                if (string.IsNullOrEmpty(cfg.secret_slug) || cfg.secret_slug.Length < 16)
                {
                    cfg.secret_slug = CryptoUtil.RandomHex(16);
                    dirty = true;
                }
                if (string.IsNullOrEmpty(cfg.auth_token) || cfg.auth_token.Length < 32)
                {
                    cfg.auth_token = CryptoUtil.RandomHex(32);
                    dirty = true;
                }
                if (string.IsNullOrEmpty(cfg.hmac_secret) || cfg.hmac_secret.Length < 32)
                {
                    cfg.hmac_secret = CryptoUtil.RandomHex(32);
                    dirty = true;
                }
                if (string.IsNullOrEmpty(cfg.ext_token) || cfg.ext_token.Length < 32)
                {
                    cfg.ext_token = CryptoUtil.RandomHex(32);
                    dirty = true;
                }
                if (string.IsNullOrEmpty(cfg.ext_secret) || cfg.ext_secret.Length < 32)
                {
                    cfg.ext_secret = CryptoUtil.RandomHex(32);
                    dirty = true;
                }
                if (string.IsNullOrEmpty(cfg.monitor_policy)) { cfg.monitor_policy = "secondary"; dirty = true; }
                if (string.IsNullOrEmpty(cfg.popup_position)) { cfg.popup_position = "bottom_right"; dirty = true; }
                if (string.IsNullOrEmpty(cfg.ui_theme)) { cfg.ui_theme = "fluent_dark"; dirty = true; }
                if (string.IsNullOrEmpty(cfg.otp_auto_type_mode)) { cfg.otp_auto_type_mode = "popup_and_ext"; dirty = true; }
                if (cfg.otp_restore_sec < 1 || cfg.otp_restore_sec > 300) { cfg.otp_restore_sec = 20; dirty = true; }
                if (string.IsNullOrEmpty(cfg.reject_sms_text)) { cfg.reject_sms_text = "잠시 후 연락드릴게요"; dirty = true; }
                if (cfg.hotkey_send_clipboard == null) { cfg.hotkey_send_clipboard = "Ctrl+Alt+B"; dirty = true; }
                if (cfg.hotkey_handoff_url == null) { cfg.hotkey_handoff_url = "Ctrl+Alt+H"; dirty = true; }
                if (cfg.hotkey_toggle_privacy == null) { cfg.hotkey_toggle_privacy = ""; dirty = true; }
                if (string.IsNullOrEmpty(cfg.inbox_dir))
                {
                    cfg.inbox_dir = KnownFolders.GetDownloadsPath();
                    dirty = true;
                }
                if (cfg.blocked_packages == null)
                {
                    cfg.blocked_packages = new List<string> { "com.kakao.talk" };
                    dirty = true;
                }
                Data = cfg;
                if (dirty || !File.Exists(ConfigPath))
                {
                    Save();
                }
            }
        }

        public void Save()
        {
            lock (_lock)
            {
                string dir = Path.GetDirectoryName(ConfigPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string json = PrettyJson(CreateSerializer().Serialize(Data));
                string tmpPath = ConfigPath + ".tmp."
                    + Process.GetCurrentProcess().Id.ToString()
                    + "."
                    + Thread.CurrentThread.ManagedThreadId.ToString();
                bool swapped = false;
                try
                {
                    byte[] utf8Bytes = new UTF8Encoding(false).GetBytes(json);
                    using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        fs.Write(utf8Bytes, 0, utf8Bytes.Length);
                        fs.Flush(true);
                    }
                    RestrictFileToCurrentUser(tmpPath);

                    const int maxAttempts = 5;
                    for (int attempt = 0; attempt < maxAttempts; attempt++)
                    {
                        try
                        {
                            if (File.Exists(ConfigPath))
                            {
                                File.Replace(tmpPath, ConfigPath, null, true);
                            }
                            else
                            {
                                File.Move(tmpPath, ConfigPath);
                            }
                            swapped = true;
                            break;
                        }
                        catch (IOException)
                        {
                            if (attempt >= maxAttempts - 1 || !File.Exists(tmpPath)) throw;
                            Thread.Sleep(25 * (attempt + 1));
                        }
                        catch (UnauthorizedAccessException)
                        {
                            if (attempt >= maxAttempts - 1 || !File.Exists(tmpPath)) throw;
                            Thread.Sleep(25 * (attempt + 1));
                        }
                    }

                    RestrictFileToCurrentUser(ConfigPath);
                }
                catch
                {
                    if (!swapped)
                    {
                        try
                        {
                            if (File.Exists(tmpPath)) File.Delete(tmpPath);
                        }
                        catch { }
                    }
                    throw;
                }
            }
        }

        public void RegenerateCredentials()
        {
            lock (_lock)
            {
                Data.secret_slug = CryptoUtil.RandomHex(16);
                Data.auth_token = CryptoUtil.RandomHex(32);
                Data.hmac_secret = CryptoUtil.RandomHex(32);
                Save();
            }
        }

        public void RotatePhoneCredentials()
        {
            lock (_lock)
            {
                Data.auth_token = CryptoUtil.RandomHex(32);
                Data.hmac_secret = CryptoUtil.RandomHex(32);
                Save();
            }
        }

        private static void RestrictFileToCurrentUser(string path)
        {
            try
            {
                WindowsIdentity id = WindowsIdentity.GetCurrent();
                if (id == null || id.User == null) return;
                FileSecurity sec = new FileSecurity();
                sec.SetAccessRuleProtection(true, false);
                sec.AddAccessRule(new FileSystemAccessRule(id.User, FileSystemRights.FullControl, AccessControlType.Allow));
                sec.AddAccessRule(new FileSystemAccessRule(
                    new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                    FileSystemRights.FullControl, AccessControlType.Allow));
                File.SetAccessControl(path, sec);
            }
            catch { }
        }

        private static string PrettyJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return "{}";
            StringBuilder sb = new StringBuilder(json.Length * 2);
            int indent = 0;
            bool inString = false;
            bool escaped = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    sb.Append(c);
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                }
                else
                {
                    if (c == '"') { inString = true; sb.Append(c); }
                    else if (c == '{' || c == '[')
                    {
                        sb.Append(c); sb.AppendLine(); indent += 2; sb.Append(' ', indent);
                    }
                    else if (c == '}' || c == ']')
                    {
                        sb.AppendLine(); indent = Math.Max(0, indent - 2); sb.Append(' ', indent); sb.Append(c);
                    }
                    else if (c == ',')
                    {
                        sb.Append(c); sb.AppendLine(); sb.Append(' ', indent);
                    }
                    else if (c == ':') sb.Append(": ");
                    else if (!char.IsWhiteSpace(c)) sb.Append(c);
                }
            }
            return sb.ToString();
        }
    }
}
