// =====================================================================
// Zajednički UI: ikonice, dugme "Pomoć", toast, formatiranje datuma
// =====================================================================

const Icons = {
  back: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M19 12H5M12 19l-7-7 7-7"/></svg>`,
  chevron: `<svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="m9 18 6-6-6-6"/></svg>`,
  logout: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4M16 17l5-5-5-5M21 12H9"/></svg>`,
  mic: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="9" y="2" width="6" height="12" rx="3"/><path d="M5 10a7 7 0 0 0 14 0M12 17v5"/></svg>`,
  send: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M22 2 11 13M22 2l-7 20-4-9-9-4 20-7z"/></svg>`,
  alert: `<svg viewBox="0 0 24 24" fill="currentColor"><path d="M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20zm1 15h-2v-2h2v2zm0-4h-2V7h2v6z"/></svg>`,
  lifebuoy: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9"/><circle cx="12" cy="12" r="4"/><path d="m4.9 4.9 4.3 4.3M14.8 14.8l4.3 4.3M14.8 9.2l4.3-4.3M4.9 19.1l4.3-4.3"/></svg>`,
  phone: `<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M22 16.9v3a2 2 0 0 1-2.2 2 19.8 19.8 0 0 1-8.6-3.1 19.5 19.5 0 0 1-6-6A19.8 19.8 0 0 1 2.1 4.2 2 2 0 0 1 4.1 2h3a2 2 0 0 1 2 1.7c.1.9.4 1.8.7 2.7a2 2 0 0 1-.5 2.1L8 9.8a16 16 0 0 0 6 6l1.3-1.3a2 2 0 0 1 2.1-.4c.9.3 1.8.6 2.7.7a2 2 0 0 1 1.7 2z"/></svg>`,
  // "Lice" iz orb-a (smiren izraz)
  face: `<svg class="face" viewBox="0 0 100 60" fill="none" stroke="rgba(70,60,170,.55)" stroke-width="6" stroke-linecap="round"><path d="M12 18q12 8 24 0M64 18q12 8 24 0M34 44q16 10 32 0"/></svg>`
};

/** Dodaje dugme "Pomoć" samo na početnoj strani. */
function mountHelpButton() {
  if (document.body.dataset.page !== "home") return;
  const btn = document.createElement("button");
  btn.className = "help-fab";
  btn.type = "button";
  btn.setAttribute("aria-label", "Pomoć u krizi");
  btn.innerHTML = `${Icons.lifebuoy}<span>Pomoć</span>`;
  btn.addEventListener("click", () => { location.href = "help.html"; });
  document.body.appendChild(btn);
}

function toast(message, ms = 3200) {
  const el = document.createElement("div");
  el.className = "toast";
  el.textContent = message;
  document.body.appendChild(el);
  setTimeout(() => el.remove(), ms);
}

function escapeHtml(s) {
  return String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
}

const Fmt = {
  time(d) { return new Date(d).toLocaleTimeString("sr-Latn-RS", { hour: "2-digit", minute: "2-digit" }); },
  date(d) { return new Date(d).toLocaleDateString("sr-Latn-RS", { day: "numeric", month: "long", year: "numeric" }); },
  dateTime(d) { return `${Fmt.date(d)}, ${Fmt.time(d)}`; },
  /** "Danas", "Juče", "Ovog meseca"... za grupisanje kao u Claude-u */
  bucket(d) {
    const date = new Date(d);
    const today = new Date(); today.setHours(0, 0, 0, 0);
    const day = new Date(date); day.setHours(0, 0, 0, 0);
    const diff = Math.round((today - day) / 86400000);
    if (diff <= 0) return "Danas";
    if (diff === 1) return "Juče";
    if (diff < 7) return "Prethodnih 7 dana";
    if (diff < 30) return "Prethodnih 30 dana";
    return date.toLocaleDateString("sr-Latn-RS", { month: "long", year: "numeric" });
  },
  firstName(full) { return (full || "").trim().split(/\s+/)[0] || ""; }
};

const Risk = {
  label: { low: "Nizak rizik", medium: "Umeren rizik", high: "Visok rizik" },
  badge(level) {
    if (!level) return `<span class="badge none">Bez analize</span>`;
    return `<span class="badge ${level}">${Risk.label[level] || level}</span>`;
  }
};

function moodMeter(score) {
  if (score == null) return "";
  let html = `<span class="mood-meter" title="Raspoloženje ${score}/10">`;
  for (let i = 1; i <= 10; i++) html += `<i class="${i <= score ? "on" : ""}"></i>`;
  return html + `</span>`;
}

document.addEventListener("DOMContentLoaded", mountHelpButton);
