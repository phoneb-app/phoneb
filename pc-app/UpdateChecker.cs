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

        /// <summary>
        /// Downloads and verifies PhoneB.new.exe, then invokes prepareForRestart (which closes listening sockets!)
        /// BEFORE launching PhoneB.new.exe --finish-update via ShellExecute (zero socket handle inheritance, 100% Unicode-safe).
        /// </summary>
        public static void DownloadAndApplyUpdateAsync(
            ReleaseInfo info,
            Action prepareForRestart,
            Action<bool, string> onResult)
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

                    // CRITICAL: Release all TCP listeners BEFORE spawning the helper so port 3910 is never inherited!
                    if (prepareForRestart != null)
                    {
                        try { prepareForRestart(); } catch { }
                        Thread.Sleep(150);
                    }

                    LaunchFinishUpdateHelper(stagedExe, currentExe, Process.GetCurrentProcess().Id, "");
                    if (onResult != null) onResult(true, "업데이트를 적용하고 재시작합니다...");
                }
                catch (Exception ex)
                {
                    if (onResult != null) onResult(false, ex.Message);
                }
            });
        }

        public static void LaunchFinishUpdateHelper(string stagedExe, string targetExe, int oldPid, string extraRestartArgs)
        {
            string args = string.Format("--finish-update {0} \"{1}\"", oldPid, targetExe);
            if (!string.IsNullOrEmpty(extraRestartArgs))
            {
                args += " " + extraRestartArgs;
            }
            ProcessStartInfo psi = new ProcessStartInfo(stagedExe, args);
            // UseShellExecute = true guarantees zero Win32 handle inheritance (no lingering TCP sockets!)
            psi.UseShellExecute = true;
            psi.WorkingDirectory = Path.GetDirectoryName(targetExe);
            Process.Start(psi);
        }

        /// <summary>
        /// Executed by PhoneB.new.exe --finish-update <oldPid> <targetExe> [extra args...]:
        /// Waits for old process to exit, safely overwrites targetExe (Unicode-safe, AV-retry),
        /// and restarts the updated PhoneB.exe cleanly.
        /// </summary>
        public static int RunFinishUpdateMode(string[] args)
        {
            try
            {
                int oldPid = 0;
                string targetExe = "";
                List<string> passthrough = new List<string>();

                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--finish-update" && i + 2 < args.Length)
                    {
                        int.TryParse(args[i + 1], out oldPid);
                        targetExe = args[i + 2];
                        i += 2;
                    }
                    else
                    {
                        passthrough.Add(args[i]);
                    }
                }

                string selfExe = Process.GetCurrentProcess().MainModule.FileName;
                if (string.IsNullOrEmpty(targetExe)) return 1;

                // 1. Wait cleanly for previous PhoneB process to exit (force-kill only if stuck after 4s)
                if (oldPid > 0 && oldPid != Process.GetCurrentProcess().Id)
                {
                    try
                    {
                        using (Process oldProc = Process.GetProcessById(oldPid))
                        {
                            if (!oldProc.WaitForExit(4000))
                            {
                                try { oldProc.Kill(); } catch { }
                                try { oldProc.WaitForExit(3000); } catch { }
                            }
                        }
                    }
                    catch { }
                }

                // 2. Overwrite targetExe with retry loop (handles brief Windows Defender / OS file locks)
                bool copied = false;
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    try
                    {
                        File.Copy(selfExe, targetExe, true);
                        copied = true;
                        break;
                    }
                    catch
                    {
                        Thread.Sleep(250);
                    }
                }

                if (!copied)
                {
                    // Fallback: launch self anyway so user is never left without PhoneB running
                    targetExe = selfExe;
                }

                // 3. Relaunch updated PhoneB.exe detached via ShellExecute
                StringBuilder sb = new StringBuilder();
                sb.Append("--replace --updated-from \"").Append(selfExe).Append("\"");
                for (int i = 0; i < passthrough.Count; i++)
                {
                    string a = passthrough[i];
                    if (a.IndexOf(' ') >= 0) sb.Append(" \"").Append(a).Append("\"");
                    else sb.Append(" ").Append(a);
                }

                ProcessStartInfo psi = new ProcessStartInfo(targetExe, sb.ToString());
                psi.UseShellExecute = true;
                psi.WorkingDirectory = Path.GetDirectoryName(targetExe);
                Process.Start(psi);
                return 0;
            }
            catch
            {
                return 1;
            }
        }

        public static void CleanupStagedUpdateFileAsync(string stagedPath)
        {
            if (string.IsNullOrEmpty(stagedPath)) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                for (int i = 0; i < 15; i++)
                {
                    try
                    {
                        if (!File.Exists(stagedPath)) return;
                        File.Delete(stagedPath);
                        return;
                    }
                    catch
                    {
                        Thread.Sleep(300);
                    }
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
