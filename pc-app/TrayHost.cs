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
using Microsoft.Win32;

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

        public QrPairForm(BridgeServer server, PopupTheme theme)
        {
            _server = server;
            PopupTheme th = theme ?? PopupTheme.Resolve("fluent_dark");
            ScreenRectInfo primary = MonitorRouter.SelectTargetMonitor(MonitorRouter.GetCurrentScreens(), "primary", null, false);
            float sc = MonitorRouter.GetMonitorDpiScale(primary);
            Func<int, int> S = delegate(int px) { return (int)Math.Round(px * sc); };
            Func<string, float, FontStyle, Font> F = delegate(string fam, float pt, FontStyle st)
            {
                return new Font(fam, pt * (96f / 72f) * sc, st, GraphicsUnit.Pixel);
            };

            Text = "PhoneB — QR로 스마트폰 연결";
            ClientSize = new Size(S(406), S(522));
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = th.SurfaceBg;
            ForeColor = th.TextPrimary;
            HandleCreated += delegate { DwmNative.ApplyWin11TitleBarTheme(Handle, th.IsLight); };

            Label title = new Label();
            title.Text = "PhoneB QR 페어링";
            title.SetBounds(S(20), S(14), S(366), S(26));
            title.Font = F("Malgun Gothic", 12f, FontStyle.Bold);
            title.ForeColor = th.SmsAccent;
            Controls.Add(title);

            Label desc = new Label();
            desc.Text = "폰의 PhoneB 앱에서 [QR 스캔 연결]을 눌러 스캔하세요.\n같은 집 Wi-Fi 또는 Tailscale Funnel TLS로 자동 연결됩니다.";
            desc.SetBounds(S(20), S(42), S(366), S(36));
            desc.Font = F("Malgun Gothic", 8.5f, FontStyle.Regular);
            desc.ForeColor = th.TextSecondary;
            Controls.Add(desc);

            _qrBox = new PictureBox();
            _qrBox.SetBounds(S(67), S(84), S(272), S(272));
            _qrBox.SizeMode = PictureBoxSizeMode.Zoom;
            _qrBox.BackColor = Color.White;
            Controls.Add(_qrBox);

            _countdownLbl = new Label();
            _countdownLbl.SetBounds(S(20), S(364), S(366), S(22));
            _countdownLbl.TextAlign = ContentAlignment.MiddleCenter;
            _countdownLbl.Font = F("Malgun Gothic", 9.5f, FontStyle.Bold);
            _countdownLbl.ForeColor = th.OtpAccent;
            Controls.Add(_countdownLbl);

            _urlLbl = new Label();
            _urlLbl.SetBounds(S(20), S(390), S(366), S(32));
            _urlLbl.Font = F("Consolas", 8f, FontStyle.Regular);
            _urlLbl.ForeColor = th.TextSecondary;
            Controls.Add(_urlLbl);

            _manualBox = new TextBox();
            _manualBox.SetBounds(S(20), S(426), S(366), S(24));
            _manualBox.ReadOnly = true;
            _manualBox.BackColor = th.SecondaryBtn;
            _manualBox.ForeColor = th.TextPrimary;
            _manualBox.BorderStyle = BorderStyle.FixedSingle;
            _manualBox.Font = F("Consolas", 8.5f, FontStyle.Regular);
            Controls.Add(_manualBox);

            Button copyBtn = new Button();
            copyBtn.Text = "수동 연결 정보 복사";
            copyBtn.SetBounds(S(20), S(464), S(176), S(36));
            copyBtn.FlatStyle = FlatStyle.Flat;
            copyBtn.FlatAppearance.BorderSize = 1;
            copyBtn.FlatAppearance.BorderColor = th.SecondaryBorder;
            copyBtn.BackColor = th.SecondaryBtn;
            copyBtn.ForeColor = th.TextPrimary;
            copyBtn.Font = F("Malgun Gothic", 9f, FontStyle.Bold);
            copyBtn.Click += delegate
            {
                if (!string.IsNullOrEmpty(_manualBox.Text))
                {
                    try { Clipboard.SetText(_manualBox.Text); copyBtn.Text = "복사됨 ✓"; } catch { }
                }
            };
            Controls.Add(copyBtn);

            Button refreshBtn = new Button();
            refreshBtn.Text = "QR 재발급";
            refreshBtn.SetBounds(S(210), S(464), S(176), S(36));
            refreshBtn.FlatStyle = FlatStyle.Flat;
            refreshBtn.FlatAppearance.BorderSize = 0;
            refreshBtn.BackColor = th.UpdateBtnBg;
            refreshBtn.ForeColor = th.UpdateBtnFg;
            refreshBtn.Font = F("Malgun Gothic", 9f, FontStyle.Bold);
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
                    _countdownLbl.Text = "만료됨 — [QR 재발급]을 눌러주세요";
                    _countdownLbl.ForeColor = th.CallAccent;
                }
                else
                {
                    _countdownLbl.Text = string.Format("유효 시간: {0}초 (1회용 보안 코드)", rem);
                    _countdownLbl.ForeColor = th.OtpAccent;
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

    internal sealed class HotkeySettingsForm : Form
    {
        private readonly PopupTheme _theme;
        private readonly float _sc;
        private readonly Func<string, string, string> _onSave;
        private readonly TextBox _tbSend;
        private readonly TextBox _tbUrl;
        private readonly Label _lblStatus;
        private string _sendSpec;
        private string _urlSpec;

        private int S(int px) { return (int)Math.Round(px * _sc); }
        private Font F(string fam, float pt, FontStyle st)
        {
            return new Font(fam, pt * (96f / 72f) * _sc, st, GraphicsUnit.Pixel);
        }

        public HotkeySettingsForm(PopupTheme theme, string currentSend, string currentUrl, Func<string, string, string> onSave)
        {
            _theme = theme ?? PopupTheme.Resolve("fluent_dark");
            _onSave = onSave;
            ScreenRectInfo primary = MonitorRouter.SelectTargetMonitor(MonitorRouter.GetCurrentScreens(), "primary", null, false);
            _sc = MonitorRouter.GetMonitorDpiScale(primary);

            _sendSpec = HotkeySpec.IsDisabled(currentSend) ? "None" : HotkeySpec.FormatDisplay(currentSend);
            _urlSpec = HotkeySpec.IsDisabled(currentUrl) ? "None" : HotkeySpec.FormatDisplay(currentUrl);
            if (_sendSpec == "없음") _sendSpec = "None";
            if (_urlSpec == "없음") _urlSpec = "None";

            Text = "PhoneB — 단축키 설정";
            ClientSize = new Size(S(430), S(286));
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = _theme.SurfaceBg;
            ForeColor = _theme.TextPrimary;
            HandleCreated += delegate { DwmNative.ApplyWin11TitleBarTheme(Handle, _theme.IsLight); };

            Label title = new Label();
            title.Text = "전역 단축키 설정";
            title.SetBounds(S(20), S(16), S(390), S(24));
            title.Font = F("Malgun Gothic", 11.5f, FontStyle.Bold);
            title.ForeColor = _theme.SmsAccent;
            Controls.Add(title);

            Label sub = new Label();
            sub.Text = "입력칸을 클릭한 뒤 원하는 키 조합을 바로 누르세요. (예: Ctrl+Alt+B, F8)";
            sub.SetBounds(S(20), S(42), S(390), S(20));
            sub.Font = F("Malgun Gothic", 8.5f, FontStyle.Regular);
            sub.ForeColor = _theme.TextSecondary;
            Controls.Add(sub);

            // Row 1: Send Clipboard
            Label lbl1 = new Label();
            lbl1.Text = "PC 클립보드(텍스트·캡처) 폰으로 보내기";
            lbl1.SetBounds(S(20), S(74), S(390), S(20));
            lbl1.Font = F("Malgun Gothic", 9f, FontStyle.Bold);
            lbl1.ForeColor = _theme.TextPrimary;
            Controls.Add(lbl1);

            _tbSend = CreateCaptureBox(S(20), S(98), S(296), S(28), true);
            Controls.Add(_tbSend);

            FluentButton clr1 = new FluentButton("사용 안 함", _theme.SecondaryBtn, _theme.SecondaryHover,
                _theme.TextSecondary, _theme.SecondaryBorder, false, _sc);
            clr1.SetBounds(S(324), S(96), S(86), S(30));
            clr1.Click += delegate
            {
                _sendSpec = "None";
                RefreshBoxes();
                SetStatus("클립보드 전송 단축키를 껐습니다.", false);
            };
            Controls.Add(clr1);

            // Row 2: Handoff URL
            Label lbl2 = new Label();
            lbl2.Text = "클립보드 URL 폰 브라우저로 열기";
            lbl2.SetBounds(S(20), S(140), S(390), S(20));
            lbl2.Font = F("Malgun Gothic", 9f, FontStyle.Bold);
            lbl2.ForeColor = _theme.TextPrimary;
            Controls.Add(lbl2);

            _tbUrl = CreateCaptureBox(S(20), S(164), S(296), S(28), false);
            Controls.Add(_tbUrl);

            FluentButton clr2 = new FluentButton("사용 안 함", _theme.SecondaryBtn, _theme.SecondaryHover,
                _theme.TextSecondary, _theme.SecondaryBorder, false, _sc);
            clr2.SetBounds(S(324), S(162), S(86), S(30));
            clr2.Click += delegate
            {
                _urlSpec = "None";
                RefreshBoxes();
                SetStatus("URL 열기 단축키를 껐습니다.", false);
            };
            Controls.Add(clr2);

            _lblStatus = new Label();
            _lblStatus.SetBounds(S(20), S(204), S(390), S(22));
            _lblStatus.Font = F("Malgun Gothic", 8.5f, FontStyle.Regular);
            _lblStatus.ForeColor = _theme.TextMuted;
            _lblStatus.Text = "게임 단축키와 겹치면 '사용 안 함'으로 끄고 트레이에서만 쓸 수 있습니다.";
            Controls.Add(_lblStatus);

            FluentButton defBtn = new FluentButton("기본값 복원", _theme.SecondaryBtn, _theme.SecondaryHover,
                _theme.TextSecondary, _theme.SecondaryBorder, false, _sc);
            defBtn.SetBounds(S(20), S(236), S(112), S(32));
            defBtn.Click += delegate
            {
                _sendSpec = "Ctrl+Alt+B";
                _urlSpec = "Ctrl+Alt+H";
                RefreshBoxes();
                SetStatus("기본값(Ctrl+Alt+B / Ctrl+Alt+H)으로 복원됨 — [저장]을 누르세요.", false);
            };
            Controls.Add(defBtn);

            FluentButton cancelBtn = new FluentButton("취소", _theme.SecondaryBtn, _theme.SecondaryHover,
                _theme.TextPrimary, _theme.SecondaryBorder, false, _sc);
            cancelBtn.SetBounds(S(222), S(236), S(88), S(32));
            cancelBtn.Click += delegate { Close(); };
            Controls.Add(cancelBtn);

            FluentButton saveBtn = new FluentButton("저장", _theme.SmsBtnBg, _theme.SmsBtnHover,
                _theme.SmsBtnFg, Color.Transparent, true, _sc);
            saveBtn.SetBounds(S(318), S(236), S(92), S(32));
            saveBtn.Click += delegate { TrySave(); };
            Controls.Add(saveBtn);

            RefreshBoxes();
        }

        private TextBox CreateCaptureBox(int x, int y, int w, int h, bool isSendBox)
        {
            TextBox tb = new TextBox();
            tb.ReadOnly = true;
            tb.BackColor = _theme.SecondaryBtn;
            tb.ForeColor = _theme.TextPrimary;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.Font = F("Consolas", 10f, FontStyle.Bold);
            tb.TextAlign = HorizontalAlignment.Center;
            tb.SetBounds(x, y, w, h);
            tb.Cursor = Cursors.Hand;

            tb.Enter += delegate
            {
                SetStatus("원하는 단축키를 지금 눌러주세요... (Backspace: 사용 안 함)", false);
            };

            tb.KeyDown += delegate(object s, KeyEventArgs e)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;

                Keys key = e.KeyCode;
                if (key == Keys.Escape)
                {
                    ActiveControl = null;
                    return;
                }
                if (key == Keys.Back || key == Keys.Delete)
                {
                    if (isSendBox) _sendSpec = "None"; else _urlSpec = "None";
                    RefreshBoxes();
                    SetStatus("단축키를 해제했습니다.", false);
                    return;
                }
                if (HotkeySpec.IsModifierKey(key)) return;

                uint mods = 0;
                if (e.Control) mods |= HotkeySpec.MOD_CONTROL;
                if (e.Alt) mods |= HotkeySpec.MOD_ALT;
                if (e.Shift) mods |= HotkeySpec.MOD_SHIFT;

                if (mods == 0 && !HotkeySpec.IsStandaloneAllowedKey(key))
                {
                    SetStatus("일반 키는 Ctrl / Alt / Shift 조합이 필요합니다 (F1~F12는 단독 가능).", true);
                    return;
                }

                string formatted = HotkeySpec.Format(mods, key);
                if (isSendBox) _sendSpec = formatted; else _urlSpec = formatted;
                RefreshBoxes();
                SetStatus("입력됨: " + formatted + " — [저장]을 눌러 적용하세요.", false);
            };
            return tb;
        }

        private void RefreshBoxes()
        {
            _tbSend.Text = HotkeySpec.FormatDisplay(_sendSpec);
            _tbUrl.Text = HotkeySpec.FormatDisplay(_urlSpec);
        }

        private void SetStatus(string msg, bool isErr)
        {
            _lblStatus.Text = msg;
            _lblStatus.ForeColor = isErr ? _theme.CallAccent : _theme.OtpAccent;
        }

        private void TrySave()
        {
            string sDisp = HotkeySpec.FormatDisplay(_sendSpec);
            string uDisp = HotkeySpec.FormatDisplay(_urlSpec);
            if (sDisp != "없음" && string.Equals(sDisp, uDisp, StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("두 단축키를 서로 다르게 설정해 주세요.", true);
                return;
            }
            string err = _onSave != null ? _onSave(_sendSpec, _urlSpec) : "";
            if (!string.IsNullOrEmpty(err))
            {
                SetStatus(err, true);
                return;
            }
            Close();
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
        private HotkeySettingsForm _activeHotkeyForm = null;

        private ToolStripMenuItem _miStatus;
        private ToolStripMenuItem _miSendClipNow;
        private ToolStripMenuItem _miHandoffUrlNow;
        private ToolStripMenuItem _miMonSecondary;
        private ToolStripMenuItem _miMonPrimary;
        private ToolStripMenuItem _miMonSmart;
        private ToolStripMenuItem _miPosBR;
        private ToolStripMenuItem _miPosTR;
        private ToolStripMenuItem _miPosTL;
        private ToolStripMenuItem _miPosBL;
        private readonly Dictionary<string, ToolStripMenuItem> _miThemes = new Dictionary<string, ToolStripMenuItem>();
        private ToolStripMenuItem _miFullscreenQuiet;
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
        private ToolStripMenuItem _miAutoStart;

        private readonly Dictionary<string, long> _otpDedup = new Dictionary<string, long>();
        private readonly Dictionary<string, string> _pendingReplies = new Dictionary<string, string>();

        public TrayHost(ConfigStore store, bool headless, bool enableTestApi, bool firstRun, bool justUpdated)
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

                if (justUpdated)
                {
                    System.Windows.Forms.Timer updDoneT = new System.Windows.Forms.Timer();
                    updDoneT.Interval = 500;
                    updDoneT.Tick += delegate
                    {
                        updDoneT.Stop();
                        updDoneT.Dispose();
                        _popups.ShowPopup(new PopupPayload
                        {
                            Kind = PopupKind.App,
                            Subtitle = "PhoneB 업데이트 완료",
                            Title = "v" + AppMeta.Version + " 버전으로 자동 재실행됨",
                            Body = "최신 기능이 바로 적용되었습니다.",
                            BypassFullscreenQuiet = true,
                            AutoCloseMs = 5000
                        });
                    };
                    updDoneT.Start();
                }
                else if (firstRun)
                {
                    System.Windows.Forms.Timer welcomeT = new System.Windows.Forms.Timer();
                    welcomeT.Interval = 500;
                    welcomeT.Tick += delegate
                    {
                        welcomeT.Stop();
                        welcomeT.Dispose();
                        _popups.ShowPopup(new PopupPayload
                        {
                            Kind = PopupKind.Welcome,
                            Subtitle = "PhoneB v" + AppMeta.Version + " 시작됨",
                            Title = "우측 하단 트레이에서 실행 중입니다",
                            Body = "아래 버튼을 눌러 QR 코드로 스마트폰을 바로 연결해 보세요.",
                            BypassFullscreenQuiet = true,
                            AutoCloseMs = 15000
                        });
                    };
                    welcomeT.Start();
                }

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

            _popups.OnSendQuickReply += delegate(string notifKey, string replyText, string senderLabel)
            {
                if (string.IsNullOrEmpty(notifKey) || string.IsNullOrEmpty(replyText)) return;
                if (notifKey.StartsWith("test-", StringComparison.OrdinalIgnoreCase))
                {
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.App,
                        Subtitle = "빠른 답장 테스트",
                        Title = senderLabel + "에게 전송 시뮬레이션 완료",
                        Body = replyText,
                        BypassFullscreenQuiet = true,
                        AutoCloseMs = 3000
                    });
                    return;
                }
                string actionId = Guid.NewGuid().ToString("N");
                _pendingReplies[actionId] = senderLabel;
                if (_pendingReplies.Count > 32) _pendingReplies.Clear();

                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["type"] = "reply_action";
                msg["action_id"] = actionId;
                msg["notif_key"] = notifKey;
                msg["text"] = replyText;
                bool sent = _server.SendToPhone(msg);
                if (!sent)
                {
                    _pendingReplies.Remove(actionId);
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.App,
                        Subtitle = "빠른 답장",
                        Title = "폰 미연결 — 전송 실패",
                        Body = "스마트폰 연결 상태를 확인해 주세요.",
                        BypassFullscreenQuiet = true,
                        AutoCloseMs = 3500
                    });
                }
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
                UpdateChecker.DownloadAndApplyUpdateAsync(
                    info,
                    delegate
                    {
                        // Stop listening sockets BEFORE launching updater so port 3910 is immediately free
                        try { _server.Dispose(); } catch { }
                    },
                    delegate(bool ok, string msg)
                    {
                        UiRun(delegate
                        {
                            if (ok)
                            {
                                try { if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); } } catch { }
                                ExitThread();
                                Environment.Exit(0);
                            }
                            else
                            {
                                _popups.ShowPopup(new PopupPayload
                                {
                                    Kind = PopupKind.App,
                                    Subtitle = "PhoneB 업데이트",
                                    Title = "자동 업데이트 실패",
                                    Body = msg,
                                    BypassFullscreenQuiet = true,
                                    AutoCloseMs = 5000
                                });
                            }
                        });
                    });
            };

            _popups.OnOpenQrRequested += delegate
            {
                OpenQrDialog();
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
                        CanReply = canReply,
                        AutoCloseMs = isMessenger ? 9000 : 4000
                    });
                }
            }
            else if (type == "action_result")
            {
                string actionId = BridgeServer.GetStr(msg, "action_id");
                bool ok = BridgeServer.GetBool(msg, "ok", false);
                string resMsg = BridgeServer.GetStr(msg, "message");
                string senderLabel;
                if (!string.IsNullOrEmpty(actionId) && _pendingReplies.TryGetValue(actionId, out senderLabel))
                {
                    _pendingReplies.Remove(actionId);
                    if (!_headless)
                    {
                        _popups.ShowPopup(new PopupPayload
                        {
                            Kind = PopupKind.App,
                            Subtitle = "빠른 답장",
                            Title = ok ? (senderLabel + "에게 답장 전송됨") : "답장 전송 실패",
                            Body = ok ? "스마트폰에서 백그라운드로 전송되었습니다." : ("폰에서 알림이 이미 닫혔거나 답장을 지원하지 않습니다. (" + resMsg + ")"),
                            BypassFullscreenQuiet = true,
                            AutoCloseMs = ok ? 2600 : 4500
                        });
                    }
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

            _miSendClipNow = new ToolStripMenuItem("", null, delegate { SendCurrentClipboardToPhone(); });
            menu.Items.Add(_miSendClipNow);
            menu.Items.Add("🖼️ 이미지 파일 폰 갤러리로 보내기...", null, delegate { PickAndSendImagesToPhone(); });
            _miHandoffUrlNow = new ToolStripMenuItem("", null, delegate { HandoffClipboardUrl(); });
            menu.Items.Add(_miHandoffUrlNow);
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

            ToolStripMenuItem themeMenu = new ToolStripMenuItem("🎨 UI 테마");
            _miThemes.Clear();
            for (int ti = 0; ti < PopupTheme.ThemeOrder.Length; ti++)
            {
                string themeId = PopupTheme.ThemeOrder[ti];
                PopupTheme th = PopupTheme.Resolve(themeId);
                string capturedId = themeId;
                string capturedName = th.DisplayName;
                ToolStripMenuItem item = new ToolStripMenuItem(capturedName, null, delegate
                {
                    SetUiTheme(capturedId, capturedName);
                });
                _miThemes[capturedId] = item;
                themeMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(themeMenu);

            ToolStripMenuItem monMenu = new ToolStripMenuItem("🖥️ 팝업 모니터 · 위치");
            _miMonSecondary = new ToolStripMenuItem("자동 (듀얼: 보조모니터 / 싱글: 주모니터)", null, delegate { SetMonitorPolicy("secondary"); });
            _miMonPrimary = new ToolStripMenuItem("주모니터 고정", null, delegate { SetMonitorPolicy("primary"); });
            _miMonSmart = new ToolStripMenuItem("OTP만 활성 모니터, 나머지 보조모니터", null, delegate { SetMonitorPolicy("smart"); });

            _miPosBR = new ToolStripMenuItem("위치: 우측 하단 (기본)", null, delegate { SetPopupPosition("bottom_right"); });
            _miPosTR = new ToolStripMenuItem("위치: 우측 상단", null, delegate { SetPopupPosition("top_right"); });
            _miPosTL = new ToolStripMenuItem("위치: 좌측 상단", null, delegate { SetPopupPosition("top_left"); });
            _miPosBL = new ToolStripMenuItem("위치: 좌측 하단", null, delegate { SetPopupPosition("bottom_left"); });

            _miFullscreenQuiet = new ToolStripMenuItem("🎮 전체화면 게임·영상 중 일반 알림 자동 숨기기 (OTP·전화 유지)", null, delegate
            {
                _store.Data.fullscreen_quiet_mode = !_store.Data.fullscreen_quiet_mode;
                _store.Save();
                RefreshMenuChecks();
            });

            monMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                _miMonSecondary, _miMonPrimary, _miMonSmart,
                new ToolStripSeparator(),
                _miPosBR, _miPosTR, _miPosTL, _miPosBL,
                new ToolStripSeparator(),
                _miFullscreenQuiet
            });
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
            testMenu.DropDownItems.Add("💬 문자 알림 · 빠른 답장 테스트", null, delegate
            {
                _popups.ShowPopup(new PopupPayload
                {
                    Kind = PopupKind.Sms,
                    NotifKey = "test-sms-1",
                    Subtitle = "메시지",
                    Title = "\u2068홍길동\u2069",
                    Body = "지금 자리 있어? 끝나고 잠깐 연락줘!",
                    CanReply = true,
                    BypassFullscreenQuiet = true,
                    AutoCloseMs = 10000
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
                    BypassFullscreenQuiet = true,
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

            _miAutoStart = new ToolStripMenuItem("🚀 윈도우 시작 시 자동 실행", null, delegate
            {
                ToggleWindowsAutoStart();
            });
            menu.Items.Add(_miAutoStart);
            menu.Items.Add("⌨️ 단축키 설정...", null, delegate { OpenHotkeyDialog(); });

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
            _popups.RefreshLayout();
        }

        private void SetPopupPosition(string pos)
        {
            _store.Data.popup_position = pos;
            _store.Save();
            RefreshMenuChecks();
            _popups.RefreshLayout();
            _popups.ShowPopup(new PopupPayload
            {
                Kind = PopupKind.App,
                Subtitle = "PhoneB",
                Title = "팝업 위치 변경됨",
                Body = "이제 알림이 이 위치에 표시됩니다.",
                BypassFullscreenQuiet = true,
                AutoCloseMs = 3000
            });
        }

        private void SetUiTheme(string themeId, string displayName)
        {
            _store.Data.ui_theme = themeId;
            _store.Save();
            RefreshMenuChecks();
            _popups.ShowPopup(new PopupPayload
            {
                Kind = PopupKind.Otp,
                Id = "theme-preview",
                Title = "테마 미리보기 · " + displayName,
                OtpCode = "482910",
                Body = "새 UI 테마가 즉시 적용되었습니다.",
                BypassFullscreenQuiet = true,
                AutoCloseMs = 5000
            });
        }

        private void RefreshMenuChecks()
        {
            if (_headless) return;
            _miMonSecondary.Checked = _store.Data.monitor_policy == "secondary";
            _miMonPrimary.Checked = _store.Data.monitor_policy == "primary";
            _miMonSmart.Checked = _store.Data.monitor_policy == "smart";

            string pos = (_store.Data.popup_position ?? "bottom_right").ToLowerInvariant();
            _miPosBR.Checked = pos != "top_right" && pos != "top_left" && pos != "bottom_left";
            _miPosTR.Checked = pos == "top_right";
            _miPosTL.Checked = pos == "top_left";
            _miPosBL.Checked = pos == "bottom_left";
            _miFullscreenQuiet.Checked = _store.Data.fullscreen_quiet_mode;

            string curTheme = PopupTheme.Resolve(_store.Data.ui_theme).Id;
            foreach (KeyValuePair<string, ToolStripMenuItem> kv in _miThemes)
            {
                kv.Value.Checked = string.Equals(kv.Key, curTheme, StringComparison.OrdinalIgnoreCase);
            }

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
            if (_miAutoStart != null) _miAutoStart.Checked = IsWindowsAutoStartEnabled();
            RefreshHotkeyMenuLabels();
        }

        private void RefreshHotkeyMenuLabels()
        {
            if (_miSendClipNow != null)
            {
                string hk = HotkeySpec.FormatDisplay(_store.Data.hotkey_send_clipboard);
                _miSendClipNow.Text = hk == "없음"
                    ? "📤 현재 PC 클립보드(텍스트·캡처) 폰으로 보내기"
                    : ("📤 현재 PC 클립보드(텍스트·캡처) 폰으로 보내기 (" + hk + ")");
            }
            if (_miHandoffUrlNow != null)
            {
                string hk = HotkeySpec.FormatDisplay(_store.Data.hotkey_handoff_url);
                _miHandoffUrlNow.Text = hk == "없음"
                    ? "🔗 클립보드 URL 폰으로 열기"
                    : ("🔗 클립보드 URL 폰으로 열기 (" + hk + ")");
            }
        }

        private void OpenHotkeyDialog()
        {
            if (_activeHotkeyForm != null && !_activeHotkeyForm.IsDisposed)
            {
                _activeHotkeyForm.BringToFront();
                return;
            }
            _clipboard.SuspendHotkeys();
            bool savedOk = false;
            _activeHotkeyForm = new HotkeySettingsForm(
                PopupTheme.Resolve(_store.Data.ui_theme),
                _store.Data.hotkey_send_clipboard,
                _store.Data.hotkey_handoff_url,
                delegate(string sendSpec, string urlSpec)
                {
                    string prevSend = _store.Data.hotkey_send_clipboard;
                    string prevUrl = _store.Data.hotkey_handoff_url;
                    _store.Data.hotkey_send_clipboard = sendSpec;
                    _store.Data.hotkey_handoff_url = urlSpec;
                    string err;
                    bool ok = _clipboard.ApplyHotkeys(out err);
                    if (!ok)
                    {
                        _store.Data.hotkey_send_clipboard = prevSend;
                        _store.Data.hotkey_handoff_url = prevUrl;
                        _clipboard.SuspendHotkeys();
                        return err;
                    }
                    savedOk = true;
                    _store.Save();
                    RefreshHotkeyMenuLabels();
                    _popups.ShowPopup(new PopupPayload
                    {
                        Kind = PopupKind.App,
                        Subtitle = "단축키 설정",
                        Title = "단축키가 저장되었습니다",
                        Body = "클립보드 전송: " + HotkeySpec.FormatDisplay(sendSpec) + "  ·  URL 열기: " + HotkeySpec.FormatDisplay(urlSpec),
                        BypassFullscreenQuiet = true,
                        AutoCloseMs = 3500
                    });
                    return "";
                });
            _activeHotkeyForm.FormClosed += delegate
            {
                if (!savedOk)
                {
                    string dummy;
                    _clipboard.ApplyHotkeys(out dummy);
                }
            };
            _activeHotkeyForm.Show();
        }

        private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        private static bool IsWindowsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue("PhoneB");
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch { return false; }
        }

        private void ToggleWindowsAutoStart()
        {
            try
            {
                bool currentlyOn = IsWindowsAutoStartEnabled();
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true))
                {
                    if (key == null) return;
                    if (currentlyOn)
                    {
                        key.DeleteValue("PhoneB", false);
                        _popups.ShowPopup(new PopupPayload
                        {
                            Kind = PopupKind.App,
                            Subtitle = "PhoneB",
                            Title = "자동 실행 해제됨",
                            Body = "윈도우 시작 시 PhoneB가 자동으로 켜지지 않습니다.",
                            BypassFullscreenQuiet = true,
                            AutoCloseMs = 3500
                        });
                    }
                    else
                    {
                        string exePath = Process.GetCurrentProcess().MainModule.FileName;
                        key.SetValue("PhoneB", "\"" + exePath + "\" --replace");
                        _popups.ShowPopup(new PopupPayload
                        {
                            Kind = PopupKind.App,
                            Subtitle = "PhoneB",
                            Title = "윈도우 자동 실행 등록됨",
                            Body = "이제 PC를 켜면 PhoneB가 자동으로 실행됩니다.",
                            BypassFullscreenQuiet = true,
                            AutoCloseMs = 3500
                        });
                    }
                }
                RefreshMenuChecks();
            }
            catch (Exception ex)
            {
                _popups.ShowPopup(new PopupPayload
                {
                    Kind = PopupKind.App,
                    Subtitle = "PhoneB",
                    Title = "자동 실행 설정 실패",
                    Body = ex.Message,
                    BypassFullscreenQuiet = true,
                    AutoCloseMs = 4000
                });
            }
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
            _activeQrForm = new QrPairForm(_server, PopupTheme.Resolve(_store.Data.ui_theme));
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
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                try { SafeLog.Error("UI ThreadException: " + (e.Exception != null ? e.Exception.Message : "unknown")); } catch { }
            };

            bool replace = false;
            bool headless = false;
            bool enableTestApi = false;
            string customConfig = null;
            int customPort = 0;
            string updatedFrom = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--finish-update") return UpdateChecker.RunFinishUpdateMode(args);
                else if (a == "--replace") replace = true;
                else if (a == "--headless") headless = true;
                else if (a == "--enable-test-api") enableTestApi = true;
                else if (a == "--config" && i + 1 < args.Length) customConfig = args[++i];
                else if (a == "--port" && i + 1 < args.Length) int.TryParse(args[++i], out customPort);
                else if (a == "--updated-from" && i + 1 < args.Length) updatedFrom = args[++i];
                else if (a == "--test-otp") return RunOtpCliTest();
                else if (a == "--test-monitor") return RunMonitorCliTest();
            }

            if (!string.IsNullOrEmpty(updatedFrom))
            {
                UpdateChecker.CleanupStagedUpdateFileAsync(updatedFrom);
            }

            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string defaultCfgPath = Path.Combine(exeDir, "config.json");
            string configPath = string.IsNullOrEmpty(customConfig) ? defaultCfgPath : customConfig;
            bool justUpdated = !string.IsNullOrEmpty(updatedFrom);
            bool isFirstRun = !File.Exists(configPath) && !replace && !justUpdated;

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
                        Thread.Sleep(500);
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
                using (TrayHost host = new TrayHost(store, headless, enableTestApi, isFirstRun, justUpdated))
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

            // Single-monitor 150% DPI laptop simulation (1920x1080 physical, 150% scale)
            Rectangle laptopWork = new Rectangle(0, 0, 1920, 1020);
            Point pTopRight = MonitorRouter.ComputePopupLocation(laptopWork, 540, 228, 0, "top_right", 1.5f);
            Point pTopLeft = MonitorRouter.ComputePopupLocation(laptopWork, 540, 228, 0, "top_left", 1.5f);
            Point pBottomLeft = MonitorRouter.ComputePopupLocation(laptopWork, 540, 228, 0, "bottom_left", 1.5f);

            List<string> themeIds = new List<string>();
            for (int i = 0; i < PopupTheme.ThemeOrder.Length; i++)
            {
                themeIds.Add(PopupTheme.Resolve(PopupTheme.ThemeOrder[i]).Id);
            }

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
            res["single_150_top_right"] = pTopRight.X + "," + pTopRight.Y;
            res["single_150_top_left"] = pTopLeft.X + "," + pTopLeft.Y;
            res["single_150_bottom_left"] = pBottomLeft.X + "," + pBottomLeft.Y;
            res["themes"] = themeIds;
            res["sanitize_fsi_pdi"] = PopupCardForm.CleanDisplayText("\u2068혁주\u2069", "fallback");
            res["sanitize_obj_space"] = PopupCardForm.CleanDisplayText("\uFFFC  사진   \u20681장\u2069", "fallback");
            res["sanitize_dup_header"] = PopupCardForm.FormatHeader("메시지", "메시지", "\u2068메시지\u2069");
            res["sanitize_emoji_only_header"] = PopupCardForm.FormatHeader("메시지", "메시지", "\u2068\uD83D\uDD25\u2069");
            uint hkM, hkV;
            string hkNorm;
            res["hotkey_parse_valid"] = HotkeySpec.TryParse("ctrl+alt+b", out hkM, out hkV, out hkNorm) ? hkNorm : "FAIL";
            res["hotkey_parse_bare_c_rejected"] = !HotkeySpec.TryParse("C", out hkM, out hkV, out hkNorm);
            res["hotkey_parse_f8_allowed"] = HotkeySpec.TryParse("F8", out hkM, out hkV, out hkNorm) ? hkNorm : "FAIL";
            res["hotkey_parse_none"] = HotkeySpec.FormatDisplay("None");
            using (StreamWriter sw = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)))
            {
                sw.Write(ConfigStore.CreateSerializer().Serialize(res));
                sw.Flush();
            }
            return 0;
        }
    }
}
