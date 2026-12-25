// PhoneB MV3 Background Service Worker
// Local 127.0.0.1:3910 WebSocket (/ws/ext) + 20s app-level ping + chrome.alarms watchdog

const DEFAULT_PORT = 3910;
const WATCHDOG_ALARM = "pb_ws_watchdog";

let ws = null;
let wsConnected = false;
let phoneConnected = false;
let phoneBatteryPct = -1;
let pingTimer = null;
let reconnectTimer = null;
let reconnectDelayMs = 2000;
let cachedOtp = null; // { id, code, source_app, sender, preview_text, expiresAtMs }

async function getConfig() {
  const data = await chrome.storage.local.get({
    extToken: "",
    extSecret: "",
    autoFillMode: "chip", // "chip" | "instant"
    port: DEFAULT_PORT
  });
  return data;
}

async function hmacSha256Hex(secret, payload) {
  const enc = new TextEncoder();
  const key = await crypto.subtle.importKey(
    "raw",
    enc.encode(secret),
    { name: "HMAC", hash: "SHA-256" },
    false,
    ["sign"]
  );
  const sigBuf = await crypto.subtle.sign("HMAC", key, enc.encode(payload));
  const bytes = new Uint8Array(sigBuf);
  let hex = "";
  for (let i = 0; i < bytes.length; i++) {
    hex += bytes[i].toString(16).padStart(2, "0");
  }
  return hex;
}

function getValidCachedOtp() {
  if (!cachedOtp) return null;
  if (Date.now() > cachedOtp.expiresAtMs) {
    cachedOtp = null;
    return null;
  }
  return {
    ...cachedOtp,
    remainingSec: Math.max(1, Math.floor((cachedOtp.expiresAtMs - Date.now()) / 1000))
  };
}

async function setCachedOtp(otpObj) {
  if (!otpObj || !otpObj.code) {
    cachedOtp = null;
    try { await chrome.storage.session.remove("latestOtp"); } catch (_) {}
    return;
  }
  const expSec = Number(otpObj.expires_in_sec) || 180;
  cachedOtp = {
    id: otpObj.id || String(Date.now()),
    code: String(otpObj.code),
    source_app: otpObj.source_app || "SMS",
    sender: otpObj.sender || "",
    preview_text: otpObj.preview_text || "",
    expiresAtMs: Date.now() + expSec * 1000
  };
  try {
    await chrome.storage.session.set({ latestOtp: cachedOtp });
  } catch (_) {}
}

async function restoreSessionOtp() {
  if (cachedOtp) return;
  try {
    const res = await chrome.storage.session.get("latestOtp");
    if (res && res.latestOtp && Date.now() < res.latestOtp.expiresAtMs) {
      cachedOtp = res.latestOtp;
    }
  } catch (_) {}
}

async function fetchLatestOtpFromServer() {
  const cfg = await getConfig();
  if (!cfg.extToken || !cfg.extSecret) return null;
  const ts = Math.floor(Date.now() / 1000);
  const path = "/api/ext/latest-otp";
  const sig = await hmacSha256Hex(cfg.extSecret, `GET|${path}|${ts}|${cfg.extToken}`);
  try {
    const resp = await fetch(`http://127.0.0.1:${cfg.port}${path}`, {
      method: "GET",
      headers: {
        "X-PB-Ext-Token": cfg.extToken,
        "X-PB-Timestamp": String(ts),
        "X-PB-Signature": sig
      }
    });
    if (!resp.ok) return null;
    const data = await resp.json();
    if (data && data.ok) {
      phoneConnected = Boolean(data.phone_connected);
      if (data.otp && data.otp.code) {
        await setCachedOtp(data.otp);
        return getValidCachedOtp();
      }
    }
  } catch (_) {}
  return null;
}

async function broadcastOtpToActiveTab(otp) {
  const cfg = await getConfig();
  try {
    const tabs = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
    if (!tabs || tabs.length === 0) return;
    const tab = tabs[0];
    if (!tab.id || !tab.url || (!tab.url.startsWith("http://") && !tab.url.startsWith("https://"))) {
      return;
    }
    chrome.tabs.sendMessage(tab.id, {
      type: "PB_NEW_OTP",
      otp,
      autoFillMode: cfg.autoFillMode
    }).catch(() => {});
  } catch (_) {}
}

function stopPing() {
  if (pingTimer) {
    clearInterval(pingTimer);
    pingTimer = null;
  }
}

function scheduleReconnect() {
  if (reconnectTimer) return;
  const delay = reconnectDelayMs;
  reconnectDelayMs = Math.min(30000, Math.floor(reconnectDelayMs * 1.8));
  reconnectTimer = setTimeout(() => {
    reconnectTimer = null;
    connectWs();
  }, delay);
}

async function isLocalBridgeAlive(port) {
  const ctrl = new AbortController();
  const timer = setTimeout(() => ctrl.abort(), 1800);
  try {
    const resp = await fetch(`http://127.0.0.1:${port}/api/health`, {
      method: "GET",
      cache: "no-store",
      signal: ctrl.signal
    });
    return resp.ok;
  } catch (_) {
    return false;
  } finally {
    clearTimeout(timer);
  }
}

async function connectWs(forceReset = false) {
  const cfg = await getConfig();
  if (!cfg.extToken || !cfg.extSecret) {
    wsConnected = false;
    return;
  }
  if (ws) {
    if (!forceReset && (ws.readyState === WebSocket.OPEN || ws.readyState === WebSocket.CONNECTING)) {
      return;
    }
    try { ws.close(); } catch (_) {}
    ws = null;
  }
  stopPing();

  // Pre-flight probe avoids Chromium recording red WebSocket ERR_CONNECTION_REFUSED errors
  // in chrome://extensions while PhoneB.exe is booting or restarting.
  const alive = await isLocalBridgeAlive(cfg.port);
  if (!alive) {
    wsConnected = false;
    scheduleReconnect();
    return;
  }

  try {
    const socket = new WebSocket(`ws://127.0.0.1:${cfg.port}/ws/ext`);
    ws = socket;

    socket.onopen = async () => {
      if (ws !== socket) return;
      const ts = Math.floor(Date.now() / 1000);
      const sig = await hmacSha256Hex(cfg.extSecret, `EXT_WS|${ts}|${cfg.extToken}`);
      socket.send(JSON.stringify({
        type: "auth",
        token: cfg.extToken,
        ts,
        sig
      }));
    };

    socket.onmessage = async (ev) => {
      if (ws !== socket) return;
      let msg;
      try { msg = JSON.parse(ev.data); } catch (_) { return; }
      if (!msg || !msg.type) return;

      if (msg.type === "auth_ok") {
        wsConnected = true;
        phoneConnected = Boolean(msg.phone_connected);
        phoneBatteryPct = typeof msg.battery_pct === "number" ? msg.battery_pct : -1;
        reconnectDelayMs = 2000;
        stopPing();
        // 20-second app-level ping prevents MV3 Service Worker 30s idle shutdown
        pingTimer = setInterval(() => {
          if (ws && ws.readyState === WebSocket.OPEN) {
            ws.send(JSON.stringify({ type: "ping", ts: Date.now() }));
          }
        }, 20000);
      } else if (msg.type === "pong") {
        phoneConnected = Boolean(msg.phone_connected);
      } else if (msg.type === "phone_status") {
        phoneConnected = Boolean(msg.connected);
        if (typeof msg.battery_pct === "number") phoneBatteryPct = msg.battery_pct;
      } else if (msg.type === "otp") {
        await setCachedOtp(msg);
        const valid = getValidCachedOtp();
        if (valid) {
          await broadcastOtpToActiveTab(valid);
        }
      }
    };

    socket.onclose = () => {
      if (ws === socket) {
        ws = null;
        wsConnected = false;
        stopPing();
        scheduleReconnect();
      }
    };

    socket.onerror = () => {
      try { socket.close(); } catch (_) {}
    };
  } catch (_) {
    wsConnected = false;
    scheduleReconnect();
  }
}

async function sendHandoffUrl(url, title) {
  if (!url || (!url.startsWith("http://") && !url.startsWith("https://"))) {
    return { ok: false, error: "http/https 페이지에서만 전송 가능합니다." };
  }
  if (ws && ws.readyState === WebSocket.OPEN && wsConnected) {
    ws.send(JSON.stringify({ type: "handoff_url", url, title: title || "" }));
    return { ok: true };
  }
  const cfg = await getConfig();
  if (!cfg.extToken || !cfg.extSecret) return { ok: false, error: "토큰 미설정" };
  const ts = Math.floor(Date.now() / 1000);
  const path = "/api/ext/handoff";
  const sig = await hmacSha256Hex(cfg.extSecret, `POST|${path}|${ts}|${cfg.extToken}`);
  try {
    const resp = await fetch(`http://127.0.0.1:${cfg.port}${path}`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        "X-PB-Ext-Token": cfg.extToken,
        "X-PB-Timestamp": String(ts),
        "X-PB-Signature": sig
      },
      body: JSON.stringify({ url, title: title || "" })
    });
    const data = await resp.json();
    return { ok: Boolean(data && data.ok) };
  } catch (_) {
    return { ok: false, error: "PC PhoneB가 실행 중이 아닙니다." };
  }
}

chrome.runtime.onInstalled.addListener(() => {
  chrome.alarms.create(WATCHDOG_ALARM, { periodInMinutes: 1 });
  connectWs();
});

chrome.runtime.onStartup.addListener(() => {
  chrome.alarms.create(WATCHDOG_ALARM, { periodInMinutes: 1 });
  connectWs();
});

chrome.alarms.onAlarm.addListener((alarm) => {
  if (alarm && alarm.name === WATCHDOG_ALARM) {
    if (!ws || ws.readyState !== WebSocket.OPEN) {
      connectWs();
    }
  }
});

chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
  (async () => {
    await restoreSessionOtp();
    const cfg = await getConfig();

    if (msg.type === "PB_GET_STATUS") {
      if (!wsConnected && cfg.extToken && cfg.extSecret) {
        connectWs();
      }
      sendResponse({
        wsConnected,
        phoneConnected,
        phoneBatteryPct,
        configured: Boolean(cfg.extToken && cfg.extSecret),
        autoFillMode: cfg.autoFillMode,
        latestOtp: getValidCachedOtp()
      });
      return;
    }

    if (msg.type === "PB_GET_LATEST_OTP") {
      let otp = getValidCachedOtp();
      if (!otp) {
        otp = await fetchLatestOtpFromServer();
      }
      sendResponse({
        otp,
        autoFillMode: cfg.autoFillMode
      });
      return;
    }

    if (msg.type === "PB_OTP_USED") {
      const id = msg.id || (cachedOtp ? cachedOtp.id : "");
      await setCachedOtp(null);
      if (ws && ws.readyState === WebSocket.OPEN && wsConnected) {
        ws.send(JSON.stringify({ type: "otp_used", id }));
      }
      sendResponse({ ok: true });
      return;
    }

    if (msg.type === "PB_SAVE_SETTINGS") {
      const updates = {};
      if (typeof msg.autoFillMode === "string") {
        updates.autoFillMode = msg.autoFillMode === "instant" ? "instant" : "chip";
      }
      if (typeof msg.tokenBundle === "string" && msg.tokenBundle.trim()) {
        const raw = msg.tokenBundle.trim();
        const sep = raw.indexOf(":");
        if (sep > 10 && sep < raw.length - 10) {
          updates.extToken = raw.slice(0, sep).trim();
          updates.extSecret = raw.slice(sep + 1).trim();
        } else {
          sendResponse({ ok: false, error: "PC 트레이 [브라우저 확장 토큰 복사] 값을 그대로 붙여넣어 주세요." });
          return;
        }
      }
      await chrome.storage.local.set(updates);
      reconnectDelayMs = 2000;
      await connectWs(true);
      sendResponse({ ok: true });
      return;
    }

    if (msg.type === "PB_HANDOFF_CURRENT_TAB") {
      const tabs = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
      if (!tabs || tabs.length === 0) {
        sendResponse({ ok: false, error: "활성 탭을 찾을 수 없습니다." });
        return;
      }
      const res = await sendHandoffUrl(tabs[0].url, tabs[0].title);
      sendResponse(res);
      return;
    }

    sendResponse({ ok: false });
  })();
  return true;
});

// Initial bootstrap
chrome.alarms.create(WATCHDOG_ALARM, { periodInMinutes: 1 });
connectWs();
