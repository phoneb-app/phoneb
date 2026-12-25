// PhoneB Content Script — Korean OTP Input Detector & React/Vue-safe Injector
(() => {
  if (window.__pbContentLoaded) return;
  window.__pbContentLoaded = true;

  const OTP_POSITIVE_RE =
    /(인증\s*번호|확인\s*코드|인증\s*코드|보안\s*코드|승인\s*번호|본인\s*인증|본인\s*확인|문자\s*인증|휴대폰\s*인증|otp|one[-_ ]?time|verification|verify[_ -]?code|passcode|auth[_ -]?code|auth[_ -]?no|cert[_ -]?no|cert[_ -]?num|sms[_ -]?code|security[_ -]?code|pin[_ -]?code|2fa|token[_ -]?code)/i;

  const OTP_NEGATIVE_RE =
    /(전화\s*번호|휴대폰\s*번호|핸드폰\s*번호|연락처|금액|가격|수량|카드\s*번호|계좌|생년월일|주민|우편\s*번호|주소|비밀번호|이메일|아이디|검색|phone|mobile|telno|hp_?no|amount|price|qty|quantity|card|cvc|cvv|account|birth|rrn|zip|postal|address|password|passwd|email|userid|username|search|query|year|month|day)/i;

  const ALLOWED_TYPES = new Set(["", "text", "tel", "number", "password"]);

  let currentChip = null;
  let activeOtp = null;
  let activeMode = "chip";
  let lastFilledOtpId = null;
  let scanTimer = null;

  function isVisible(el) {
    if (!el || !el.isConnected) return false;
    const style = window.getComputedStyle(el);
    if (style.display === "none" || style.visibility === "hidden" || parseFloat(style.opacity) === 0) {
      return false;
    }
    const rect = el.getBoundingClientRect();
    return rect.width >= 16 && rect.height >= 16;
  }

  function getContextText(el) {
    const parts = [];
    if (el.name) parts.push(el.name);
    if (el.id) parts.push(el.id);
    if (el.placeholder) parts.push(el.placeholder);
    if (el.getAttribute("aria-label")) parts.push(el.getAttribute("aria-label"));
    if (el.title) parts.push(el.title);

    if (el.id) {
      try {
        const lbl = document.querySelector(`label[for="${CSS.escape(el.id)}"]`);
        if (lbl && lbl.textContent) parts.push(lbl.textContent.trim().slice(0, 80));
      } catch (_) {}
    }
    const parentLabel = el.closest("label");
    if (parentLabel && parentLabel.textContent) {
      parts.push(parentLabel.textContent.trim().slice(0, 80));
    }

    // Nearby sibling/container hint (kept short to avoid grabbing whole page)
    let parent = el.parentElement;
    for (let depth = 0; depth < 2 && parent; depth++) {
      const txt = (parent.textContent || "").replace(/\s+/g, " ").trim();
      if (txt.length > 0 && txt.length <= 120) {
        parts.push(txt);
      }
      parent = parent.parentElement;
    }
    return parts.join(" ");
  }

  function findSplitOtpGroup() {
    const allInputs = Array.from(document.querySelectorAll("input")).filter(
      (el) => !el.disabled && !el.readOnly && ALLOWED_TYPES.has((el.type || "").toLowerCase()) && isVisible(el)
    );
    const singleChar = allInputs.filter((el) => {
      const ml = parseInt(el.getAttribute("maxlength") || "", 10);
      return ml === 1;
    });
    if (singleChar.length < 4) return null;

    // Group adjacent maxlength=1 inputs sharing a close common ancestor (up to 3 levels)
    const groups = [];
    for (const inp of singleChar) {
      const container = inp.parentElement && inp.parentElement.parentElement ? inp.parentElement.parentElement : inp.parentElement;
      let grp = groups.find((g) => g.container === container);
      if (!grp) {
        grp = { container, inputs: [] };
        groups.push(grp);
      }
      grp.inputs.push(inp);
    }

    for (const g of groups) {
      if (g.inputs.length >= 4 && g.inputs.length <= 8) {
        const ctx = ((g.container && g.container.textContent) || "") + " " + getContextText(g.inputs[0]);
        if (OTP_NEGATIVE_RE.test(ctx) && !OTP_POSITIVE_RE.test(ctx)) continue;
        return { kind: "split", inputs: g.inputs, anchor: g.inputs[0] };
      }
    }
    return null;
  }

  function scoreSingleInput(el) {
    if (el.disabled || el.readOnly) return -1;
    const type = (el.type || "text").toLowerCase();
    if (!ALLOWED_TYPES.has(type)) return -1;
    if (!isVisible(el)) return -1;

    const ac = (el.getAttribute("autocomplete") || "").toLowerCase();
    const im = (el.getAttribute("inputmode") || "").toLowerCase();
    const ml = parseInt(el.getAttribute("maxlength") || "", 10);
    const ownAttr = [el.name, el.id, el.placeholder, el.getAttribute("aria-label")].filter(Boolean).join(" ");
    const fullCtx = getContextText(el);

    if (ac === "one-time-code") return 100;

    // Hard reject if own attributes clearly indicate non-OTP field
    if (OTP_NEGATIVE_RE.test(ownAttr) && !OTP_POSITIVE_RE.test(ownAttr)) return -1;

    let score = 0;
    const posOwn = OTP_POSITIVE_RE.test(ownAttr);
    const posCtx = OTP_POSITIVE_RE.test(fullCtx);

    if (posOwn) score += 60;
    else if (posCtx) score += 40;
    else return -1;

    if (OTP_NEGATIVE_RE.test(fullCtx) && !posOwn) score -= 25;
    if (ml >= 4 && ml <= 8) score += 25;
    else if (ml > 12) score -= 20;

    if (im === "numeric" || im === "decimal") score += 15;
    if (type === "password" && !posOwn) score -= 35;
    if (document.activeElement === el) score += 15;

    return score;
  }

  function findOtpTarget() {
    const split = findSplitOtpGroup();
    const inputs = Array.from(document.querySelectorAll("input"));
    let bestSingle = null;
    let bestScore = 39;

    for (const el of inputs) {
      const s = scoreSingleInput(el);
      if (s > bestScore) {
        bestScore = s;
        bestSingle = el;
      }
    }

    if (bestSingle && bestScore >= 75) {
      return { kind: "single", input: bestSingle, anchor: bestSingle, score: bestScore };
    }
    if (split) {
      return { ...split, score: 85 };
    }
    if (bestSingle) {
      return { kind: "single", input: bestSingle, anchor: bestSingle, score: bestScore };
    }
    return null;
  }

  function setNativeValue(el, value) {
    const proto = window.HTMLInputElement.prototype;
    const desc = Object.getOwnPropertyDescriptor(proto, "value");
    if (desc && desc.set) {
      desc.set.call(el, value);
    } else {
      el.value = value;
    }
    try {
      el.dispatchEvent(new InputEvent("input", { bubbles: true, inputType: "insertText", data: value }));
    } catch (_) {
      el.dispatchEvent(new Event("input", { bubbles: true }));
    }
    el.dispatchEvent(new Event("change", { bubbles: true }));
    el.dispatchEvent(new KeyboardEvent("keyup", { bubbles: true, key: value.slice(-1) || "0" }));
  }

  function pulseHighlight(elements) {
    elements.forEach((el) => {
      el.classList.add("pb-otp-filled-pulse");
      setTimeout(() => el.classList.remove("pb-otp-filled-pulse"), 1100);
    });
  }

  function fillOtpTarget(target, otp) {
    if (!target || !otp || !otp.code) return false;
    const code = String(otp.code).replace(/\D/g, "");
    if (!code) return false;

    if (target.kind === "split") {
      const boxes = target.inputs;
      for (let i = 0; i < boxes.length && i < code.length; i++) {
        boxes[i].focus();
        setNativeValue(boxes[i], code[i]);
      }
      pulseHighlight(boxes);
    } else {
      target.input.focus();
      setNativeValue(target.input, code);
      pulseHighlight([target.input]);
    }

    lastFilledOtpId = otp.id;
    removeChip();
    try {
      chrome.runtime.sendMessage({ type: "PB_OTP_USED", id: otp.id });
    } catch (_) {}
    return true;
  }

  function removeChip() {
    if (currentChip && currentChip.parentNode) {
      currentChip.parentNode.removeChild(currentChip);
    }
    currentChip = null;
  }

  function showFloatingChip(target, otp) {
    removeChip();
    if (!target || !target.anchor || !isVisible(target.anchor)) return;

    const rect = target.anchor.getBoundingClientRect();
    const chip = document.createElement("button");
    chip.type = "button";
    chip.className = "pb-otp-chip";
    const mins = Math.max(1, Math.ceil((otp.remainingSec || 120) / 60));
    chip.textContent = `🔐 ${otp.code} 입력 (${mins}분)`;
    chip.title = `${otp.source_app || "SMS"} ${otp.sender || ""} 인증번호 자동입력`;

    const top = window.scrollY + rect.bottom + 6;
    const left = Math.max(8, Math.min(window.scrollX + rect.left, window.scrollX + window.innerWidth - 220));
    chip.style.top = `${top}px`;
    chip.style.left = `${left}px`;

    chip.addEventListener("mousedown", (e) => {
      e.preventDefault();
      e.stopPropagation();
      fillOtpTarget(target, otp);
    });

    document.documentElement.appendChild(chip);
    currentChip = chip;
  }

  function applyOtpToPage(otp, mode) {
    if (!otp || !otp.code || otp.id === lastFilledOtpId) return;
    activeOtp = otp;
    activeMode = mode || "chip";

    const target = findOtpTarget();
    if (!target) return;

    const isFocused =
      target.kind === "single"
        ? document.activeElement === target.input
        : target.inputs.includes(document.activeElement);

    if (activeMode === "instant" && (isFocused || target.score >= 70)) {
      fillOtpTarget(target, otp);
    } else {
      showFloatingChip(target, otp);
    }
  }

  function checkAndApplyLateArrival() {
    const target = findOtpTarget();
    if (!target) return;
    if (activeOtp && activeOtp.id !== lastFilledOtpId) {
      applyOtpToPage(activeOtp, activeMode);
      return;
    }
    try {
      chrome.runtime.sendMessage({ type: "PB_GET_LATEST_OTP" }, (res) => {
        if (chrome.runtime.lastError || !res || !res.otp) return;
        applyOtpToPage(res.otp, res.autoFillMode);
      });
    } catch (_) {}
  }

  // Expose detector for automated test page verification
  window.__PhoneBDetector = {
    findOtpTarget,
    fillOtpTarget
  };

  chrome.runtime.onMessage.addListener((msg) => {
    if (msg && msg.type === "PB_NEW_OTP" && msg.otp) {
      applyOtpToPage(msg.otp, msg.autoFillMode);
    }
  });

  // Initial check (handles case where OTP arrived just before verification modal opened)
  setTimeout(checkAndApplyLateArrival, 300);

  // Light debounced MutationObserver for SPA / modal verification popups
  const mo = new MutationObserver(() => {
    if (scanTimer) clearTimeout(scanTimer);
    scanTimer = setTimeout(checkAndApplyLateArrival, 250);
  });
  mo.observe(document.documentElement, { childList: true, subtree: true });

  document.addEventListener("focusin", (e) => {
    if (e.target && e.target.tagName === "INPUT") {
      checkAndApplyLateArrival();
    }
  });
})();
