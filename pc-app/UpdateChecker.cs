using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace PhoneB
{
    internal sealed class ReleaseInfo
    {
        public string Version;
        public string TagName;
        public string Notes;
        public string HtmlUrl;
        public string ExeDownloadUrl;
        public string Sha256SumsUrl;
    }

    internal static class UpdateChecker
    {
        static UpdateChecker()
        {
            try
            {
                // Enable TLS 1.2 (3072) on .NET Framework 4.x for GitHub API
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            }
            catch { }
        }

        public static void CheckAsync(Action<ReleaseInfo, bool, string> onDone)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    ReleaseInfo info = FetchLatestRelease();
                    if (info == null)
                    {
                        if (onDone != null) onDone(null, false, "최신 릴리즈 정보를 찾을 수 없습니다.");
                        return;
                    }
                    bool hasNewer = CompareSemver(info.Version, AppMeta.Version) > 0;
                    if (onDone != null) onDone(info, hasNewer, "");
                }
                catch (Exception ex)
                {
                    if (onDone != null) onDone(null, false, ex.Message);
                }
            });
        }

        public static ReleaseInfo FetchLatestRelease()
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(AppMeta.LatestReleaseApi);
            req.Method = "GET";
            req.UserAgent = "PhoneB-Updater/" + AppMeta.Version;
            req.Accept = "application/vnd.github+json";
            req.Timeout = 8000;
            req.ReadWriteTimeout = 8000;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
            {
                string raw = sr.ReadToEnd();
                Dictionary<string, object> obj = ConfigStore.CreateSerializer().Deserialize<Dictionary<string, object>>(raw);
                if (obj == null) return null;

                string tag = BridgeServer.GetStr(obj, "tag_name").Trim();
                if (string.IsNullOrEmpty(tag)) return null;
                string ver = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag.Substring(1) : tag;
                string body = BridgeServer.GetStr(obj, "body").Trim();
                string htmlUrl = BridgeServer.GetStr(obj, "html_url").Trim();

                string exeUrl = "";
                string shaUrl = "";
                object assetsObj;
                if (obj.TryGetValue("assets", out assetsObj) && assetsObj is System.Collections.ArrayList)
                {
                    System.Collections.ArrayList list = (System.Collections.ArrayList)assetsObj;
                    for (int i = 0; i < list.Count; i++)
                    {
                        Dictionary<string, object> a = list[i] as Dictionary<string, object>;
                        if (a == null) continue;
                        string name = BridgeServer.GetStr(a, "name");
                        string dl = BridgeServer.GetStr(a, "browser_download_url");
                        if (string.Equals(name, "PhoneB.exe", StringComparison.OrdinalIgnoreCase)) exeUrl = dl;
                        else if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) shaUrl = dl;
                    }
                }

                return new ReleaseInfo
                {
                    Version = ver,
                    TagName = tag,
                    Notes = body,
                    HtmlUrl = string.IsNullOrEmpty(htmlUrl) ? AppMeta.WebsiteUrl : htmlUrl,
                    ExeDownloadUrl = exeUrl,
                    Sha256SumsUrl = shaUrl
                };
            }
        }

        public static void DownloadAndApplyUpdateAsync(ReleaseInfo info, Action<bool, string> onResult)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (info == null || string.IsNullOrEmpty(info.ExeDownloadUrl))
                    {
                        if (onResult != null) onResult(false, "릴리즈에 PhoneB.exe 파일이 없습니다.");
                        return;
                    }

                    string expectedSha = "";
                    if (!string.IsNullOrEmpty(info.Sha256SumsUrl))
                    {
                        try
                        {
                            string sums = DownloadString(info.Sha256SumsUrl);
                            string[] lines = sums.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                            for (int i = 0; i < lines.Length; i++)
                            {
                                string line = lines[i].Trim();
                                if (line.EndsWith("PhoneB.exe", StringComparison.OrdinalIgnoreCase))
                                {
                                    int sp = line.IndexOf(' ');
                                    if (sp > 30) expectedSha = line.Substring(0, sp).Trim().ToUpperInvariant();
                                }
                            }
                        }
                        catch { }
                    }

                    string currentExe = Process.GetCurrentProcess().MainModule.FileName;
                    string dir = Path.GetDirectoryName(currentExe);
                    string stagedExe = Path.Combine(dir, "PhoneB.new.exe");

                    byte[] exeBytes = DownloadBytes(info.ExeDownloadUrl);
                    if (exeBytes.Length < 40000 || exeBytes[0] != (byte)'M' || exeBytes[1] != (byte)'Z')
                    {
                        if (onResult != null) onResult(false, "다운로드된 실행 파일 헤더가 올바르지 않습니다.");
                        return;
                    }

                    string actualSha = CryptoUtil.Sha256Hex(exeBytes).ToUpperInvariant();
                    if (!string.IsNullOrEmpty(expectedSha) && !string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                    {
                        if (onResult != null) onResult(false, "SHA-256 무결성 검증 실패");
                        return;
                    }

                    File.WriteAllBytes(stagedExe, exeBytes);

                    // Launch tiny self-deleting swap script (UTF-8 safe for Korean folder paths + retry loop for AV lock)
                    string batPath = Path.Combine(Path.GetTempPath(), "phoneb_self_update.cmd");
                    int pid = Process.GetCurrentProcess().Id;
                    string script = string.Format(
                        "@echo off\r\n" +
                        "chcp 65001 >nul\r\n" +
                        "ping 127.0.0.1 -n 2 >nul\r\n" +
                        "set tries=0\r\n" +
                        ":waitloop\r\n" +
                        "tasklist /FI \"PID eq {0}\" 2>nul | find \"{0}\" >nul\r\n" +
                        "if not errorlevel 1 (ping 127.0.0.1 -n 2 >nul & goto waitloop)\r\n" +
                        ":moveloop\r\n" +
                        "set /a tries+=1\r\n" +
                        "move /Y \"{1}\" \"{2}\" >nul 2>&1\r\n" +
                        "if errorlevel 1 (\r\n" +
                        "  if %tries% LSS 8 (ping 127.0.0.1 -n 2 >nul & goto moveloop)\r\n" +
                        ")\r\n" +
                        "start \"\" \"{2}\" --replace\r\n" +
                        "del \"%~f0\" >nul 2>&1\r\n",
                        pid, stagedExe, currentExe);

                    File.WriteAllText(batPath, script, new UTF8Encoding(false));

                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"" + batPath + "\"");
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    Process.Start(psi);

                    if (onResult != null) onResult(true, "업데이트를 적용하고 재시작합니다...");
                }
                catch (Exception ex)
                {
                    if (onResult != null) onResult(false, ex.Message);
                }
            });
        }

        private static string DownloadString(string url)
        {
            return Encoding.UTF8.GetString(DownloadBytes(url));
        }

        private static byte[] DownloadBytes(string url)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "PhoneB-Updater/" + AppMeta.Version;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 30000;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[32768];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                return ms.ToArray();
            }
        }

        public static int CompareSemver(string a, string b)
        {
            int[] pa = ParseSemver(a);
            int[] pb = ParseSemver(b);
            for (int i = 0; i < 3; i++)
            {
                if (pa[i] != pb[i]) return pa[i].CompareTo(pb[i]);
            }
            return 0;
        }

        private static int[] ParseSemver(string v)
        {
            int[] res = new int[] { 0, 0, 0 };
            if (string.IsNullOrEmpty(v)) return res;
            string clean = v.Trim();
            if (clean.StartsWith("v", StringComparison.OrdinalIgnoreCase)) clean = clean.Substring(1);
            int dash = clean.IndexOf('-');
            if (dash > 0) clean = clean.Substring(0, dash);
            string[] parts = clean.Split('.');
            for (int i = 0; i < Math.Min(3, parts.Length); i++)
            {
                int n;
                if (int.TryParse(parts[i], out n)) res[i] = n;
            }
            return res;
        }
    }
}
