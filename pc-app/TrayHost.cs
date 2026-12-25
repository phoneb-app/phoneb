using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PhoneB
{
    internal sealed class QrPairForm : Form
    {
        private readonly BridgeServer _server;
        private readonly PictureBox _qrBox;
        private readonly Label _countdownLbl;
        private readonly Label _urlLbl;
        private readonly TextBox _manualBox;
        private readonly System.Windows.Forms.Timer _tickTimer;
        private long _expUnix = 0;
        private string _currentPairCode = "";

        public QrPairForm(BridgeServer server)
        {
            _server = server;
            Text = "PhoneB — QR로 스마트폰 연결";
            Width = 420;
            Height = 560;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(32, 36, 44);
            ForeColor = Color.FromArgb(244, 246, 250);
            HandleCreated += delegate { DwmNative.ApplyWin11DarkTitleBar(Handle); };

            Label title = new Label();
            title.Text = "📱 PhoneB QR 페어링";
            title.SetBounds(20, 14, 370, 26);
            title.Font = new Font("Malgun Gothic", 12f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(56, 189, 248);
            Controls.Add(title);

            Label desc = new Label();
            desc.Text = "폰의 PhoneB 앱에서 [QR 스캔 연결]을 눌러 스캔하세요.\n같은 집 Wi-Fi 또는 Tailscale Funnel TLS로 자동 연결됩니다.";
            desc.SetBounds(20, 42, 370, 34);
            desc.Font = new Font("Malgun Gothic", 8.5f);
            desc.ForeColor = Color.FromArgb(148, 163, 184);
            Controls.Add(desc);

            _qrBox = new PictureBox();
            _qrBox.SetBounds(68, 84, 272, 272);
            _qrBox.SizeMode = PictureBoxSizeMode.CenterImage;
            _qrBox.BackColor = Color.White;
            Controls.Add(_qrBox);

            _countdownLbl = new Label();
            _countdownLbl.SetBounds(20, 364, 370, 22);
            _countdownLbl.TextAlign = ContentAlignment.MiddleCenter;
            _countdownLbl.Font = new Font("Malgun Gothic", 9.5f, FontStyle.Bold);
            _countdownLbl.ForeColor = Color.FromArgb(52, 211, 153);
            Controls.Add(_countdownLbl);

            _urlLbl = new Label();
            _urlLbl.SetBounds(20, 390, 370, 32);
            _urlLbl.Font = new Font("Consolas", 8f);
            _urlLbl.ForeColor = Color.FromArgb(148, 163, 184);
            Controls.Add(_urlLbl);

            _manualBox = new TextBox();
            _manualBox.SetBounds(20, 426, 364, 24);
            _manualBox.ReadOnly = true;
            _manualBox.BackColor = Color.FromArgb(30, 41, 59);
            _manualBox.ForeColor = Color.FromArgb(226, 232, 240);
            _manualBox.BorderStyle = BorderStyle.FixedSingle;
            _manualBox.Font = new Font("Consolas", 8.5f);
            Controls.Add(_manualBox);

            Button copyBtn = new Button();
            copyBtn.Text = "수동 연결 정보 복사";
            copyBtn.SetBounds(20, 462, 176, 36);
            copyBtn.FlatStyle = FlatStyle.Flat;
            copyBtn.FlatAppearance.BorderSize = 0;
            copyBtn.BackColor = Color.FromArgb(30, 41, 59);
            copyBtn.ForeColor = Color.White;
            copyBtn.Font = new Font("Malgun Gothic", 9f, FontStyle.Bold);
            copyBtn.Click += delegate
            {
                if (!string.IsNullOrEmpty(_manualBox.Text))
                {
                    try { Clipboard.SetText(_manualBox.Text); copyBtn.Text = "복사됨 ✓"; } catch { }
                }
            };
            Controls.Add(copyBtn);

            Button refreshBtn = new Button();
            refreshBtn.Text = "🔄 QR 재발급";
            refreshBtn.SetBounds(208, 462, 176, 36);
            refreshBtn.FlatStyle = FlatStyle.Flat;
            refreshBtn.FlatAppearance.BorderSize = 0;
            refreshBtn.BackColor = Color.FromArgb(14, 165, 233);
            refreshBtn.ForeColor = Color.White;
            refreshBtn.Font = new Font("Malgun Gothic", 9f, FontStyle.Bold);
            refreshBtn.Click += delegate
            {
                copyBtn.Text = "수동 연결 정보 복사";
                IssueNewQr();
            };
            Controls.Add(refreshBtn);

            _tickTimer = new System.Windows.Forms.Timer();
            _tickTimer.Interval = 500;
            _tickTimer.Tick += delegate
            {
                long rem = _expUnix - CryptoUtil.UnixTimeSeconds();
                if (rem <= 0)
                {
                    _countdownLbl.Text = "⏱ 만료됨 — [QR 재발급]을 눌러주세요";
                    _countdownLbl.ForeColor = Color.FromArgb(251, 113, 133);
                }
                else
                {
                    _countdownLbl.Text = string.Format("유효 시간: {0}초 (1회용 보안 코드)", rem);
                    _countdownLbl.ForeColor = Color.FromArgb(52, 211, 153);
                }
            };

            IssueNewQr();
            _tickTimer.Start();
            FormClosed += delegate
            {
                _tickTimer.Stop();
                _tickTimer.Dispose();
                if (_qrBox.Image != null) _qrBox.Image.Dispose();
            };
        }

        private void IssueNewQr()
        {
            Dictionary<string, object> payload = _server.IssuePairingSession();
            string json = ConfigStore.CreateSerializer().Serialize(payload);
            _expUnix = Convert.ToInt64(payload["exp"]);
            _currentPairCode = payload["pair_code"].ToString();
            string url = payload["url"].ToString();

            if (_qrBox.Image != null) _qrBox.Image.Dispose();
            _qrBox.Image = QrCodeGen.RenderBitmap(json, 260, 3);
            string modeLabel = url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? "Funnel TLS: "
                : (string.IsNullOrEmpty(url) ? "연결 가능한 네트워크 없음 (Wi-Fi/Tailscale 확인)" : "로컬 Wi-Fi/Tailscale: ");
            _urlLbl.Text = modeLabel + (url.Length > 48 ? url.Substring(0, 45) + "..." : url);
            _manualBox.Text = url + "|" + _currentPairCode;
        }
    }

    internal sealed class TrayHost : ApplicationContext
    {
        private readonly ConfigStore _store;
        private readonly BridgeServer _server;
        private readonly ClipboardBridge _clipboard;
        private readonly PopupManager _popups;
        private readonly Control _uiInvoker;
        private readonly NotifyIcon _trayIcon;
        private readonly bool _headless;
        private QrPairForm _activeQrForm = null;

        private ToolStripMenuItem _miStatus;
        private ToolStripMenuItem _miMonSecondary;
        private ToolStripMenuItem _miMonPrimary;
        private ToolStripMenuItem _miMonSmart;
        private ToolStripMenuItem _miOtpCopy;
        private ToolStripMenuItem _miOtpModePopup;
        private ToolStripMenuItem _miOtpModeCountdown;
        private ToolStripMenuItem _miOtpAutoEnter;
        private ToolStripMenuItem _miClipboard;
        private ToolStripMenuItem _miPcToPhoneAuto;
        private ToolStripMenuItem _miAutoCopyImg;
        private ToolStripMenuItem _miAutoOpenImg;
        private ToolStripMenuItem _miBlockKakao;
        private ToolStripMenuItem _miDnd;
        private ToolStripMenuItem _miRemoteEnabled;

        private readonly Dictionary<string, long> _otpDedup = new Dictionary<string, long>();

        public TrayHost(ConfigStore store, bool headless, bool enableTestApi)
        {
            _store = store;
            _headless = headless;

            _uiInvoker = new Control();
            _uiInvoker.CreateControl();

            _server = new BridgeServer(_store, enableTestApi);
            _clipboard = new ClipboardBridge(_store);
            _popups = new PopupManager(_store);

            WireEvents();
            _server.Start();

            if (!_headless)
            {
                _trayIcon = new NotifyIcon();
                _trayIcon.Icon = CreateTrayIcon(Color.FromArgb(148, 163, 184));
                _trayIcon.Text = "PhoneB — 폰 연결 대기 중";
                _trayIcon.ContextMenuStrip = BuildMenu();
                _trayIcon.DoubleClick += delegate { OpenQrDialog(); };
                _trayIcon.Visible = true;
                RefreshMenuChecks();

                if (_store.Data.auto_check_updates)
                {
                    System.Windows.Forms.Timer initUpd = new System.Windows.Forms.Timer();
                    initUpd.Interval = 5000;
                    initUpd.Tick += delegate
                    {
                        initUpd.Stop();
                        initUpd.Dispose();
                        CheckForUpdates(true);
                    };
                    initUpd.Start();
                }
            }
        }

        private void CheckForUpdates(bool silentIfLatest)
        {
            UpdateChecker.CheckAsync(delegate(ReleaseInfo info, bool hasNewer, string err)
            {
                UiRun(delegate
                {
                    if (_headless) return;
                    if (hasNewer && info != null)
                    {
                        string noteLine = string.IsNullOrEmpty(info.Notes)
                            ? "새 기능이 포함된 최신 버전입니다."
                            : info.Notes.Replace("\r\n", " ").Replace("\n", " ").Trim();
                        if (noteLine.Length > 72) noteLine = noteLine.Substring(0, 69) + "...";
                        _popups.ShowPopup(new PopupPayload
                        {
                            Kind = PopupKind.Update,
                            Subtitle = "PhoneB 업데이트 · v" + AppMeta.Version + " → v" + info.Version,
                            Title = "새 버전 v" + info.Version + " 출시됨",
                            Body = noteLine,
                            UpdateRelease = info,
                            AutoCloseMs = 15000
                        });
                    }
                    else if (!silentIfLatest)
                    {
                        _popups.ShowPopup(new PopupPayload
                        {
                            Kind = PopupKind.App,
                            Subtitle = "PhoneB 업데이트",
                            Title = string.IsNullOrEmpty(err) ? ("최신 버전 사용 중 (v" + AppMeta.Version + ")") : "업데이트 확인 실패",
                            Body = string.IsNullOrEmpty(err) ? "이미 최신 버전입니다." : err,
                            AutoCloseMs = 4000
                        });
                    }
                });
            });
        }

        private void WireEvents()
        {
            _server.OnPhoneStateChanged += delegate(string devName, int bat, bool chg)
            {
                UiRun(delegate
                {
                    UpdateTrayStatus(devName, bat, chg);
                });
            };

            _server.OnPairingCompleted += delegate(string devName)
            {
                UiRun(delegate
                {
                    if (_activeQrForm != null && !_activeQrForm.IsDisposed)
                    {
                        _activeQrForm.Close();
                    }
                    if (!_headless)
                    {
                        _popups.ShowPopup(new PopupPayload
                        {
                            Kind = PopupKind.App,
                            Subtitle = "PhoneB",
                            Title = "페어링 완료",
                            Body = devName + " 기기가 안전하게 연결되었습니다.",
                            AutoCloseMs = 5000
                        });
                    }
                });
            };

            _server.OnPhoneMessage += delegate(Dictionary<string, object> msg)
            {
                UiRun(delegate
                {
                    HandlePhoneMessage(msg);
                });
            };

            _server.OnExtOtpUsed += delegate(string otpId)
            {
                UiRun(delegate
                {
                    _clipboard.TriggerEarlyOtpRestore(3);
                });
            };

            _server.OnExtHandoffUrl += delegate(string url, string title)
            {
                SendHandoffUrlToPhone(url, title);
            };

            _clipboard.OnLocalClipboardChanged += delegate(string kind, string text, string imgB64, string sha)
            {
                if (!_server.IsPhoneConnected) return;
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["type"] = "clipboard_sync";
                msg["kind"] = kind;
                if (kind == "text") msg["text"] = text;
                else { msg["image_b64"] = imgB64; msg["mime"] = "image/png"; }
                msg["sha256"] = sha;
                _server.SendToPhone(msg);
            };

            _clipboard.OnHandoffHotkeyPressed += delegate
            {
                HandoffClipboardUrl();
            };

            _clipboard.OnSendClipboardHotkeyPressed += delegate
            {
                SendCurrentClipboardToPhone();
            };

            _popups.OnOtpAutoType += delegate(string code, bool autoEnter)
            {
                bool ok = InputHelper.TypeText(code, autoEnter);
                _server.MarkLatestOtpUsed(null);
                if (ok)
                {
                    _clipboard.TriggerEarlyOtpRestore(3);
                }
                else
                {
                    // Elevated/UIPI fallback: keep in clipboard and inform user subtly
                    _clipboard.SetOtpWithAutoRestore(code, _store.Data.otp_restore_sec);
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.App,
                        Subtitle = "PhoneB",
                        Title = "관리자 창 입력 제한",
                        Body = "클립보드에 복사되었습니다. Ctrl+V로 붙여넣어 주세요.",
                        AutoCloseMs = 3500
                    });
                }
            };

            _popups.OnOtpCopy += delegate(string code)
            {
                _clipboard.SetOtpWithAutoRestore(code, _store.Data.otp_restore_sec);
            };

            _popups.OnCallAction += delegate(string cmd, string phoneNumber)
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["type"] = "call_action";
                msg["action_id"] = Guid.NewGuid().ToString("N");
                msg["command"] = cmd;
                msg["number"] = phoneNumber ?? "";
                if (cmd == "reject_with_sms") msg["sms_text"] = _store.Data.reject_sms_text;
                _server.SendToPhone(msg);
            };

            _popups.OnDismissPhoneNotif += delegate(string notifKey)
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["type"] = "dismiss_sync";
                msg["notif_key"] = notifKey ?? "";
                _server.SendToPhone(msg);
            };

            _popups.OnFileOpen += delegate(string filePath)
            {
                OpenFileWithDefaultApp(filePath);
            };

            _popups.OnFileCopyImage += delegate(string filePath)
            {
                _clipboard.ApplyIncomingImageFile(filePath);
            };

            _popups.OnFileRevealFolder += delegate(string filePath)
            {
                try
                {
                    if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                        Process.Start("explorer.exe", "/select,\"" + filePath + "\"");
                    else
                        Process.Start("explorer.exe", _store.Data.inbox_dir);
                }
                catch { }
            };

            _popups.OnUpdateApply += delegate(ReleaseInfo info)
            {
                UpdateChecker.DownloadAndApplyUpdateAsync(info, delegate(bool ok, string msg)
                {
                    UiRun(delegate
                    {
                        if (ok)
                        {
                            ExitThread();
                        }
                        else
                        {
                            _popups.ShowPopup(new PopupPayload
                            {
                                Kind = PopupKind.App,
                                Subtitle = "PhoneB 업데이트",
                                Title = "자동 업데이트 실패",
                                Body = msg,
                                AutoCloseMs = 5000
                            });
                        }
                    });
                });
            };
        }

        private void HandlePhoneMessage(Dictionary<string, object> msg)
        {
            string type = BridgeServer.GetStr(msg, "type");
            if (type == "otp")
            {
                string code = BridgeServer.GetStr(msg, "code");
                string sourceApp = BridgeServer.GetStr(msg, "source_app");
                string sender = BridgeServer.GetStr(msg, "sender");
                string preview = BridgeServer.GetStr(msg, "preview_text");
                int expSec = BridgeServer.GetInt(msg, "expires_in_sec", 180);
                string notifKey = BridgeServer.GetStr(msg, "notif_key");
                string id = BridgeServer.GetStr(msg, "id");
                if (string.IsNullOrEmpty(id)) id = Guid.NewGuid().ToString("N");

                if (string.IsNullOrEmpty(code)) return;

                // 5-second dedup guard (SMS_RECEIVED + NotificationListener double arrival)
                long nowMs = CryptoUtil.UnixTimeMilliseconds();
                long lastMs;
                if (_otpDedup.TryGetValue(code, out lastMs) && (nowMs - lastMs) < 5000)
                {
                    return;
                }
                _otpDedup[code] = nowMs;

                // Never log raw OTP!
                SafeLog.Info("OTP received from " + sourceApp + " (len=" + code.Length + ")");

                LatestOtpEntry entry = new LatestOtpEntry
                {
                    id = id,
                    code = code,
                    source_app = string.IsNullOrEmpty(sourceApp) ? "SMS" : sourceApp,
                    sender = sender,
                    preview_text = preview,
                    expires_in_sec = expSec,
                    confidence = 0.95,
                    received_ts_ms = nowMs,
                    expires_at_unix = CryptoUtil.UnixTimeSeconds() + expSec,
                    used = false
                };
                _server.PublishOtpToExtensions(entry);

                if (_store.Data.otp_auto_copy)
                {
                    _clipboard.SetOtpWithAutoRestore(code, _store.Data.otp_restore_sec);
                }

                if (!_headless)
                {
                    string title = string.IsNullOrEmpty(sender) ? entry.source_app : (entry.source_app + " · " + sender);
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.Otp,
                        Id = id,
                        NotifKey = notifKey,
                        Title = title,
                        Body = preview,
                        OtpCode = code,
                        AutoCloseMs = 25000
                    });
                }
            }
            else if (type == "call")
            {
                string state = BridgeServer.GetStr(msg, "state");
                string number = BridgeServer.GetStr(msg, "number");
                string contact = BridgeServer.GetStr(msg, "contact_name");
                if (!_headless)
                {
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.Call,
                        Title = string.IsNullOrEmpty(contact) ? number : contact,
                        PhoneNumber = number,
                        CallState = state,
                        AutoCloseMs = 30000
                    });
                }
            }
            else if (type == "sms" || type == "notification")
            {
                string pkg = BridgeServer.GetStr(msg, "package_name");
                string appName = BridgeServer.GetStr(msg, "app_name");
                string sender = BridgeServer.GetStr(msg, "sender");
                string title = BridgeServer.GetStr(msg, "title");
                string text = BridgeServer.GetStr(msg, "text");
                string notifKey = BridgeServer.GetStr(msg, "notif_key");
                bool canReply = BridgeServer.GetBool(msg, "can_reply", false);

                // Fallback PC-side OTP detection in case raw sms/notification contains an OTP
                OtpResult parsedOtp = KoreanOtpParser.Parse(
                    (string.IsNullOrEmpty(title) ? "" : (title + " ")) + text,
                    string.IsNullOrEmpty(appName) ? pkg : appName,
                    string.IsNullOrEmpty(sender) ? title : sender);
                if (parsedOtp != null)
                {
                    Dictionary<string, object> otpMsg = new Dictionary<string, object>();
                    otpMsg["type"] = "otp";
                    otpMsg["id"] = Guid.NewGuid().ToString("N");
                    otpMsg["code"] = parsedOtp.code;
                    otpMsg["source_app"] = parsedOtp.source_app;
                    otpMsg["sender"] = parsedOtp.sender;
                    otpMsg["preview_text"] = parsedOtp.preview_text;
                    otpMsg["expires_in_sec"] = parsedOtp.expires_in_sec;
                    otpMsg["notif_key"] = notifKey;
                    HandlePhoneMessage(otpMsg);
                    return;
                }

                if (_store.Data.dnd_mode) return;
                if (IsPackageBlocked(pkg, appName)) return;

                if (!_headless)
                {
                    bool isMessenger = type == "sms" || canReply;
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = isMessenger ? PopupKind.Sms : PopupKind.App,
                        NotifKey = notifKey,
                        Subtitle = string.IsNullOrEmpty(appName) ? "알림" : appName,
                        Title = string.IsNullOrEmpty(sender) ? title : sender,
                        Body = text,
                        CanReply = false,
                        AutoCloseMs = isMessenger ? 8000 : 4000
                    });
                }
            }
            else if (type == "dismiss_sync")
            {
                string notifKey = BridgeServer.GetStr(msg, "notif_key");
                _popups.DismissByNotifKey(notifKey);
            }
            else if (type == "clipboard_sync")
            {
                if (!_store.Data.clipboard_sync_enabled) return;
                string kind = BridgeServer.GetStr(msg, "kind");
                string text = BridgeServer.GetStr(msg, "text");
                string imgB64 = BridgeServer.GetStr(msg, "image_b64");
                _clipboard.ApplyIncomingClipboard(kind, text, imgB64);
                if (!_headless)
                {
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.App,
                        Subtitle = "클립보드 동기화",
                        Title = kind == "image" ? "폰 이미지 복사됨" : "폰 텍스트 복사됨",
                        Body = kind == "image" ? "Ctrl+V로 바로 붙여넣을 수 있습니다." : (text.Length > 60 ? text.Substring(0, 57) + "..." : text),
                        AutoCloseMs = 3000
                    });
                }
            }
            else if (type == "handoff_url")
            {
                string url = BridgeServer.GetStr(msg, "url");
                if (!string.IsNullOrEmpty(url) && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                    }
                    catch { }
                }
            }
            else if (type == "share_file")
            {
                SaveSharedFile(msg);
            }
        }

        private static void OpenFileWithDefaultApp(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
            try
            {
                Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
            }
            catch { }
        }

        private static bool IsImageFile(string filename, string mime)
        {
            if (!string.IsNullOrEmpty(mime) && mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return true;
            string ext = (Path.GetExtension(filename) ?? "").ToLowerInvariant();
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".webp" || ext == ".bmp" || ext == ".gif" || ext == ".heic";
        }

        private static string EnsureUniquePath(string dir, string filename)
        {
            string full = Path.Combine(dir, filename);
            if (!File.Exists(full)) return full;
            string stem = Path.GetFileNameWithoutExtension(filename);
            string ext = Path.GetExtension(filename);
            for (int n = 1; n <= 999; n++)
            {
                string cand = Path.Combine(dir, stem + "_" + n + ext);
                if (!File.Exists(cand)) return cand;
            }
            return Path.Combine(dir, stem + "_" + DateTime.Now.ToString("HHmmssfff") + ext);
        }

        private void SaveSharedFile(Dictionary<string, object> msg)
        {
            try
            {
                string filename = BridgeServer.GetStr(msg, "filename");
                string mime = BridgeServer.GetStr(msg, "mime");
                string dataB64 = BridgeServer.GetStr(msg, "data_b64");
                if (string.IsNullOrEmpty(dataB64)) return;
                byte[] bytes = Convert.FromBase64String(dataB64);
                if (bytes.Length == 0 || bytes.Length > 20 * 1024 * 1024) return;

                string dir = _store.Data.inbox_dir;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string safeName = Path.GetFileName(string.IsNullOrEmpty(filename)
                    ? ("share_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png")
                    : filename);
                foreach (char bad in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(bad, '_');
                string outPath = EnsureUniquePath(dir, safeName);
                File.WriteAllBytes(outPath, bytes);

                bool isImg = IsImageFile(safeName, mime);
                bool copiedToClip = false;
                if (isImg && _store.Data.auto_copy_shared_image)
                {
                    copiedToClip = _clipboard.ApplyIncomingImageBytes(bytes);
                }

                if (isImg && _store.Data.auto_open_shared_image && !_headless)
                {
                    OpenFileWithDefaultApp(outPath);
                }

                SafeLog.Info("Saved shared file (" + bytes.Length + " bytes) to " + dir);

                if (!_headless)
                {
                    string sizeStr = bytes.Length >= 1024 * 1024
                        ? string.Format("{0:F1} MB", bytes.Length / (1024.0 * 1024.0))
                        : string.Format("{0} KB", Math.Max(1, bytes.Length / 1024));
                    string savedName = Path.GetFileName(outPath);
                    string desc = dir + (copiedToClip ? "  ·  클립보드 복사됨(Ctrl+V)" : "");
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.File,
                        Subtitle = isImg ? ("폰 사진 수신 · " + sizeStr) : ("폰 파일 수신 · " + sizeStr),
                        Title = savedName,
                        Body = desc,
                        FilePath = outPath,
                        IsImage = isImg,
                        AutoCloseMs = 12000
                    });
                }
            }
            catch (Exception ex)
            {
                SafeLog.Warn("share_file failed: " + ex.Message);
            }
        }

        private void SendHandoffUrlToPhone(string url, string title)
        {
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["type"] = "handoff_url";
            msg["url"] = url;
            msg["title"] = title ?? "";
            bool sent = _server.SendToPhone(msg);
            if (!_headless)
            {
                _popups.ShowPopup(new PopupPayload
                {
                    Kind = PopupKind.App,
                    Subtitle = "URL 핸드오프",
                    Title = sent ? "폰으로 링크 전송됨" : "폰 미연결",
                    Body = sent ? url : "연결된 스마트폰이 없습니다.",
                    AutoCloseMs = 3500
                });
            }
        }

        private void HandoffClipboardUrl()
        {
            string url = _clipboard.GetCurrentClipboardUrl();
            if (string.IsNullOrEmpty(url))
            {
                if (!_headless)
                {
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.App,
                        Subtitle = "URL 핸드오프",
                        Title = "클립보드에 링크 없음",
                        Body = "http:// 또는 https:// 주소를 먼저 복사하세요.",
                        AutoCloseMs = 3000
                    });
                }
                return;
            }
            SendHandoffUrlToPhone(url, "");
        }

        private static string GuessImageMime(string filename)
        {
            string ext = (Path.GetExtension(filename) ?? "").ToLowerInvariant();
            if (ext == ".png") return "image/png";
            if (ext == ".webp") return "image/webp";
            if (ext == ".gif") return "image/gif";
            if (ext == ".bmp") return "image/bmp";
            if (ext == ".heic") return "image/heic";
            return "image/jpeg";
        }

        private bool SendImageBytesToPhone(string filename, string mime, byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 20 * 1024 * 1024) return false;
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["type"] = "share_file";
            msg["filename"] = filename;
            msg["mime"] = mime;
            msg["data_b64"] = Convert.ToBase64String(bytes);
            msg["sha256"] = CryptoUtil.Sha256Hex(bytes);
            return _server.SendToPhone(msg);
        }

        private void SendImageFilesToPhoneAsync(string[] filePaths)
        {
            if (filePaths == null || filePaths.Length == 0) return;
            if (!_server.IsPhoneConnected)
            {
                if (!_headless)
                {
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.App,
                        Subtitle = "이미지 전송",
                        Title = "폰 미연결",
                        Body = "연결된 스마트폰이 없습니다.",
                        AutoCloseMs = 3000
                    });
                }
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                int okCount = 0;
                int skippedLarge = 0;
                string lastName = "";
                for (int i = 0; i < filePaths.Length; i++)
                {
                    string path = filePaths[i];
                    try
                    {
                        FileInfo fi = new FileInfo(path);
                        if (!fi.Exists) continue;
                        if (fi.Length == 0 || fi.Length > 20 * 1024 * 1024)
                        {
                            skippedLarge++;
                            continue;
                        }
                        byte[] bytes = File.ReadAllBytes(path);
                        string name = fi.Name;
                        string mime = GuessImageMime(name);
                        if (SendImageBytesToPhone(name, mime, bytes))
                        {
                            okCount++;
                            lastName = name;
                        }
                    }
                    catch { }
                }

                UiRun(delegate
                {
                    if (_headless) return;
                    string title = okCount > 0
                        ? (okCount == 1 ? "폰 갤러리로 전송됨" : string.Format("사진 {0}장 폰 갤러리로 전송됨", okCount))
                        : "이미지 전송 실패";
                    string body = okCount > 0
                        ? (okCount == 1 ? lastName : (lastName + " 외 " + (okCount - 1) + "장"))
                        : (skippedLarge > 0 ? "20MB를 초과하는 이미지는 전송할 수 없습니다." : "전송 중 오류가 발생했습니다.");
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.App,
                        Subtitle = "PC → 폰 이미지",
                        Title = title,
                        Body = body,
                        AutoCloseMs = 3500
                    });
                });
            });
        }

        private void PickAndSendImagesToPhone()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "폰 갤러리로 보낼 이미지 선택 (최대 20MB)";
                dlg.Filter = "이미지 파일|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp;*.heic|모든 파일|*.*";
                dlg.Multiselect = true;
                if (Directory.Exists(_store.Data.inbox_dir)) dlg.InitialDirectory = _store.Data.inbox_dir;
                else
                {
                    string picDir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                    if (Directory.Exists(picDir)) dlg.InitialDirectory = picDir;
                }
                if (dlg.ShowDialog() == DialogResult.OK && dlg.FileNames.Length > 0)
                {
                    SendImageFilesToPhoneAsync(dlg.FileNames);
                }
            }
        }

        private void SendCurrentClipboardToPhone()
        {
            // 1) Explorer copied image file(s) (Ctrl+C on photo file)
            List<string> droppedImages = _clipboard.GetCurrentClipboardImageFiles();
            if (droppedImages.Count > 0)
            {
                SendImageFilesToPhoneAsync(droppedImages.ToArray());
                return;
            }

            // 2) Screenshot / copied bitmap image (Win+Shift+S etc.)
            byte[] pngBytes = _clipboard.GetCurrentClipboardImagePng();
            if (pngBytes != null && pngBytes.Length > 0)
            {
                string fname = "pc_clip_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                bool sentImg = SendImageBytesToPhone(fname, "image/png", pngBytes);
                if (!_headless)
                {
                    string sizeKb = string.Format("{0} KB", Math.Max(1, pngBytes.Length / 1024));
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.App,
                        Subtitle = "클립보드 이미지 전송",
                        Title = sentImg ? "폰 갤러리로 전송됨" : "폰 미연결",
                        Body = sentImg ? (fname + " (" + sizeKb + ")") : "연결된 스마트폰이 없습니다.",
                        AutoCloseMs = 3500
                    });
                }
                return;
            }

            // 3) Text clipboard
            string text = _clipboard.GetCurrentClipboardText();
            if (string.IsNullOrEmpty(text))
            {
                if (!_headless)
                {
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.App,
                        Subtitle = "클립보드 전송",
                        Title = "전송할 내용 없음",
                        Body = "텍스트나 이미지를 먼저 복사(Ctrl+C / Win+Shift+S)하세요.",
                        AutoCloseMs = 3000
                    });
                }
                return;
            }

            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["type"] = "clipboard_sync";
            msg["kind"] = "text";
            msg["text"] = text;
            msg["sha256"] = CryptoUtil.Sha256Hex(text);
            bool sent = _server.SendToPhone(msg);

            if (!_headless)
            {
                string preview = text.Replace("\r\n", " ").Replace("\n", " ").Trim();
                if (preview.Length > 50) preview = preview.Substring(0, 47) + "...";
                _popups.ShowPopup(new PopupPayload
                {
                    Kind = PopupKind.App,
                    Subtitle = "클립보드 전송",
                    Title = sent ? "폰 클립보드로 전송됨" : "폰 미연결",
                    Body = sent ? preview : "연결된 스마트폰이 없습니다.",
                    AutoCloseMs = 3000
                });
            }
        }

        private ContextMenuStrip BuildMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            _miStatus = new ToolStripMenuItem("⚪ 폰 연결 대기 중");
            _miStatus.Enabled = false;
            menu.Items.Add(_miStatus);
            menu.Items.Add(new ToolStripSeparator());

            menu.Items.Add("📤 현재 PC 클립보드(텍스트·캡처) 폰으로 보내기 (Ctrl+Alt+C)", null, delegate { SendCurrentClipboardToPhone(); });
            menu.Items.Add("🖼️ 이미지 파일 폰 갤러리로 보내기...", null, delegate { PickAndSendImagesToPhone(); });
            menu.Items.Add("🔗 클립보드 URL 폰으로 열기 (Ctrl+Alt+H)", null, delegate { HandoffClipboardUrl(); });
            menu.Items.Add(new ToolStripSeparator());

            menu.Items.Add("📱 QR로 폰 연결", null, delegate { OpenQrDialog(); });
            menu.Items.Add("📋 브라우저 확장 토큰 복사 (1회 붙여넣기)", null, delegate
            {
                string bundle = _store.Data.ext_token + ":" + _store.Data.ext_secret;
                _clipboard.SetClipboardTextSuppressed(bundle);
                _popups.ShowPopup(new PopupPayload
                {
                    Kind = PopupKind.App,
                    Subtitle = "브라우저 확장",
                    Title = "확장 토큰 복사됨",
                    Body = "웨일/크롬 PhoneB 확장 팝업에 바로 붙여넣으세요.",
                    AutoCloseMs = 4000
                });
            });
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem monMenu = new ToolStripMenuItem("🖥️ 팝업 모니터 선택");
            _miMonSecondary = new ToolStripMenuItem("보조모니터 고정 (기본)", null, delegate { SetMonitorPolicy("secondary"); });
            _miMonPrimary = new ToolStripMenuItem("주모니터", null, delegate { SetMonitorPolicy("primary"); });
            _miMonSmart = new ToolStripMenuItem("OTP만 활성 모니터, 나머지 보조모니터", null, delegate { SetMonitorPolicy("smart"); });
            monMenu.DropDownItems.AddRange(new ToolStripItem[] { _miMonSecondary, _miMonPrimary, _miMonSmart });
            menu.Items.Add(monMenu);

            ToolStripMenuItem otpMenu = new ToolStripMenuItem("🔐 OTP 자동복사·자동입력 설정");
            _miOtpCopy = new ToolStripMenuItem("수신 시 클립보드 자동복사 + 20초 복원", null, delegate
            {
                _store.Data.otp_auto_copy = !_store.Data.otp_auto_copy;
                _store.Save();
                RefreshMenuChecks();
            });
            _miOtpModePopup = new ToolStripMenuItem("모드: 원클릭 팝업 + 브라우저 확장 (기본)", null, delegate
            {
                _store.Data.otp_auto_type_mode = "popup_and_ext";
                _store.Save();
                RefreshMenuChecks();
            });
            _miOtpModeCountdown = new ToolStripMenuItem("모드: 3초 카운트다운 후 커서 자동 타이핑", null, delegate
            {
                _store.Data.otp_auto_type_mode = "countdown_3s";
                _store.Save();
                RefreshMenuChecks();
            });
            _miOtpAutoEnter = new ToolStripMenuItem("자동 입력 후 Enter 자동 누르기", null, delegate
            {
                _store.Data.otp_auto_enter = !_store.Data.otp_auto_enter;
                _store.Save();
                RefreshMenuChecks();
            });
            otpMenu.DropDownItems.AddRange(new ToolStripItem[] { _miOtpCopy, new ToolStripSeparator(), _miOtpModePopup, _miOtpModeCountdown, new ToolStripSeparator(), _miOtpAutoEnter });
            menu.Items.Add(otpMenu);

            ToolStripMenuItem clipMenu = new ToolStripMenuItem("📋 클립보드 동기화 설정");
            _miClipboard = new ToolStripMenuItem("📥 폰 → PC 클립보드 수신 (기본 ON)", null, delegate
            {
                _store.Data.clipboard_sync_enabled = !_store.Data.clipboard_sync_enabled;
                _store.Save();
                RefreshMenuChecks();
            });
            _miPcToPhoneAuto = new ToolStripMenuItem("📤 PC → 폰 복사 시 자동 전송 (기본 OFF)", null, delegate
            {
                _store.Data.pc_to_phone_clipboard_auto = !_store.Data.pc_to_phone_clipboard_auto;
                _store.Save();
                RefreshMenuChecks();
            });
            clipMenu.DropDownItems.AddRange(new ToolStripItem[] { _miClipboard, _miPcToPhoneAuto });
            menu.Items.Add(clipMenu);

            ToolStripMenuItem photoMenu = new ToolStripMenuItem("🖼️ 폰 사진 수신 설정");
            _miAutoCopyImg = new ToolStripMenuItem("사진 수신 시 PC 클립보드 자동 복사 (Ctrl+V)", null, delegate
            {
                _store.Data.auto_copy_shared_image = !_store.Data.auto_copy_shared_image;
                _store.Save();
                RefreshMenuChecks();
            });
            _miAutoOpenImg = new ToolStripMenuItem("사진 수신 시 PC 사진 뷰어로 즉시 자동 열기", null, delegate
            {
                _store.Data.auto_open_shared_image = !_store.Data.auto_open_shared_image;
                _store.Save();
                RefreshMenuChecks();
            });
            photoMenu.DropDownItems.AddRange(new ToolStripItem[] { _miAutoCopyImg, _miAutoOpenImg });
            menu.Items.Add(photoMenu);

            _miDnd = new ToolStripMenuItem("🔕 방해금지 (전화·OTP만 허용)", null, delegate
            {
                _store.Data.dnd_mode = !_store.Data.dnd_mode;
                _store.Save();
                RefreshMenuChecks();
            });
            menu.Items.Add(_miDnd);

            _miBlockKakao = new ToolStripMenuItem("🚫 카카오톡 일반 알림 숨기기 (OTP는 유지)", null, delegate
            {
                if (_store.Data.blocked_packages.Contains("com.kakao.talk"))
                    _store.Data.blocked_packages.Remove("com.kakao.talk");
                else
                    _store.Data.blocked_packages.Add("com.kakao.talk");
                _store.Save();
                RefreshMenuChecks();
            });
            menu.Items.Add(_miBlockKakao);

            menu.Items.Add("🔊 내 폰 찾기 (5초 벨소리 울리기)", null, delegate
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["type"] = "ring_phone";
                msg["duration_sec"] = 5;
                bool sent = _server.SendToPhone(msg);
                if (!sent)
                {
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.App,
                        Subtitle = "내 폰 찾기",
                        Title = "폰 미연결",
                        Body = "연결된 폰이 없습니다.",
                        AutoCloseMs = 3000
                    });
                }
            });

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem testMenu = new ToolStripMenuItem("🧪 테스트 팝업");
            testMenu.DropDownItems.Add("🔐 OTP 팝업 테스트", null, delegate
            {
                Dictionary<string, object> m = new Dictionary<string, object>();
                m["type"] = "otp";
                m["code"] = "482910";
                m["source_app"] = "SMS";
                m["sender"] = "네이버";
                m["preview_text"] = "[Web발신] [네이버] 인증번호 [482910]을 입력해주세요. (3분 이내)";
                m["expires_in_sec"] = 180;
                HandlePhoneMessage(m);
            });
            testMenu.DropDownItems.Add("📞 수신 전화 테스트", null, delegate
            {
                _popups.ShowPopup(new PopupPayload
                {
                    Kind = PopupKind.Call,
                    Title = "홍길동",
                    PhoneNumber = "010-1234-5678",
                    CallState = "ringing",
                    AutoCloseMs = 15000
                });
            });
            testMenu.DropDownItems.Add("💬 문자 알림 테스트", null, delegate
            {
                _popups.ShowPopup(new PopupPayload
                {
                    Kind = PopupKind.Sms,
                    NotifKey = "test-sms-1",
                    Subtitle = "메시지",
                    Title = "홍길동",
                    Body = "지금 자리 있어? 끝나고 잠깐 연락줘!",
                    CanReply = false,
                    AutoCloseMs = 8000
                });
            });
            testMenu.DropDownItems.Add("🔔 일반 앱 토스트 테스트", null, delegate
            {
                _popups.ShowPopup(new PopupPayload
                {
                    Kind = PopupKind.App,
                    NotifKey = "test-app-1",
                    Subtitle = "쿠팡",
                    Title = "배송 완료",
                    Body = "주문하신 상품이 문 앞에 배송되었습니다.",
                    AutoCloseMs = 4000
                });
            });
            menu.Items.Add(testMenu);

            ToolStripMenuItem secMenu = new ToolStripMenuItem("🛡️ 보안 제어");
            _miRemoteEnabled = new ToolStripMenuItem("원격 폰 접속 허용", null, delegate
            {
                _store.Data.remote_enabled = !_store.Data.remote_enabled;
                _store.Save();
                if (!_store.Data.remote_enabled) _server.DisconnectPhone("remote_disabled");
                RefreshMenuChecks();
                UpdateTrayStatus(_server.ConnectedDeviceName, _server.PhoneBatteryPct, _server.PhoneCharging);
            });
            secMenu.DropDownItems.Add(_miRemoteEnabled);
            secMenu.DropDownItems.Add("🔄 비밀 URL·토큰 전체 재발급 (기존 폰 해제)", null, delegate
            {
                _store.RegenerateCredentials();
                _server.DisconnectPhone("credentials_rotated");
                _popups.ShowPopup(new PopupPayload
                {
                    Kind = PopupKind.App,
                    Subtitle = "보안 제어",
                    Title = "토큰/슬러그 재발급 완료",
                    Body = "기존 폰 세션이 해제되었습니다. QR로 다시 연결하세요.",
                    AutoCloseMs = 5000
                });
            });
            menu.Items.Add(secMenu);

            menu.Items.Add("⚙ 설정 파일 열기", null, delegate
            {
                try { Process.Start("notepad.exe", _store.ConfigPath); } catch { }
            });
            menu.Items.Add("📁 수신함 폴더 열기", null, delegate
            {
                try
                {
                    if (!Directory.Exists(_store.Data.inbox_dir)) Directory.CreateDirectory(_store.Data.inbox_dir);
                    Process.Start("explorer.exe", _store.Data.inbox_dir);
                }
                catch { }
            });
            menu.Items.Add("🔄 업데이트 확인 (v" + AppMeta.Version + ")", null, delegate { CheckForUpdates(false); });
            menu.Items.Add("🌐 공식 홈페이지 / 설치 가이드", null, delegate
            {
                try { Process.Start(new ProcessStartInfo(AppMeta.WebsiteUrl) { UseShellExecute = true }); } catch { }
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("종료", null, delegate { ExitThread(); });

            return menu;
        }

        private void SetMonitorPolicy(string policy)
        {
            _store.Data.monitor_policy = policy;
            _store.Save();
            RefreshMenuChecks();
        }

        private void RefreshMenuChecks()
        {
            if (_headless) return;
            _miMonSecondary.Checked = _store.Data.monitor_policy == "secondary";
            _miMonPrimary.Checked = _store.Data.monitor_policy == "primary";
            _miMonSmart.Checked = _store.Data.monitor_policy == "smart";
            _miOtpCopy.Checked = _store.Data.otp_auto_copy;
            _miOtpModePopup.Checked = _store.Data.otp_auto_type_mode != "countdown_3s";
            _miOtpModeCountdown.Checked = _store.Data.otp_auto_type_mode == "countdown_3s";
            _miOtpAutoEnter.Checked = _store.Data.otp_auto_enter;
            _miClipboard.Checked = _store.Data.clipboard_sync_enabled;
            _miPcToPhoneAuto.Checked = _store.Data.pc_to_phone_clipboard_auto;
            _miAutoCopyImg.Checked = _store.Data.auto_copy_shared_image;
            _miAutoOpenImg.Checked = _store.Data.auto_open_shared_image;
            _miBlockKakao.Checked = _store.Data.blocked_packages.Contains("com.kakao.talk");
            _miDnd.Checked = _store.Data.dnd_mode;
            _miRemoteEnabled.Checked = _store.Data.remote_enabled;
        }

        private bool IsPackageBlocked(string pkg, string appName)
        {
            List<string> list = _store.Data.blocked_packages;
            if (list == null || list.Count == 0) return false;
            if (!string.IsNullOrEmpty(pkg) && list.Contains(pkg)) return true;
            if (list.Contains("com.kakao.talk") && !string.IsNullOrEmpty(appName)
                && (appName.IndexOf("카카오톡", StringComparison.OrdinalIgnoreCase) >= 0
                    || appName.IndexOf("KakaoTalk", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return true;
            }
            return false;
        }

        private void UpdateTrayStatus(string devName, int bat, bool chg)
        {
            if (_headless || _trayIcon == null) return;
            if (!_store.Data.remote_enabled)
            {
                _miStatus.Text = "⛔ 원격 접속 차단됨";
                _trayIcon.Text = "PhoneB — 원격 차단됨";
                ReplaceTrayIcon(Color.FromArgb(244, 63, 94));
            }
            else if (_server.IsPhoneConnected)
            {
                string name = string.IsNullOrEmpty(devName) ? "Android" : devName;
                string batStr = bat >= 0 ? string.Format(" · {0}%{1}", bat, chg ? "⚡" : "") : "";
                string label = "🟢 " + name + batStr;
                _miStatus.Text = label;
                string tip = "PhoneB " + label;
                _trayIcon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
                ReplaceTrayIcon(Color.FromArgb(16, 185, 129));
            }
            else
            {
                _miStatus.Text = "⚪ 폰 연결 대기 중";
                _trayIcon.Text = "PhoneB — 폰 연결 대기 중";
                ReplaceTrayIcon(Color.FromArgb(148, 163, 184));
            }
        }

        private void OpenQrDialog()
        {
            if (_activeQrForm != null && !_activeQrForm.IsDisposed)
            {
                _activeQrForm.BringToFront();
                return;
            }
            _activeQrForm = new QrPairForm(_server);
            _activeQrForm.Show();
        }

        private void UiRun(Action action)
        {
            if (_uiInvoker.IsDisposed) return;
            try
            {
                if (_uiInvoker.InvokeRequired) _uiInvoker.BeginInvoke(action);
                else action();
            }
            catch { }
        }

        private void ReplaceTrayIcon(Color dotColor)
        {
            Icon old = _trayIcon.Icon;
            _trayIcon.Icon = CreateTrayIcon(dotColor);
            if (old != null) old.Dispose();
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        private static Icon CreateTrayIcon(Color dotColor)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(15, 23, 42)))
                using (Pen border = new Pen(Color.FromArgb(56, 189, 248), 2.5f))
                using (SolidBrush dot = new SolidBrush(dotColor))
                {
                    g.FillRectangle(bg, 6, 3, 20, 26);
                    g.DrawRectangle(border, 6, 3, 20, 26);
                    g.FillEllipse(dot, 12, 11, 8, 8);
                }
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    return (Icon)Icon.FromHandle(hIcon).Clone();
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        protected override void ExitThreadCore()
        {
            try { if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); } } catch { }
            try { _popups.Dispose(); } catch { }
            try { _clipboard.Dispose(); } catch { }
            try { _server.Dispose(); } catch { }
            base.ExitThreadCore();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            InputHelper.EnablePerMonitorDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool replace = false;
            bool headless = false;
            bool enableTestApi = false;
            string customConfig = null;
            int customPort = 0;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--replace") replace = true;
                else if (a == "--headless") headless = true;
                else if (a == "--enable-test-api") enableTestApi = true;
                else if (a == "--config" && i + 1 < args.Length) customConfig = args[++i];
                else if (a == "--port" && i + 1 < args.Length) int.TryParse(args[++i], out customPort);
                else if (a == "--test-otp") return RunOtpCliTest();
                else if (a == "--test-monitor") return RunMonitorCliTest();
            }

            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string rootDir = Path.GetFullPath(Path.Combine(exeDir, ".."));
            string defaultCfgPath = File.Exists(Path.Combine(exeDir, "config.json"))
                ? Path.Combine(exeDir, "config.json")
                : Path.Combine(exeDir, "config.json");
            string configPath = string.IsNullOrEmpty(customConfig) ? defaultCfgPath : customConfig;

            SafeLog.Init(Path.GetDirectoryName(configPath));

            string mutexName = string.IsNullOrEmpty(customConfig)
                ? "Global\\PhoneB_App_SingleInstance"
                : ("Local\\PhoneB_Test_" + CryptoUtil.Sha256Hex(configPath).Substring(0, 12));

            bool createdNew;
            using (Mutex mtx = new Mutex(true, mutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (replace && string.IsNullOrEmpty(customConfig))
                    {
                        KillOtherInstances();
                        Thread.Sleep(400);
                    }
                    else
                    {
                        return 0;
                    }
                }

                ConfigStore store = new ConfigStore(configPath);
                if (customPort > 0 && customPort <= 65535)
                {
                    store.Data.port = customPort;
                }

                SafeLog.Info("PhoneB starting on port " + store.Data.port + (headless ? " (headless)" : ""));
                using (TrayHost host = new TrayHost(store, headless, enableTestApi))
                {
                    Application.Run(host);
                }
            }
            return 0;
        }

        private static void KillOtherInstances()
        {
            int myPid = Process.GetCurrentProcess().Id;
            Process[] procs = Process.GetProcessesByName("PhoneB");
            for (int i = 0; i < procs.Length; i++)
            {
                if (procs[i].Id != myPid)
                {
                    try { procs[i].Kill(); } catch { }
                }
            }
        }

        private static int RunOtpCliTest()
        {
            string input;
            using (StreamReader sr = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8))
            {
                input = sr.ReadToEnd();
            }
            JavaScriptSerializer ser = ConfigStore.CreateSerializer();
            List<Dictionary<string, object>> items = ser.Deserialize<List<Dictionary<string, object>>>(input);
            List<object> outputs = new List<object>();
            for (int i = 0; i < items.Count; i++)
            {
                string txt = BridgeServer.GetStr(items[i], "text");
                string app = BridgeServer.GetStr(items[i], "source_app");
                string sender = BridgeServer.GetStr(items[i], "sender");
                outputs.Add(KoreanOtpParser.Parse(txt, app, sender));
            }
            using (StreamWriter sw = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)))
            {
                sw.Write(ser.Serialize(outputs));
                sw.Flush();
            }
            return 0;
        }

        private static int RunMonitorCliTest()
        {
            ScreenRectInfo primary = new ScreenRectInfo
            {
                DeviceName = @"\\.\DISPLAY1",
                Primary = true,
                Bounds = new Rectangle(0, 0, 2560, 1440),
                WorkingArea = new Rectangle(0, 0, 2560, 1392)
            };
            ScreenRectInfo secondaryTop = new ScreenRectInfo
            {
                DeviceName = @"\\.\DISPLAY2",
                Primary = false,
                Bounds = new Rectangle(387, -1080, 1920, 1080),
                WorkingArea = new Rectangle(387, -1080, 1920, 1032)
            };
            ScreenRectInfo[] dual = new ScreenRectInfo[] { primary, secondaryTop };
            ScreenRectInfo[] single = new ScreenRectInfo[] { primary };

            ScreenRectInfo r1 = MonitorRouter.SelectTargetMonitor(dual, "secondary", primary, true);
            Point p1 = MonitorRouter.ComputePopupLocation(r1.WorkingArea, 352, 148, 0);

            ScreenRectInfo r2 = MonitorRouter.SelectTargetMonitor(single, "secondary", primary, true);
            Point p2 = MonitorRouter.ComputePopupLocation(r2.WorkingArea, 352, 148, 0);

            ScreenRectInfo r3 = MonitorRouter.SelectTargetMonitor(dual, "primary", secondaryTop, false);
            ScreenRectInfo r4 = MonitorRouter.SelectTargetMonitor(dual, "smart", primary, true);
            ScreenRectInfo r5 = MonitorRouter.SelectTargetMonitor(dual, "smart", primary, false);

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["dual_secondary_device"] = r1.DeviceName;
            res["dual_secondary_x"] = p1.X;
            res["dual_secondary_y"] = p1.Y;
            res["single_fallback_device"] = r2.DeviceName;
            res["single_fallback_x"] = p2.X;
            res["single_fallback_y"] = p2.Y;
            res["primary_policy_device"] = r3.DeviceName;
            res["smart_otp_device"] = r4.DeviceName;
            res["smart_non_otp_device"] = r5.DeviceName;
            using (StreamWriter sw = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)))
            {
                sw.Write(ConfigStore.CreateSerializer().Serialize(res));
                sw.Flush();
            }
            return 0;
        }
    }
}
