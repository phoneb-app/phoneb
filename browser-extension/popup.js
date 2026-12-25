const pcBadge = document.getElementById("pcBadge");
const phoneBadge = document.getElementById("phoneBadge");
const otpBox = document.getElementById("otpBox");
const handoffBtn = document.getElementById("handoffBtn");
const modeChip = document.getElementById("modeChip");
const modeInstant = document.getElementById("modeInstant");
const tokenInput = document.getElementById("tokenInput");
const saveTokenBtn = document.getElementById("saveTokenBtn");
const statusMsg = document.getElementById("statusMsg");

function setMsg(text, isErr = false) {
  statusMsg.textContent = text;
  statusMsg.className = isErr ? "msg err" : "msg";
}

function renderStatus(s) {
  if (!s) return;
  pcBadge.textContent = s.wsConnected ? "PC 연결됨" : "PC 오프라인";
  pcBadge.className = s.wsConnected ? "badge ok" : "badge err";

  if (s.phoneConnected) {
    const bat = s.phoneBatteryPct >= 0 ? ` ${s.phoneBatteryPct}%` : "";
    phoneBadge.textContent = `폰 연결${bat}`;
    phoneBadge.className = "badge ok";
  } else {
    phoneBadge.textContent = "폰 미연결";
    phoneBadge.className = "badge";
  }

  modeChip.classList.toggle("active", s.autoFillMode !== "instant");
  modeInstant.classList.toggle("active", s.autoFillMode === "instant");

  if (s.configured) {
    tokenInput.placeholder = "설정 완료 (변경 시 새 토큰 붙여넣기)";
  }

  otpBox.innerHTML = "";
  if (s.latestOtp && s.latestOtp.code) {
    const left = document.createElement("div");
    const codeEl = document.createElement("div");
    codeEl.className = "otp-code";
    codeEl.textContent = s.latestOtp.code;
    const sub = document.createElement("div");
    sub.style.fontSize = "11px";
    sub.style.color = "#94a3b8";
    sub.textContent = `${s.latestOtp.source_app || "SMS"} · ${s.latestOtp.remainingSec || 120}초 남음`;
    left.appendChild(codeEl);
    left.appendChild(sub);

    const copyBtn = document.createElement("button");
    copyBtn.className = "btn-small";
    copyBtn.textContent = "복사";
    copyBtn.addEventListener("click", async () => {
      await navigator.clipboard.writeText(s.latestOtp.code);
      copyBtn.textContent = "복사됨 ✓";
      chrome.runtime.sendMessage({ type: "PB_OTP_USED", id: s.latestOtp.id });
    });

    otpBox.appendChild(left);
    otpBox.appendChild(copyBtn);
  } else {
    const empty = document.createElement("span");
    empty.className = "otp-empty";
    empty.textContent = "수신된 인증번호 없음";
    otpBox.appendChild(empty);
  }
}

function refresh() {
  chrome.runtime.sendMessage({ type: "PB_GET_STATUS" }, (res) => {
    if (!chrome.runtime.lastError) renderStatus(res);
  });
}

modeChip.addEventListener("click", () => {
  chrome.runtime.sendMessage({ type: "PB_SAVE_SETTINGS", autoFillMode: "chip" }, () => {
    setMsg("원클릭 칩 모드로 전환됨");
    refresh();
  });
});

modeInstant.addEventListener("click", () => {
  chrome.runtime.sendMessage({ type: "PB_SAVE_SETTINGS", autoFillMode: "instant" }, () => {
    setMsg("즉시 자동입력 모드로 전환됨");
    refresh();
  });
});

saveTokenBtn.addEventListener("click", () => {
  const val = tokenInput.value.trim();
  if (!val) {
    setMsg("토큰을 붙여넣어 주세요.", true);
    return;
  }
  chrome.runtime.sendMessage({ type: "PB_SAVE_SETTINGS", tokenBundle: val }, (res) => {
    if (res && res.ok) {
      tokenInput.value = "";
      setMsg("저장 완료! PC 브리지 연결 시도 중...");
      setTimeout(refresh, 700);
    } else {
      setMsg((res && res.error) || "토큰 형식이 올바르지 않습니다.", true);
    }
  });
});

handoffBtn.addEventListener("click", () => {
  chrome.runtime.sendMessage({ type: "PB_HANDOFF_CURRENT_TAB" }, (res) => {
    if (res && res.ok) {
      setMsg("📱 현재 탭 링크를 폰으로 전송했습니다!");
    } else {
      setMsg((res && res.error) || "전송 실패", true);
    }
  });
});

refresh();
