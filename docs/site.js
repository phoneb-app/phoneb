(() => {
  const root = document.documentElement;
  const saved = localStorage.getItem("phoneb_theme");
  const prefersDark = window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches;
  const initial = saved || (prefersDark ? "dark" : "light");
  root.setAttribute("data-theme", initial);

  const ICON_SUN = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M4.93 4.93l1.41 1.41M17.66 17.66l1.41 1.41M2 12h2M20 12h2M6.34 17.66l-1.41 1.41M19.07 4.93l-1.41 1.41"/></svg>';
  const ICON_MOON = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9Z"/></svg>';

  function updateBtn() {
    const btn = document.getElementById("themeToggle");
    if (!btn) return;
    btn.innerHTML = root.getAttribute("data-theme") === "dark" ? ICON_SUN : ICON_MOON;
  }

  window.addEventListener("DOMContentLoaded", () => {
    updateBtn();
    const btn = document.getElementById("themeToggle");
    if (btn) {
      btn.addEventListener("click", () => {
        const next = root.getAttribute("data-theme") === "dark" ? "light" : "dark";
        root.setAttribute("data-theme", next);
        localStorage.setItem("phoneb_theme", next);
        updateBtn();
      });
    }

    // Interactive 6-theme live card preview switcher
    const stage = document.getElementById("previewStage");
    if (stage) {
      const pills = document.querySelectorAll(".tpill");
      pills.forEach((pill) => {
        pill.addEventListener("click", () => {
          const themeId = pill.getAttribute("data-ct") || "fluent_dark";
          stage.setAttribute("data-card-theme", themeId);
          pills.forEach((p) => p.classList.toggle("active", p === pill));
        });
      });

      // Micro-interaction feedback on preview card buttons
      stage.querySelectorAll("[data-demo-btn]").forEach((b) => {
        const orig = b.textContent;
        b.addEventListener("click", () => {
          const doneLabel = b.getAttribute("data-demo-btn") || "완료 ✓";
          b.textContent = doneLabel;
          setTimeout(() => { b.textContent = orig; }, 1100);
        });
      });
    }

    // Fetch latest release metadata from GitHub Releases API
    const verEl = document.getElementById("latestVersionBadge");
    if (verEl) {
      fetch("https://api.github.com/repos/phoneb-app/phoneb/releases/latest", {
        headers: { Accept: "application/vnd.github+json" }
      })
        .then((r) => (r.ok ? r.json() : null))
        .then((data) => {
          if (!data || !data.tag_name) return;
          verEl.textContent = data.tag_name;
          const noteEl = document.getElementById("latestReleaseNote");
          if (noteEl && data.body) {
            const firstLine = data.body
              .split("\n")
              .map((l) => l.trim())
              .find((l) => l.length > 0 && !l.startsWith("#"));
            if (firstLine) {
              noteEl.textContent = firstLine.replace(/^[-*•\s]+/, "").replace(/\*\*/g, "").slice(0, 96);
            }
          }
        })
        .catch(() => {});
    }
  });
})();
