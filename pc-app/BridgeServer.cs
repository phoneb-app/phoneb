using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PhoneB
{
    internal sealed class LatestOtpEntry
    {
        public string id;
        public string code;
        public string source_app;
        public string sender;
        public string preview_text;
        public int expires_in_sec;
        public double confidence;
        public long received_ts_ms;
        public long expires_at_unix;
        public bool used;
    }

    internal sealed class WsSession
    {
        public readonly TcpClient Client;
        public readonly NetworkStream Stream;
        public readonly object WriteLock = new object();
        public readonly string RemoteIp;
        public volatile bool Closed = false;
        public volatile bool Authenticated = false;

        public WsSession(TcpClient client, NetworkStream stream, string remoteIp)
        {
            Client = client;
            Stream = stream;
            RemoteIp = remoteIp;
        }

        public bool SendText(string text)
        {
            if (Closed) return false;
            try
            {
                byte[] payload = Encoding.UTF8.GetBytes(text ?? "");
                byte[] frame = BridgeServer.BuildWsFrame(0x1, payload);
                lock (WriteLock)
                {
                    if (Closed) return false;
                    Stream.Write(frame, 0, frame.Length);
                    Stream.Flush();
                }
                return true;
            }
            catch
            {
                CloseQuietly();
                return false;
            }
        }

        public void SendPong(byte[] payload)
        {
            if (Closed) return;
            try
            {
                byte[] frame = BridgeServer.BuildWsFrame(0xA, payload ?? new byte[0]);
                lock (WriteLock)
                {
                    if (Closed) return;
                    Stream.Write(frame, 0, frame.Length);
                    Stream.Flush();
                }
            }
            catch
            {
                CloseQuietly();
            }
        }

        public void SendClose(ushort code, string reason)
        {
            if (Closed) return;
            try
            {
                byte[] reasonBytes = Encoding.UTF8.GetBytes(reason ?? "");
                byte[] payload = new byte[2 + reasonBytes.Length];
                payload[0] = (byte)((code >> 8) & 0xFF);
                payload[1] = (byte)(code & 0xFF);
                Array.Copy(reasonBytes, 0, payload, 2, reasonBytes.Length);
                byte[] frame = BridgeServer.BuildWsFrame(0x8, payload);
                lock (WriteLock)
                {
                    if (!Closed)
                    {
                        Stream.Write(frame, 0, frame.Length);
                        Stream.Flush();
                    }
                }
            }
            catch { }
            CloseQuietly();
        }

        public void CloseQuietly()
        {
            Closed = true;
            try { Stream.Close(); } catch { }
            try { Client.Close(); } catch { }
        }
    }

    internal sealed class BridgeServer : IDisposable
    {
        private const int MaxWsPayloadBytes = 36 * 1024 * 1024;
        private const int MaxHttpHeaderBytes = 32 * 1024;
        private const int MaxHttpBodyBytes = 64 * 1024;
        private const string WsMagicGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

        private readonly ConfigStore _store;
        private readonly bool _enableTestApi;
        private volatile bool _running = false;

        private TcpListener _loopbackListener;
        private TcpListener _tailscaleListener;
        private string _tailscaleBoundIp = null;
        private TcpListener _lanListener;
        private string _lanBoundIp = null;
        private readonly object _bindLock = new object();
        private System.Threading.Timer _netDebounceTimer;

        private readonly object _phoneLock = new object();
        private WsSession _phoneSession;
        public string ConnectedDeviceName { get; private set; }
        public string ConnectedAppVersion { get; private set; }
        public int PhoneBatteryPct { get; private set; }
        public bool PhoneCharging { get; private set; }
        public volatile bool PrivacyModeActive = false;
        public volatile int PrivacyRemainingSec = 0;

        private readonly object _extLock = new object();
        private readonly List<WsSession> _extSessions = new List<WsSession>();

        private readonly object _pairLock = new object();
        private string _activePairCode = null;
        private long _activePairExp = 0;

        private sealed class FailRecord
        {
            public int Count;
            public long LockedUntilUnix;
        }
        private readonly object _rateLock = new object();
        private readonly Dictionary<string, FailRecord> _failMap = new Dictionary<string, FailRecord>();

        private readonly object _otpLock = new object();
        private LatestOtpEntry _latestOtp = null;

        public event Action<string, int, bool> OnPhoneStateChanged;
        public event Action<Dictionary<string, object>> OnPhoneMessage;
        public event Action<string> OnExtOtpUsed;
        public event Action<string, string> OnExtHandoffUrl;
        public event Action<string> OnPairingCompleted;
        public event Action<string[]> OnLocalSendFiles;

        public BridgeServer(ConfigStore store, bool enableTestApi)
        {
            _store = store;
            _enableTestApi = enableTestApi;
            ConnectedDeviceName = "";
            ConnectedAppVersion = "";
            PhoneBatteryPct = -1;
            PhoneCharging = false;
        }

        public bool IsPhoneConnected
        {
            get
            {
                lock (_phoneLock)
                {
                    return _phoneSession != null && !_phoneSession.Closed;
                }
            }
        }

        public string TailscaleBoundIp
        {
            get
            {
                lock (_bindLock)
                {
                    return _tailscaleBoundIp;
                }
            }
        }

        public string LanBoundIp
        {
            get
            {
                lock (_bindLock)
                {
                    return _lanBoundIp;
                }
            }
        }

        public List<string> GetBoundEndpoints()
        {
            List<string> list = new List<string>();
            int port = _store.Data.port;
            lock (_bindLock)
            {
                if (_loopbackListener != null) list.Add("127.0.0.1:" + port);
                if (_tailscaleListener != null && !string.IsNullOrEmpty(_tailscaleBoundIp))
                    list.Add(_tailscaleBoundIp + ":" + port);
                if (_lanListener != null && !string.IsNullOrEmpty(_lanBoundIp))
                    list.Add(_lanBoundIp + ":" + port);
            }
            return list;
        }

        public void Start()
        {
            _running = true;
            int port = _store.Data.port;

            lock (_bindLock)
            {
                SocketException lastEx = null;
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    TcpListener cand = null;
                    try
                    {
                        cand = new TcpListener(IPAddress.Loopback, port);
                        cand.Start();
                        _loopbackListener = cand;
                        lastEx = null;
                        break;
                    }
                    catch (SocketException ex)
                    {
                        lastEx = ex;
                        try { if (cand != null) cand.Stop(); } catch { }
                        Thread.Sleep(250);
                    }
                }
                if (_loopbackListener == null)
                {
                    SafeLog.Error("Failed to bind 127.0.0.1:" + port + ": " + (lastEx != null ? lastEx.Message : "unknown"));
                    if (lastEx != null) throw lastEx;
                    throw new InvalidOperationException("Failed to bind loopback port " + port);
                }
                StartAcceptLoop(_loopbackListener, "127.0.0.1:" + port);
                SafeLog.Info("Bound loopback listener on 127.0.0.1:" + port);
            }

            BindOrRebindAdapters();
            NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
        }

        private void OnNetworkAddressChanged(object sender, EventArgs e)
        {
            if (!_running) return;
            try
            {
                if (_netDebounceTimer != null) _netDebounceTimer.Dispose();
                _netDebounceTimer = new System.Threading.Timer(delegate
                {
                    if (_running) BindOrRebindAdapters();
                }, null, 1500, Timeout.Infinite);
            }
            catch { }
        }

        public void BindOrRebindAdapters()
        {
            string detectedTs = DetectTailscaleIpv4();
            string detectedLan = _store.Data.lan_bind_enabled ? DetectPrivateLanIpv4() : null;
            int port = _store.Data.port;

            lock (_bindLock)
            {
                if (!string.Equals(detectedTs, _tailscaleBoundIp, StringComparison.Ordinal))
                {
                    if (_tailscaleListener != null)
                    {
                        try { _tailscaleListener.Stop(); } catch { }
                        _tailscaleListener = null;
                        _tailscaleBoundIp = null;
                    }
                    if (!string.IsNullOrEmpty(detectedTs))
                    {
                        IPAddress ip;
                        if (IPAddress.TryParse(detectedTs, out ip) && IsTailscaleCgnat(ip))
                        {
                            try
                            {
                                TcpListener listener = new TcpListener(ip, port);
                                listener.Start();
                                _tailscaleListener = listener;
                                _tailscaleBoundIp = detectedTs;
                                StartAcceptLoop(listener, detectedTs + ":" + port);
                                SafeLog.Info("Bound Tailscale listener on " + detectedTs + ":" + port);
                            }
                            catch (Exception ex)
                            {
                                SafeLog.Warn("Tailscale bind skipped on " + detectedTs + ":" + port + " (" + ex.Message + ")");
                            }
                        }
                    }
                }

                if (!string.Equals(detectedLan, _lanBoundIp, StringComparison.Ordinal))
                {
                    if (_lanListener != null)
                    {
                        try { _lanListener.Stop(); } catch { }
                        _lanListener = null;
                        _lanBoundIp = null;
                    }
                    if (!string.IsNullOrEmpty(detectedLan))
                    {
                        IPAddress ip;
                        if (IPAddress.TryParse(detectedLan, out ip) && IsPrivateRfc1918(ip))
                        {
                            try
                            {
                                TcpListener listener = new TcpListener(ip, port);
                                listener.Start();
                                _lanListener = listener;
                                _lanBoundIp = detectedLan;
                                StartAcceptLoop(listener, detectedLan + ":" + port);
                                SafeLog.Info("Bound Private LAN listener on " + detectedLan + ":" + port);
                            }
                            catch (Exception ex)
                            {
                                SafeLog.Warn("LAN bind skipped on " + detectedLan + ":" + port + " (" + ex.Message + ")");
                            }
                        }
                    }
                }
            }
        }

        public static bool IsTailscaleCgnat(IPAddress ip)
        {
            if (ip == null || ip.AddressFamily != AddressFamily.InterNetwork) return false;
            byte[] b = ip.GetAddressBytes();
            return b.Length == 4 && b[0] == 100 && b[1] >= 64 && b[1] <= 127;
        }

        public static bool IsPrivateRfc1918(IPAddress ip)
        {
            if (ip == null || ip.AddressFamily != AddressFamily.InterNetwork) return false;
            byte[] b = ip.GetAddressBytes();
            if (b.Length != 4) return false;
            if (b[0] == 192 && b[1] == 168) return true;
            if (b[0] == 10) return true;
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
            return false;
        }

        private static bool IsVirtualAdapter(NetworkInterface nic)
        {
            string info = ((nic.Name ?? "") + " " + (nic.Description ?? "")).ToLowerInvariant();
            return info.Contains("virtual") || info.Contains("vmware") || info.Contains("vbox")
                || info.Contains("hyper-v") || info.Contains("vethernet") || info.Contains("wsl")
                || info.Contains("docker") || info.Contains("bluetooth") || info.Contains("loopback")
                || info.Contains("tailscale") || info.Contains("wireguard") || info.Contains("tap-");
        }

        public static string DetectPrivateLanIpv4()
        {
            string fallback = null;
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback
                        || nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    if (IsVirtualAdapter(nic)) continue;

                    IPInterfaceProperties props = nic.GetIPProperties();
                    bool hasGateway = props.GatewayAddresses != null && props.GatewayAddresses.Count > 0;
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (IsPrivateRfc1918(ua.Address))
                        {
                            if (hasGateway) return ua.Address.ToString();
                            if (fallback == null) fallback = ua.Address.ToString();
                        }
                    }
                }
            }
            catch { }
            return fallback;
        }

        public static string DetectTailscaleFunnelBaseUrl(int port)
        {
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo("tailscale", "funnel status");
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(2000);
                    if (string.IsNullOrEmpty(output)) return "";

                    string currentHost = "";
                    string targetMarker = "127.0.0.1:" + port;
                    string targetLocal = "localhost:" + port;
                    string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string t = lines[i].Trim();
                        if (t.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        {
                            int sp = t.IndexOf(' ');
                            currentHost = (sp > 0 ? t.Substring(0, sp) : t).TrimEnd('/');
                        }
                        else if (!string.IsNullOrEmpty(currentHost)
                            && (t.IndexOf(targetMarker, StringComparison.OrdinalIgnoreCase) >= 0
                                || t.IndexOf(targetLocal, StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            // Parse path like "|-- /pb proxy http://127.0.0.1:3910" or "|-- / proxy ..."
                            int slash = t.IndexOf('/');
                            if (slash >= 0)
                            {
                                int spAfter = t.IndexOf(' ', slash);
                                string path = (spAfter > slash ? t.Substring(slash, spAfter - slash) : "/").TrimEnd('/');
                                return currentHost + path;
                            }
                            return currentHost;
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        public static string DetectTailscaleIpv4()
        {
            string fallbackCgnat = null;
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    bool nameMatches = (nic.Name != null && nic.Name.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) >= 0)
                        || (nic.Description != null && nic.Description.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) >= 0);

                    IPInterfaceProperties props = nic.GetIPProperties();
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (IsTailscaleCgnat(ua.Address))
                        {
                            if (nameMatches) return ua.Address.ToString();
                            if (fallbackCgnat == null) fallbackCgnat = ua.Address.ToString();
                        }
                    }
                }
            }
            catch { }
            return fallbackCgnat;
        }

        private void StartAcceptLoop(TcpListener listener, string label)
        {
            Thread t = new Thread(delegate()
            {
                while (_running)
                {
                    TcpClient client = null;
                    try
                    {
                        client = listener.AcceptTcpClient();
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                    catch (SocketException)
                    {
                        if (!_running) break;
                        Thread.Sleep(50);
                        continue;
                    }
                    catch
                    {
                        if (!_running) break;
                        continue;
                    }

                    TcpClient accepted = client;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        HandleClient(accepted);
                    });
                }
            });
            t.IsBackground = true;
            t.Name = "PhoneB-Accept-" + label;
            t.Start();
        }

        public Dictionary<string, object> IssuePairingSession()
        {
            // Ensure freshly joined Wi-Fi / Tailscale interface is bound right before generating QR
            BindOrRebindAdapters();
            string code = CryptoUtil.RandomHex(32);
            long exp = CryptoUtil.UnixTimeSeconds() + 60;
            lock (_pairLock)
            {
                _activePairCode = code;
                _activePairExp = exp;
            }
            ConfigData cfg = _store.Data;
            string funnelBase = (cfg.funnel_base_url ?? "").TrimEnd('/');
            if (string.IsNullOrEmpty(funnelBase))
            {
                funnelBase = DetectTailscaleFunnelBaseUrl(cfg.port);
            }
            string funnelUrl = string.IsNullOrEmpty(funnelBase) ? "" : (funnelBase + "/" + cfg.secret_slug);

            string lanIp = LanBoundIp ?? (cfg.lan_bind_enabled ? DetectPrivateLanIpv4() : null);
            string lanUrl = string.IsNullOrEmpty(lanIp)
                ? ""
                : string.Format("http://{0}:{1}/pb/{2}", lanIp, cfg.port, cfg.secret_slug);

            string tsIp = TailscaleBoundIp ?? DetectTailscaleIpv4();
            string tsUrl = string.IsNullOrEmpty(tsIp)
                ? ""
                : string.Format("http://{0}:{1}/pb/{2}", tsIp, cfg.port, cfg.secret_slug);

            // Priority: Funnel HTTPS (works anywhere + Unicorn safe) -> Private Wi-Fi LAN -> Tailscale Direct
            List<string> candidates = new List<string>();
            if (!string.IsNullOrEmpty(funnelUrl)) candidates.Add(funnelUrl);
            if (!string.IsNullOrEmpty(lanUrl)) candidates.Add(lanUrl);
            if (!string.IsNullOrEmpty(tsUrl)) candidates.Add(tsUrl);

            string primaryUrl = candidates.Count > 0 ? candidates[0] : "";
            string fallbackUrl = candidates.Count > 1 ? candidates[1] : "";

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["v"] = 1;
            payload["url"] = primaryUrl;
            payload["direct_url"] = fallbackUrl;
            payload["urls"] = candidates;
            payload["pair_code"] = code;
            payload["pc_name"] = Environment.MachineName;
            payload["exp"] = exp;
            return payload;
        }

        public void DisconnectPhone(string reason)
        {
            WsSession old;
            lock (_phoneLock)
            {
                old = _phoneSession;
                _phoneSession = null;
                ConnectedDeviceName = "";
                ConnectedAppVersion = "";
                PhoneBatteryPct = -1;
            }
            if (old != null) old.SendClose(1000, reason ?? "disconnect");
            BroadcastExtPhoneStatus(false, -1);
            Action<string, int, bool> handler = OnPhoneStateChanged;
            if (handler != null) handler("", -1, false);
        }

        public bool SendToPhone(Dictionary<string, object> obj)
        {
            WsSession sess;
            lock (_phoneLock)
            {
                sess = _phoneSession;
            }
            if (sess == null || sess.Closed) return false;
            if (!obj.ContainsKey("ts")) obj["ts"] = CryptoUtil.UnixTimeMilliseconds();
            string json = ConfigStore.CreateSerializer().Serialize(obj);
            return sess.SendText(json);
        }

        public void PublishOtpToExtensions(LatestOtpEntry entry)
        {
            if (entry == null) return;
            lock (_otpLock)
            {
                _latestOtp = entry;
            }
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["type"] = "otp";
            msg["id"] = entry.id;
            msg["code"] = entry.code;
            msg["source_app"] = entry.source_app;
            msg["sender"] = entry.sender;
            msg["preview_text"] = entry.preview_text;
            msg["expires_in_sec"] = entry.expires_in_sec;
            msg["confidence"] = entry.confidence;
            msg["ts"] = entry.received_ts_ms;
            BroadcastToExtensions(msg);
        }

        public void MarkLatestOtpUsed(string otpId)
        {
            lock (_otpLock)
            {
                if (_latestOtp != null && (string.IsNullOrEmpty(otpId) || _latestOtp.id == otpId))
                {
                    _latestOtp.used = true;
                    _latestOtp.code = "";
                    _latestOtp = null;
                }
            }
        }

        private void BroadcastExtPhoneStatus(bool connected, int batteryPct)
        {
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["type"] = "phone_status";
            msg["connected"] = connected;
            msg["battery_pct"] = batteryPct;
            msg["ts"] = CryptoUtil.UnixTimeMilliseconds();
            BroadcastToExtensions(msg);
        }

        private void BroadcastToExtensions(Dictionary<string, object> msg)
        {
            string json = ConfigStore.CreateSerializer().Serialize(msg);
            List<WsSession> snap;
            lock (_extLock)
            {
                snap = new List<WsSession>(_extSessions);
            }
            for (int i = 0; i < snap.Count; i++)
            {
                if (snap[i].Authenticated && !snap[i].Closed)
                {
                    snap[i].SendText(json);
                }
            }
        }

        private void HandleClient(TcpClient client)
        {
            string remoteIp = "unknown";
            try
            {
                IPEndPoint ep = client.Client.RemoteEndPoint as IPEndPoint;
                if (ep != null) remoteIp = ep.Address.ToString();
                client.NoDelay = true;
                client.ReceiveTimeout = 15000;
                client.SendTimeout = 15000;

                NetworkStream stream = client.GetStream();
                HttpReq req = ReadHttpRequest(stream);
                if (req == null)
                {
                    client.Close();
                    return;
                }

                bool isTrueLocal = IsTrueLocalhost(ep != null ? ep.Address : null, req.Headers);
                string clientIp = ExtractClientIp(ep != null ? ep.Address : null, req.Headers);

                // CORS preflight strictly for local chrome-extension://
                if (req.Method == "OPTIONS" && isTrueLocal)
                {
                    string origin;
                    req.Headers.TryGetValue("origin", out origin);
                    if (IsAllowedExtensionOrigin(origin))
                    {
                        WriteCorsPreflight(stream, origin);
                    }
                    else
                    {
                        WriteJsonResponse(stream, 404, "Not Found", "{\"error\":\"not_found\"}", null);
                    }
                    client.Close();
                    return;
                }

                // 1) True localhost-only endpoints (NEVER reachable via Funnel proxy!)
                if (req.Path == "/api/health" && req.Method == "GET")
                {
                    if (!isTrueLocal)
                    {
                        WriteJsonResponse(stream, 404, "Not Found", "{\"error\":\"not_found\"}", null);
                        client.Close();
                        return;
                    }
                    HandleHealth(stream);
                    client.Close();
                    return;
                }

                if (req.Path == "/api/ext/latest-otp" && req.Method == "GET")
                {
                    HandleExtLatestOtp(stream, req, isTrueLocal);
                    client.Close();
                    return;
                }

                if (req.Path == "/api/ext/handoff" && req.Method == "POST")
                {
                    HandleExtHandoff(stream, req, isTrueLocal);
                    client.Close();
                    return;
                }

                if (req.Path == "/api/local/send-file" && req.Method == "POST")
                {
                    HandleLocalSendFile(stream, req, isTrueLocal);
                    client.Close();
                    return;
                }

                if (req.Path == "/ws/ext" && req.Method == "GET")
                {
                    HandleExtWebSocket(client, stream, req, isTrueLocal, remoteIp);
                    return;
                }

                // Optional test-only local helper (active ONLY when launched with --enable-test-api)
                if (_enableTestApi && isTrueLocal && req.Path == "/api/test/issue-pair" && req.Method == "POST")
                {
                    Dictionary<string, object> p = IssuePairingSession();
                    WriteJsonResponse(stream, 200, "OK", ConfigStore.CreateSerializer().Serialize(p), null);
                    client.Close();
                    return;
                }

                // 2) Slug-protected remote endpoints (reachable via Funnel /pb/<slug>/... or Tailscale direct)
                string normPath = NormalizeRemotePath(req.Path);
                string expectedPrefix = "/" + _store.Data.secret_slug + "/";
                if (!normPath.StartsWith(expectedPrefix, StringComparison.Ordinal))
                {
                    WriteJsonResponse(stream, 404, "Not Found", "{\"error\":\"not_found\"}", null);
                    client.Close();
                    return;
                }

                string subPath = normPath.Substring(expectedPrefix.Length - 1); // starts with "/"

                if (!_store.Data.remote_enabled)
                {
                    WriteJsonResponse(stream, 403, "Forbidden", "{\"error\":\"remote_disabled\"}", null);
                    client.Close();
                    return;
                }

                if (IsIpLockedOut(clientIp))
                {
                    WriteJsonResponse(stream, 429, "Too Many Requests", "{\"error\":\"rate_limited\"}", null);
                    client.Close();
                    return;
                }

                if (subPath == "/api/pair" && req.Method == "POST")
                {
                    HandlePair(stream, req, clientIp);
                    client.Close();
                    return;
                }

                if (subPath == "/api/apk-info" && req.Method == "GET")
                {
                    HandleApkInfo(stream, req, subPath, clientIp);
                    client.Close();
                    return;
                }

                if (subPath == "/api/apk" && req.Method == "GET")
                {
                    HandleApkDownload(stream, req, subPath, clientIp);
                    client.Close();
                    return;
                }

                if (subPath == "/ws/phone" && req.Method == "GET")
                {
                    HandlePhoneWebSocket(client, stream, req, clientIp);
                    return;
                }

                WriteJsonResponse(stream, 404, "Not Found", "{\"error\":\"not_found\"}", null);
                client.Close();
            }
            catch
            {
                try { client.Close(); } catch { }
            }
        }

        private static string NormalizeRemotePath(string rawPath)
        {
            if (string.IsNullOrEmpty(rawPath)) return "/";
            int q = rawPath.IndexOf('?');
            string p = q >= 0 ? rawPath.Substring(0, q) : rawPath;
            if (p.StartsWith("/pb/", StringComparison.Ordinal))
            {
                p = p.Substring(3);
            }
            return p;
        }

        private static bool IsTrueLocalhost(IPAddress remoteIp, Dictionary<string, string> headers)
        {
            if (remoteIp == null || !IPAddress.IsLoopback(remoteIp)) return false;
            foreach (string k in headers.Keys)
            {
                if (k == "x-forwarded-for" || k == "x-forwarded-host" || k == "x-forwarded-proto"
                    || k == "forwarded" || k.StartsWith("tailscale-", StringComparison.Ordinal))
                {
                    return false;
                }
            }
            string host;
            if (!headers.TryGetValue("host", out host) || string.IsNullOrEmpty(host)) return false;
            string h = host.Trim().ToLowerInvariant();
            return h == "127.0.0.1" || h.StartsWith("127.0.0.1:", StringComparison.Ordinal)
                || h == "localhost" || h.StartsWith("localhost:", StringComparison.Ordinal);
        }

        private static string ExtractClientIp(IPAddress remoteIp, Dictionary<string, string> headers)
        {
            if (remoteIp != null && IPAddress.IsLoopback(remoteIp))
            {
                string xff;
                if (headers.TryGetValue("x-forwarded-for", out xff) && !string.IsNullOrEmpty(xff))
                {
                    string[] parts = xff.Split(',');
                    string first = parts[0].Trim();
                    if (!string.IsNullOrEmpty(first)) return first;
                }
            }
            return remoteIp != null ? remoteIp.ToString() : "unknown";
        }

        private bool IsAllowedExtensionOrigin(string origin)
        {
            if (string.IsNullOrEmpty(origin)) return false;
            return origin.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsIpLockedOut(string ip)
        {
            long now = CryptoUtil.UnixTimeSeconds();
            lock (_rateLock)
            {
                FailRecord rec;
                if (_failMap.TryGetValue(ip, out rec))
                {
                    if (rec.LockedUntilUnix > now) return true;
                    if (rec.LockedUntilUnix > 0 && rec.LockedUntilUnix <= now)
                    {
                        rec.Count = 0;
                        rec.LockedUntilUnix = 0;
                    }
                }
            }
            return false;
        }

        private void RecordAuthFailure(string ip)
        {
            long now = CryptoUtil.UnixTimeSeconds();
            lock (_rateLock)
            {
                FailRecord rec;
                if (!_failMap.TryGetValue(ip, out rec))
                {
                    rec = new FailRecord();
                    _failMap[ip] = rec;
                }
                rec.Count++;
                if (rec.Count >= 5)
                {
                    rec.LockedUntilUnix = now + 900; // 15 minutes
                    SafeLog.Warn("IP locked out for 15 min after 5 auth failures: " + ip);
                }
            }
        }

        private void ClearAuthFailure(string ip)
        {
            lock (_rateLock)
            {
                _failMap.Remove(ip);
            }
        }

        private void HandleHealth(NetworkStream stream)
        {
            int extCount;
            lock (_extLock)
            {
                extCount = _extSessions.Count;
            }
            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["service"] = "phoneb";
            res["version"] = AppMeta.Version;
            res["bound_endpoints"] = GetBoundEndpoints();
            res["phone_connected"] = IsPhoneConnected;
            res["device_name"] = ConnectedDeviceName ?? "";
            res["battery_pct"] = PhoneBatteryPct;
            res["ext_clients"] = extCount;
            res["remote_enabled"] = _store.Data.remote_enabled;
            res["monitor_policy"] = _store.Data.monitor_policy;
            res["popup_position"] = _store.Data.popup_position;
            res["ui_theme"] = _store.Data.ui_theme;
            res["fullscreen_quiet_mode"] = _store.Data.fullscreen_quiet_mode;
            res["privacy_mode"] = PrivacyModeActive;
            res["privacy_remaining_sec"] = PrivacyRemainingSec;
            res["app_version"] = ConnectedAppVersion ?? "";
            WriteJsonResponse(stream, 200, "OK", ConfigStore.CreateSerializer().Serialize(res), null);
        }

        private void HandlePair(NetworkStream stream, HttpReq req, string clientIp)
        {
            Dictionary<string, object> body = null;
            try
            {
                body = ConfigStore.CreateSerializer().Deserialize<Dictionary<string, object>>(req.Body ?? "");
            }
            catch { }

            string code = GetStr(body, "pair_code");
            string deviceName = GetStr(body, "device_name");
            if (string.IsNullOrEmpty(deviceName)) deviceName = "Android Phone";

            bool valid = false;
            long now = CryptoUtil.UnixTimeSeconds();
            lock (_pairLock)
            {
                if (!string.IsNullOrEmpty(_activePairCode) && now <= _activePairExp
                    && CryptoUtil.ConstantTimeEquals(_activePairCode, code))
                {
                    valid = true;
                    // Single-use immediate invalidation
                    _activePairCode = null;
                    _activePairExp = 0;
                }
            }

            if (!valid)
            {
                RecordAuthFailure(clientIp);
                WriteJsonResponse(stream, 401, "Unauthorized", "{\"ok\":false,\"error\":\"invalid_or_expired_pair_code\"}", null);
                return;
            }

            ClearAuthFailure(clientIp);
            _store.RotatePhoneCredentials();
            SafeLog.Info("Phone paired successfully: " + deviceName);

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["auth_token"] = _store.Data.auth_token;
            res["hmac_secret"] = _store.Data.hmac_secret;
            res["pc_name"] = Environment.MachineName;
            res["protocol_version"] = 1;
            WriteJsonResponse(stream, 200, "OK", ConfigStore.CreateSerializer().Serialize(res), null);

            Action<string> cb = OnPairingCompleted;
            if (cb != null) cb(deviceName);
        }

        private bool VerifyPhoneHttpAuth(HttpReq req, string subPath, string clientIp)
        {
            string authHeader, tsStr, sig;
            req.Headers.TryGetValue("authorization", out authHeader);
            req.Headers.TryGetValue("x-pb-timestamp", out tsStr);
            req.Headers.TryGetValue("x-pb-signature", out sig);

            string bearer = "";
            if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                bearer = authHeader.Substring(7).Trim();
            }

            long ts;
            bool tsOk = long.TryParse(tsStr, out ts) && Math.Abs(CryptoUtil.UnixTimeSeconds() - ts) <= 60;
            bool tokenOk = CryptoUtil.ConstantTimeEquals(bearer, _store.Data.auth_token);
            string expectedSig = CryptoUtil.HmacSha256Hex(_store.Data.hmac_secret, req.Method + "|" + subPath + "|" + tsStr + "|" + bearer);
            bool sigOk = CryptoUtil.ConstantTimeEquals(sig, expectedSig);

            if (!tsOk || !tokenOk || !sigOk)
            {
                RecordAuthFailure(clientIp);
                return false;
            }
            ClearAuthFailure(clientIp);
            return true;
        }

        private static string ResolveDistApkPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string direct = Path.Combine(baseDir, "dist", "PhoneB.apk");
            if (File.Exists(direct)) return direct;
            string parent = Path.GetFullPath(Path.Combine(baseDir, "..", "dist", "PhoneB.apk"));
            if (File.Exists(parent)) return parent;
            return direct;
        }

        private void HandleApkInfo(NetworkStream stream, HttpReq req, string subPath, string clientIp)
        {
            if (!VerifyPhoneHttpAuth(req, subPath, clientIp))
            {
                WriteJsonResponse(stream, 401, "Unauthorized", "{\"ok\":false,\"error\":\"unauthorized\"}", null);
                return;
            }

            string apkPath = ResolveDistApkPath();
            if (!File.Exists(apkPath))
            {
                WriteJsonResponse(stream, 404, "Not Found", "{\"ok\":false,\"available\":false,\"error\":\"apk_not_built\"}", null);
                return;
            }

            FileInfo fi = new FileInfo(apkPath);
            int versionCode = 0;
            string versionName = "1.0.0";
            string sha256 = "";

            string metaPath = Path.Combine(Path.GetDirectoryName(apkPath), "apk_meta.json");
            if (File.Exists(metaPath))
            {
                try
                {
                    string rawMeta = File.ReadAllText(metaPath, Encoding.UTF8);
                    Dictionary<string, object> meta = ConfigStore.CreateSerializer().Deserialize<Dictionary<string, object>>(rawMeta);
                    versionCode = GetInt(meta, "version_code", 0);
                    string vn = GetStr(meta, "version_name");
                    if (!string.IsNullOrEmpty(vn)) versionName = vn;
                    sha256 = GetStr(meta, "sha256");
                }
                catch { }
            }

            if (string.IsNullOrEmpty(sha256))
            {
                try
                {
                    using (FileStream fs = File.OpenRead(apkPath))
                    using (SHA256 sha = SHA256.Create())
                    {
                        sha256 = CryptoUtil.ToHex(sha.ComputeHash(fs)).ToUpperInvariant();
                    }
                }
                catch { }
            }

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["available"] = true;
            res["version_code"] = versionCode;
            res["version_name"] = versionName;
            res["size"] = fi.Length;
            res["sha256"] = sha256;
            WriteJsonResponse(stream, 200, "OK", ConfigStore.CreateSerializer().Serialize(res), null);
        }

        private void HandleApkDownload(NetworkStream stream, HttpReq req, string subPath, string clientIp)
        {
            if (!VerifyPhoneHttpAuth(req, subPath, clientIp))
            {
                WriteJsonResponse(stream, 401, "Unauthorized", "{\"ok\":false,\"error\":\"unauthorized\"}", null);
                return;
            }

            string apkPath = ResolveDistApkPath();
            if (!File.Exists(apkPath))
            {
                WriteJsonResponse(stream, 404, "Not Found", "{\"ok\":false,\"error\":\"apk_not_built\"}", null);
                return;
            }

            try
            {
                FileInfo fi = new FileInfo(apkPath);
                StringBuilder sb = new StringBuilder();
                sb.Append("HTTP/1.1 200 OK\r\n");
                sb.Append("Content-Type: application/vnd.android.package-archive\r\n");
                sb.Append("Content-Disposition: attachment; filename=\"PhoneB.apk\"\r\n");
                sb.Append("Cache-Control: no-store\r\n");
                sb.Append("Content-Length: ").Append(fi.Length).Append("\r\n");
                sb.Append("Connection: close\r\n\r\n");
                byte[] hdr = Encoding.ASCII.GetBytes(sb.ToString());
                stream.Write(hdr, 0, hdr.Length);

                byte[] chunk = new byte[65536];
                using (FileStream fs = File.OpenRead(apkPath))
                {
                    int read;
                    while ((read = fs.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        stream.Write(chunk, 0, read);
                    }
                }
                stream.Flush();
                SafeLog.Info("Served authenticated APK update (" + fi.Length + " bytes) to " + clientIp);
            }
            catch (Exception ex)
            {
                SafeLog.Warn("APK stream failed: " + ex.Message);
            }
        }

        private bool VerifyExtHttpAuth(HttpReq req, out string corsOrigin)
        {
            corsOrigin = null;
            string origin;
            if (req.Headers.TryGetValue("origin", out origin) && !string.IsNullOrEmpty(origin))
            {
                if (!IsAllowedExtensionOrigin(origin)) return false;
                corsOrigin = origin;
            }

            string token, tsStr, sig;
            req.Headers.TryGetValue("x-pb-ext-token", out token);
            req.Headers.TryGetValue("x-pb-timestamp", out tsStr);
            req.Headers.TryGetValue("x-pb-signature", out sig);

            long ts;
            if (!long.TryParse(tsStr, out ts)) return false;
            if (Math.Abs(CryptoUtil.UnixTimeSeconds() - ts) > 60) return false;
            if (!CryptoUtil.ConstantTimeEquals(token, _store.Data.ext_token)) return false;

            string expected = CryptoUtil.HmacSha256Hex(_store.Data.ext_secret,
                req.Method + "|" + req.Path + "|" + ts + "|" + token);
            return CryptoUtil.ConstantTimeEquals(sig, expected);
        }

        private void HandleExtLatestOtp(NetworkStream stream, HttpReq req, bool isTrueLocal)
        {
            if (!isTrueLocal)
            {
                WriteJsonResponse(stream, 404, "Not Found", "{\"error\":\"not_found\"}", null);
                return;
            }
            string corsOrigin;
            if (!VerifyExtHttpAuth(req, out corsOrigin))
            {
                WriteJsonResponse(stream, 401, "Unauthorized", "{\"ok\":false,\"error\":\"unauthorized\"}", corsOrigin);
                return;
            }

            LatestOtpEntry entry = null;
            long now = CryptoUtil.UnixTimeSeconds();
            lock (_otpLock)
            {
                if (_latestOtp != null)
                {
                    if (_latestOtp.used || now > _latestOtp.expires_at_unix)
                    {
                        _latestOtp.code = "";
                        _latestOtp = null;
                    }
                    else
                    {
                        entry = _latestOtp;
                    }
                }
            }

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["phone_connected"] = IsPhoneConnected;
            if (entry != null)
            {
                Dictionary<string, object> otpObj = new Dictionary<string, object>();
                otpObj["id"] = entry.id;
                otpObj["code"] = entry.code;
                otpObj["source_app"] = entry.source_app;
                otpObj["sender"] = entry.sender;
                otpObj["preview_text"] = entry.preview_text;
                otpObj["expires_in_sec"] = (int)Math.Max(1, entry.expires_at_unix - now);
                otpObj["confidence"] = entry.confidence;
                otpObj["ts"] = entry.received_ts_ms;
                res["otp"] = otpObj;
            }
            else
            {
                res["otp"] = null;
            }
            WriteJsonResponse(stream, 200, "OK", ConfigStore.CreateSerializer().Serialize(res), corsOrigin);
        }

        private void HandleExtHandoff(NetworkStream stream, HttpReq req, bool isTrueLocal)
        {
            if (!isTrueLocal)
            {
                WriteJsonResponse(stream, 404, "Not Found", "{\"error\":\"not_found\"}", null);
                return;
            }
            string corsOrigin;
            if (!VerifyExtHttpAuth(req, out corsOrigin))
            {
                WriteJsonResponse(stream, 401, "Unauthorized", "{\"ok\":false,\"error\":\"unauthorized\"}", corsOrigin);
                return;
            }
            Dictionary<string, object> body = null;
            try { body = ConfigStore.CreateSerializer().Deserialize<Dictionary<string, object>>(req.Body ?? ""); }
            catch { }
            string url = GetStr(body, "url");
            string title = GetStr(body, "title");
            if (string.IsNullOrEmpty(url) || (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                WriteJsonResponse(stream, 400, "Bad Request", "{\"ok\":false,\"error\":\"invalid_url\"}", corsOrigin);
                return;
            }

            Action<string, string> cb = OnExtHandoffUrl;
            if (cb != null) cb(url, title);
            WriteJsonResponse(stream, 200, "OK", "{\"ok\":true}", corsOrigin);
        }

        private void HandleLocalSendFile(NetworkStream stream, HttpReq req, bool isTrueLocal)
        {
            if (!isTrueLocal)
            {
                WriteJsonResponse(stream, 404, "Not Found", "{\"error\":\"not_found\"}", null);
                return;
            }
            // Reject any request carrying a browser Origin header so web pages/extensions cannot trigger local file reads
            string origin;
            if (req.Headers.TryGetValue("origin", out origin) && !string.IsNullOrEmpty(origin))
            {
                WriteJsonResponse(stream, 403, "Forbidden", "{\"ok\":false,\"error\":\"origin_forbidden\"}", null);
                return;
            }

            string corsOrigin;
            if (!VerifyExtHttpAuth(req, out corsOrigin))
            {
                WriteJsonResponse(stream, 401, "Unauthorized", "{\"ok\":false,\"error\":\"unauthorized\"}", null);
                return;
            }

            Dictionary<string, object> body = null;
            try { body = ConfigStore.CreateSerializer().Deserialize<Dictionary<string, object>>(req.Body ?? ""); }
            catch { }

            List<string> paths = new List<string>();
            if (body != null)
            {
                string single = GetStr(body, "path");
                if (!string.IsNullOrEmpty(single)) paths.Add(single);

                object arrObj;
                if (body.TryGetValue("paths", out arrObj) && arrObj is System.Collections.ArrayList)
                {
                    System.Collections.ArrayList arr = (System.Collections.ArrayList)arrObj;
                    for (int i = 0; i < arr.Count; i++)
                    {
                        if (arr[i] != null)
                        {
                            string p = arr[i].ToString();
                            if (!string.IsNullOrEmpty(p) && !paths.Contains(p)) paths.Add(p);
                        }
                    }
                }
            }

            if (paths.Count == 0)
            {
                WriteJsonResponse(stream, 400, "Bad Request", "{\"ok\":false,\"error\":\"missing_path\"}", null);
                return;
            }

            Action<string[]> cb = OnLocalSendFiles;
            if (cb != null) cb(paths.ToArray());

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true;
            res["queued"] = paths.Count;
            res["phone_connected"] = IsPhoneConnected;
            WriteJsonResponse(stream, 200, "OK", ConfigStore.CreateSerializer().Serialize(res), null);
        }

        private void HandlePhoneWebSocket(TcpClient client, NetworkStream stream, HttpReq req, string clientIp)
        {
            string authHeader, tsStr, sig, wsKey;
            req.Headers.TryGetValue("authorization", out authHeader);
            req.Headers.TryGetValue("x-pb-timestamp", out tsStr);
            req.Headers.TryGetValue("x-pb-signature", out sig);
            req.Headers.TryGetValue("sec-websocket-key", out wsKey);

            string bearer = "";
            if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                bearer = authHeader.Substring(7).Trim();
            }

            long ts;
            bool tsOk = long.TryParse(tsStr, out ts) && Math.Abs(CryptoUtil.UnixTimeSeconds() - ts) <= 60;
            bool tokenOk = CryptoUtil.ConstantTimeEquals(bearer, _store.Data.auth_token);
            string expectedSig = CryptoUtil.HmacSha256Hex(_store.Data.hmac_secret, "WS|/ws/phone|" + tsStr + "|" + bearer);
            bool sigOk = CryptoUtil.ConstantTimeEquals(sig, expectedSig);

            if (!tsOk || !tokenOk || !sigOk || string.IsNullOrEmpty(wsKey))
            {
                RecordAuthFailure(clientIp);
                WriteJsonResponse(stream, 401, "Unauthorized", "{\"error\":\"unauthorized\"}", null);
                client.Close();
                return;
            }

            ClearAuthFailure(clientIp);
            WriteWsHandshake(stream, wsKey);

            WsSession session = new WsSession(client, stream, clientIp);
            session.Authenticated = true;

            WsSession previous = null;
            lock (_phoneLock)
            {
                previous = _phoneSession;
                _phoneSession = session;
            }
            if (previous != null) previous.SendClose(1000, "replaced");

            SafeLog.Info("Phone WebSocket connected from " + clientIp);
            BroadcastExtPhoneStatus(true, PhoneBatteryPct);
            Action<string, int, bool> stateCb = OnPhoneStateChanged;
            if (stateCb != null) stateCb(ConnectedDeviceName, PhoneBatteryPct, PhoneCharging);

            try
            {
                client.ReceiveTimeout = 150000; // 150s idle timeout (phone pings every 60s)
                ReadWsLoop(session, delegate(string text)
                {
                    ProcessPhoneTextMessage(session, text);
                });
            }
            finally
            {
                session.CloseQuietly();
                bool removed = false;
                lock (_phoneLock)
                {
                    if (_phoneSession == session)
                    {
                        _phoneSession = null;
                        removed = true;
                    }
                }
                if (removed)
                {
                    SafeLog.Info("Phone WebSocket disconnected");
                    BroadcastExtPhoneStatus(false, -1);
                    Action<string, int, bool> discCb = OnPhoneStateChanged;
                    if (discCb != null) discCb("", -1, false);
                }
            }
        }

        private void ProcessPhoneTextMessage(WsSession session, string text)
        {
            Dictionary<string, object> msg = null;
            try
            {
                msg = ConfigStore.CreateSerializer().Deserialize<Dictionary<string, object>>(text);
            }
            catch
            {
                return;
            }
            if (msg == null) return;

            string type = GetStr(msg, "type");
            if (type == "ping")
            {
                Dictionary<string, object> pong = new Dictionary<string, object>();
                pong["type"] = "pong";
                pong["ts"] = CryptoUtil.UnixTimeMilliseconds();
                session.SendText(ConfigStore.CreateSerializer().Serialize(pong));
                return;
            }
            if (type == "hello")
            {
                string dev = GetStr(msg, "device_name");
                string appVer = GetStr(msg, "app_version");
                int bat = GetInt(msg, "battery_pct", -1);
                bool chg = GetBool(msg, "charging", false);
                if (!string.IsNullOrEmpty(dev)) ConnectedDeviceName = dev;
                if (!string.IsNullOrEmpty(appVer)) ConnectedAppVersion = appVer;
                if (bat >= 0) PhoneBatteryPct = bat;
                PhoneCharging = chg;
                BroadcastExtPhoneStatus(true, PhoneBatteryPct);
                Action<string, int, bool> cb = OnPhoneStateChanged;
                if (cb != null) cb(ConnectedDeviceName, PhoneBatteryPct, PhoneCharging);
                return;
            }
            if (type == "battery_status")
            {
                int bat = GetInt(msg, "battery_pct", -1);
                bool chg = GetBool(msg, "charging", false);
                if (bat >= 0) PhoneBatteryPct = bat;
                PhoneCharging = chg;
                BroadcastExtPhoneStatus(true, PhoneBatteryPct);
                Action<string, int, bool> cb = OnPhoneStateChanged;
                if (cb != null) cb(ConnectedDeviceName, PhoneBatteryPct, PhoneCharging);
                return;
            }

            Action<Dictionary<string, object>> msgCb = OnPhoneMessage;
            if (msgCb != null) msgCb(msg);
        }

        private void HandleExtWebSocket(TcpClient client, NetworkStream stream, HttpReq req, bool isTrueLocal, string remoteIp)
        {
            if (!isTrueLocal)
            {
                WriteJsonResponse(stream, 404, "Not Found", "{\"error\":\"not_found\"}", null);
                client.Close();
                return;
            }

            string origin, wsKey;
            req.Headers.TryGetValue("origin", out origin);
            req.Headers.TryGetValue("sec-websocket-key", out wsKey);

            if (!IsAllowedExtensionOrigin(origin) || string.IsNullOrEmpty(wsKey))
            {
                WriteJsonResponse(stream, 403, "Forbidden", "{\"error\":\"invalid_origin\"}", null);
                client.Close();
                return;
            }

            WriteWsHandshake(stream, wsKey);
            WsSession session = new WsSession(client, stream, remoteIp);
            lock (_extLock)
            {
                _extSessions.Add(session);
            }

            try
            {
                // 5-second deadline for first auth frame
                client.ReceiveTimeout = 5000;
                ReadWsLoop(session, delegate(string text)
                {
                    Dictionary<string, object> msg = null;
                    try { msg = ConfigStore.CreateSerializer().Deserialize<Dictionary<string, object>>(text); }
                    catch { return; }
                    if (msg == null) return;
                    string type = GetStr(msg, "type");

                    if (!session.Authenticated)
                    {
                        if (type != "auth")
                        {
                            session.SendClose(4001, "auth_required");
                            return;
                        }
                        string tok = GetStr(msg, "token");
                        string sig = GetStr(msg, "sig");
                        long ts = GetLong(msg, "ts", 0);
                        bool tsOk = Math.Abs(CryptoUtil.UnixTimeSeconds() - ts) <= 60;
                        bool tokOk = CryptoUtil.ConstantTimeEquals(tok, _store.Data.ext_token);
                        string expSig = CryptoUtil.HmacSha256Hex(_store.Data.ext_secret, "EXT_WS|" + ts + "|" + tok);
                        bool sigOk = CryptoUtil.ConstantTimeEquals(sig, expSig);
                        if (!tsOk || !tokOk || !sigOk)
                        {
                            session.SendClose(4001, "auth_failed");
                            return;
                        }
                        session.Authenticated = true;
                        client.ReceiveTimeout = 90000; // 90s idle timeout (ext pings every 20s)
                        Dictionary<string, object> ok = new Dictionary<string, object>();
                        ok["type"] = "auth_ok";
                        ok["phone_connected"] = IsPhoneConnected;
                        ok["battery_pct"] = PhoneBatteryPct;
                        ok["pc_name"] = Environment.MachineName;
                        session.SendText(ConfigStore.CreateSerializer().Serialize(ok));
                        return;
                    }

                    if (type == "ping")
                    {
                        Dictionary<string, object> pong = new Dictionary<string, object>();
                        pong["type"] = "pong";
                        pong["phone_connected"] = IsPhoneConnected;
                        pong["ts"] = CryptoUtil.UnixTimeMilliseconds();
                        session.SendText(ConfigStore.CreateSerializer().Serialize(pong));
                    }
                    else if (type == "otp_used")
                    {
                        string id = GetStr(msg, "id");
                        MarkLatestOtpUsed(id);
                        Action<string> cb = OnExtOtpUsed;
                        if (cb != null) cb(id);
                    }
                    else if (type == "handoff_url")
                    {
                        string url = GetStr(msg, "url");
                        string title = GetStr(msg, "title");
                        if (!string.IsNullOrEmpty(url) && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                            || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                        {
                            Action<string, string> cb = OnExtHandoffUrl;
                            if (cb != null) cb(url, title);
                        }
                    }
                });
            }
            finally
            {
                session.CloseQuietly();
                lock (_extLock)
                {
                    _extSessions.Remove(session);
                }
            }
        }

        private void ReadWsLoop(WsSession session, Action<string> onTextMessage)
        {
            MemoryStream fragBuffer = null;
            int fragOpcode = 0;

            while (_running && !session.Closed)
            {
                byte[] hdr = ReadExact(session.Stream, 2);
                if (hdr == null) break;

                bool fin = (hdr[0] & 0x80) != 0;
                int opcode = hdr[0] & 0x0F;
                bool masked = (hdr[1] & 0x80) != 0;
                long payloadLen = hdr[1] & 0x7F;

                if (payloadLen == 126)
                {
                    byte[] ext = ReadExact(session.Stream, 2);
                    if (ext == null) break;
                    payloadLen = (ext[0] << 8) | ext[1];
                }
                else if (payloadLen == 127)
                {
                    byte[] ext = ReadExact(session.Stream, 8);
                    if (ext == null) break;
                    payloadLen = 0;
                    for (int i = 0; i < 8; i++) payloadLen = (payloadLen << 8) | ext[i];
                }

                if (payloadLen < 0 || payloadLen > MaxWsPayloadBytes)
                {
                    session.SendClose(1009, "payload_too_large");
                    break;
                }

                byte[] maskKey = null;
                if (masked)
                {
                    maskKey = ReadExact(session.Stream, 4);
                    if (maskKey == null) break;
                }

                byte[] payload = payloadLen > 0 ? ReadExact(session.Stream, (int)payloadLen) : new byte[0];
                if (payload == null) break;

                if (masked && maskKey != null)
                {
                    for (int i = 0; i < payload.Length; i++)
                    {
                        payload[i] = (byte)(payload[i] ^ maskKey[i & 3]);
                    }
                }

                if (opcode == 0x8) // Close
                {
                    session.SendClose(1000, "bye");
                    break;
                }
                if (opcode == 0x9) // Ping
                {
                    session.SendPong(payload);
                    continue;
                }
                if (opcode == 0xA) // Pong
                {
                    continue;
                }

                if (opcode == 0x1 || opcode == 0x2)
                {
                    if (fin)
                    {
                        if (opcode == 0x1)
                        {
                            string text = Encoding.UTF8.GetString(payload);
                            onTextMessage(text);
                        }
                    }
                    else
                    {
                        fragOpcode = opcode;
                        fragBuffer = new MemoryStream();
                        fragBuffer.Write(payload, 0, payload.Length);
                    }
                }
                else if (opcode == 0x0 && fragBuffer != null)
                {
                    if (fragBuffer.Length + payload.Length > MaxWsPayloadBytes)
                    {
                        session.SendClose(1009, "payload_too_large");
                        break;
                    }
                    fragBuffer.Write(payload, 0, payload.Length);
                    if (fin)
                    {
                        byte[] full = fragBuffer.ToArray();
                        fragBuffer.Dispose();
                        fragBuffer = null;
                        if (fragOpcode == 0x1)
                        {
                            string text = Encoding.UTF8.GetString(full);
                            onTextMessage(text);
                        }
                    }
                }
            }
            if (fragBuffer != null) fragBuffer.Dispose();
        }

        public static byte[] BuildWsFrame(byte opcode, byte[] payload)
        {
            int len = payload.Length;
            int hdrLen = 2 + (len <= 125 ? 0 : (len <= 65535 ? 2 : 8));
            byte[] frame = new byte[hdrLen + len];
            frame[0] = (byte)(0x80 | (opcode & 0x0F));
            int pos = 2;
            if (len <= 125)
            {
                frame[1] = (byte)len;
            }
            else if (len <= 65535)
            {
                frame[1] = 126;
                frame[2] = (byte)((len >> 8) & 0xFF);
                frame[3] = (byte)(len & 0xFF);
                pos = 4;
            }
            else
            {
                frame[1] = 127;
                long l = len;
                for (int i = 7; i >= 0; i--)
                {
                    frame[2 + i] = (byte)(l & 0xFF);
                    l >>= 8;
                }
                pos = 10;
            }
            if (len > 0) Array.Copy(payload, 0, frame, pos, len);
            return frame;
        }

        private static byte[] ReadExact(NetworkStream stream, int count)
        {
            byte[] buf = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int n;
                try { n = stream.Read(buf, offset, count - offset); }
                catch { return null; }
                if (n <= 0) return null;
                offset += n;
            }
            return buf;
        }

        private sealed class HttpReq
        {
            public string Method;
            public string Path;
            public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public string Body;
        }

        private static HttpReq ReadHttpRequest(NetworkStream stream)
        {
            MemoryStream ms = new MemoryStream();
            byte[] one = new byte[1];
            int state = 0;
            while (ms.Length < MaxHttpHeaderBytes)
            {
                int n;
                try { n = stream.Read(one, 0, 1); }
                catch { return null; }
                if (n <= 0) return null;
                byte b = one[0];
                ms.WriteByte(b);
                if (state == 0 && b == '\r') state = 1;
                else if (state == 1 && b == '\n') state = 2;
                else if (state == 2 && b == '\r') state = 3;
                else if (state == 3 && b == '\n') break;
                else state = (b == '\r') ? 1 : 0;
            }
            if (state != 3) return null;

            string rawHeader = Encoding.ASCII.GetString(ms.ToArray());
            string[] lines = rawHeader.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return null;
            string[] reqLine = lines[0].Split(' ');
            if (reqLine.Length < 2) return null;

            HttpReq req = new HttpReq();
            req.Method = reqLine[0].Trim().ToUpperInvariant();
            string rawUrl = reqLine[1].Trim();
            int qIdx = rawUrl.IndexOf('?');
            req.Path = qIdx >= 0 ? rawUrl.Substring(0, qIdx) : rawUrl;

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line)) break;
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                string k = line.Substring(0, colon).Trim().ToLowerInvariant();
                string v = line.Substring(colon + 1).Trim();
                req.Headers[k] = v;
            }

            string clStr;
            int contentLen = 0;
            if (req.Headers.TryGetValue("content-length", out clStr))
            {
                int.TryParse(clStr, out contentLen);
            }
            if (contentLen > 0)
            {
                if (contentLen > MaxHttpBodyBytes) return null;
                byte[] bodyBytes = ReadExact(stream, contentLen);
                if (bodyBytes == null) return null;
                req.Body = Encoding.UTF8.GetString(bodyBytes);
            }
            else
            {
                req.Body = "";
            }
            return req;
        }

        private static void WriteWsHandshake(NetworkStream stream, string secKey)
        {
            string accept;
            using (SHA1 sha1 = SHA1.Create())
            {
                byte[] hash = sha1.ComputeHash(Encoding.ASCII.GetBytes(secKey.Trim() + WsMagicGuid));
                accept = Convert.ToBase64String(hash);
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("HTTP/1.1 101 Switching Protocols\r\n");
            sb.Append("Upgrade: websocket\r\n");
            sb.Append("Connection: Upgrade\r\n");
            sb.Append("Sec-WebSocket-Accept: ").Append(accept).Append("\r\n\r\n");
            byte[] bytes = Encoding.ASCII.GetBytes(sb.ToString());
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        private static void WriteCorsPreflight(NetworkStream stream, string origin)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("HTTP/1.1 204 No Content\r\n");
            sb.Append("Access-Control-Allow-Origin: ").Append(origin).Append("\r\n");
            sb.Append("Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n");
            sb.Append("Access-Control-Allow-Headers: Content-Type, X-PhoneB-Ext-Token, X-PhoneB-Timestamp, X-PhoneB-Signature\r\n");
            sb.Append("Content-Length: 0\r\n");
            sb.Append("Connection: close\r\n\r\n");
            byte[] bytes = Encoding.ASCII.GetBytes(sb.ToString());
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        private static void WriteJsonResponse(NetworkStream stream, int code, string reason, string json, string corsOrigin)
        {
            byte[] body = Encoding.UTF8.GetBytes(json ?? "{}");
            StringBuilder sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(code).Append(' ').Append(reason).Append("\r\n");
            sb.Append("Content-Type: application/json; charset=utf-8\r\n");
            sb.Append("Cache-Control: no-store\r\n");
            if (!string.IsNullOrEmpty(corsOrigin))
            {
                sb.Append("Access-Control-Allow-Origin: ").Append(corsOrigin).Append("\r\n");
            }
            sb.Append("Content-Length: ").Append(body.Length).Append("\r\n");
            sb.Append("Connection: close\r\n\r\n");
            byte[] hdr = Encoding.ASCII.GetBytes(sb.ToString());
            stream.Write(hdr, 0, hdr.Length);
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        public static string GetStr(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return "";
            object v;
            if (!dict.TryGetValue(key, out v) || v == null) return "";
            return v.ToString();
        }

        public static int GetInt(Dictionary<string, object> dict, string key, int defVal)
        {
            if (dict == null) return defVal;
            object v;
            if (!dict.TryGetValue(key, out v) || v == null) return defVal;
            try { return Convert.ToInt32(v); }
            catch { return defVal; }
        }

        public static long GetLong(Dictionary<string, object> dict, string key, long defVal)
        {
            if (dict == null) return defVal;
            object v;
            if (!dict.TryGetValue(key, out v) || v == null) return defVal;
            try { return Convert.ToInt64(v); }
            catch { return defVal; }
        }

        public static bool GetBool(Dictionary<string, object> dict, string key, bool defVal)
        {
            if (dict == null) return defVal;
            object v;
            if (!dict.TryGetValue(key, out v) || v == null) return defVal;
            try { return Convert.ToBoolean(v); }
            catch { return defVal; }
        }

        public void Dispose()
        {
            _running = false;
            try { NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged; } catch { }
            try { if (_netDebounceTimer != null) _netDebounceTimer.Dispose(); } catch { }
            lock (_bindLock)
            {
                try { if (_loopbackListener != null) _loopbackListener.Stop(); } catch { }
                try { if (_tailscaleListener != null) _tailscaleListener.Stop(); } catch { }
                try { if (_lanListener != null) _lanListener.Stop(); } catch { }
                _loopbackListener = null;
                _tailscaleListener = null;
                _lanListener = null;
            }
            DisconnectPhone("shutdown");
            List<WsSession> exts;
            lock (_extLock)
            {
                exts = new List<WsSession>(_extSessions);
                _extSessions.Clear();
            }
            for (int i = 0; i < exts.Count; i++) exts[i].SendClose(1001, "shutdown");
        }
    }
}
