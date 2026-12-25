(() => {
  const root = document.documentElement;
  const saved = localStorage.getItem("phoneb_theme");
  const prefersDark = window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches;
  const initial = saved || (prefersDark ? "dark" : "light");
  root.setAttribute("data-theme", initial);

  function updateBtn() {
    const btn = document.getElementById("themeToggle");
    if (!btn) return;
    btn.textContent = root.getAttribute("data-theme") === "dark" ? "☀️" : "🌙";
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
      const pills = stage.querySelectorAll(".tpill");
      pills.forEach((pill) => {
        pill.addEventListener("click", () => {
          const themeId = pill.getAttribute("data-ct") || "fluent_dark";
          stage.setAttribute("data-card-theme", themeId);
          pills.forEach((p) => p.classList.toggle("active", p === pill));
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
          verEl.textContent = `최신 버전 ${data.tag_name} · 무료 오픈소스`;
          const noteEl = document.getElementById("latestReleaseNote");
          if (noteEl && data.body) {
            noteEl.textContent = data.body.split("\n")[0].replace(/^[-*# ]+/, "").slice(0, 90);
          }
        })
        .catch(() => {});
    }
  });
})();
