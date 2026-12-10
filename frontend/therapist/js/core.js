// =====================================================================
// Portal za psihoterapeute - zajednički kod (API, topbar, pomoćne funkcije)
// Deljeni token se koristi za oba portala; backend proverava ulogu na zaštićenim rutama.
// =====================================================================

const API_BASE = window.MINDCARE_API_BASE
  || (location.port === "5080" ? "" : "http://localhost:5080");

const PortalAuth = {
  get token() { return localStorage.getItem("mc_token") || localStorage.getItem("mc_t_token"); },
  get user() {
    try {
      const user = JSON.parse(localStorage.getItem("mc_user") || localStorage.getItem("mc_t_user"));
      return user && !user.role && localStorage.getItem("mc_t_user") ? { ...user, role: "psychotherapist" } : user;
    } catch { return null; }
  },
  clear() {
    localStorage.removeItem("mc_token");
    localStorage.removeItem("mc_user");
    localStorage.removeItem("mc_t_token");
    localStorage.removeItem("mc_t_user");
  },
  logout() {
    PortalAuth.clear();
    location.href = "../index.html";
  },
  /** Vraća terapeuta ili odbija pristup nalogu druge uloge. */
  require() {
    const user = PortalAuth.user;
    if (!PortalAuth.token || !user) { location.replace("../index.html"); return null; }
    if (user.role !== "psychotherapist") {
      location.replace(user.role === "client" ? "../home.html" : "../index.html");
      return null;
    }
    return user;
  }
};

class ApiError extends Error {
  constructor(message, status, errors) {
    super(message);
    this.status = status;
    this.errors = errors || {};
  }
}

async function api(path, { method = "GET", body, signal, keepalive = false } = {}) {
  const headers = { "Accept": "application/json" };
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (PortalAuth.token) headers["Authorization"] = `Bearer ${PortalAuth.token}`;

  let res;
  try {
    res = await fetch(API_BASE + path, {
      method, headers, signal, keepalive,
      body: body !== undefined ? JSON.stringify(body) : undefined
    });
  } catch (e) {
    if (e.name === "AbortError") throw e;
    throw new ApiError("Server nije dostupan. Da li je backend pokrenut?", 0);
  }

  if ((res.status === 401 || res.status === 403) && PortalAuth.token && !path.includes("/auth/")) {
    PortalAuth.clear();
    location.replace("index.html");
    throw new ApiError("Prijava je istekla.", res.status);
  }
  if (res.status === 204) return null;

  const data = await res.json().catch(() => null);
  if (!res.ok) throw new ApiError(data?.detail || data?.title || `Greška (${res.status})`, res.status, data?.errors);
  return data;
}

// ---------------------------------------------------------------------
// Ikonice
// ---------------------------------------------------------------------
const Icons = {
  search: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><circle cx="11" cy="11" r="7"/><path d="m20 20-3.5-3.5"/></svg>`,
  userPlus: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M19 8v6M22 11h-6"/></svg>`,
  logout: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4M16 17l5-5-5-5M21 12H9"/></svg>`,
  chevron: `<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"><path d="m9 18 6-6-6-6"/></svg>`,
  back: `<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M19 12H5M12 19l-7-7 7-7"/></svg>`,
  lock: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><rect x="4" y="11" width="16" height="10" rx="2"/><path d="M8 11V7a4 4 0 0 1 8 0v4"/></svg>`,
  trash: `<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6"/></svg>`,
  play: `<svg viewBox="0 0 24 24" width="18" height="18" fill="currentColor"><path d="M7 4v16l13-8z"/></svg>`,
  face: `<svg class="face" viewBox="0 0 100 60" fill="none" stroke="rgba(70,60,170,.55)" stroke-width="6" stroke-linecap="round"><path d="M12 18q12 8 24 0M64 18q12 8 24 0M34 44q16 10 32 0"/></svg>`
};

// ---------------------------------------------------------------------
// Topbar: pretraga, dodavanje pacijenta, odjava (desno)
// ---------------------------------------------------------------------
function mountTopbar(active) {
  const user = PortalAuth.user;
  const bar = document.createElement("header");
  bar.className = "ptopbar";
  bar.innerHTML = `
    <a class="pbrand" href="home.html"><span class="mini-orb"></span>MindCare <small>za terapeute</small></a>
    <nav class="pnav">
      <a href="search.html" class="${active === "search" ? "active" : ""}">${Icons.search} Pretraga pacijenata</a>
      <a href="add-patient.html" class="${active === "add" ? "active" : ""}">${Icons.userPlus} Dodaj pacijenta</a>
    </nav>
    <div class="puser">
      <div class="who"><b></b><span></span></div>
      <button class="btn btn-outline btn-sm" type="button" id="logoutBtn">${Icons.logout} Odjavi se</button>
    </div>`;
  bar.querySelector(".who b").textContent = user?.fullName || "";
  bar.querySelector(".who span").textContent = user?.companyName || user?.email || "";
  bar.querySelector("#logoutBtn").addEventListener("click", PortalAuth.logout);
  document.body.prepend(bar);
}

// ---------------------------------------------------------------------
// Pomoćne funkcije
// ---------------------------------------------------------------------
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
  date(d) { return d ? new Date(d).toLocaleDateString("sr-Latn-RS", { day: "2-digit", month: "2-digit", year: "numeric" }) : "-"; },
  time(d) { return d ? new Date(d).toLocaleTimeString("sr-Latn-RS", { hour: "2-digit", minute: "2-digit" }) : "-"; },
  dateTime(d) { return d ? `${Fmt.date(d)} ${Fmt.time(d)}` : "-"; },
  duration(min) {
    if (min == null) return "-";
    if (min < 60) return `${min} min`;
    return `${Math.floor(min / 60)} h ${min % 60} min`;
  },
  clock(sec) {
    const h = Math.floor(sec / 3600), m = Math.floor(sec % 3600 / 60), s = sec % 60;
    const mm = String(m).padStart(2, "0"), ss = String(s).padStart(2, "0");
    return h > 0 ? `${h}:${mm}:${ss}` : `${mm}:${ss}`;
  },
  age(dob) {
    const d = new Date(dob), t = new Date();
    let a = t.getFullYear() - d.getFullYear();
    if (t < new Date(t.getFullYear(), d.getMonth(), d.getDate())) a--;
    return a;
  },
  initials(first, last) { return ((first || "")[0] || "").toUpperCase() + ((last || "")[0] || "").toUpperCase(); },
  /** Datum kao YYYY-MM-DD u lokalnoj zoni (za <input type=date>) */
  isoDate(d) {
    const x = new Date(d);
    return `${x.getFullYear()}-${String(x.getMonth() + 1).padStart(2, "0")}-${String(x.getDate()).padStart(2, "0")}`;
  }
};

const Labels = {
  gender: { male: "Muški", female: "Ženski", other: "Drugo" },
  kind: { live: "Uživo", ai: "AI chat" },
  risk: { low: "Nizak rizik", medium: "Umeren rizik", high: "Visok rizik" },
  template(code) { return code === "AI_CHECKIN" ? "AI check-in" : code; }
};

function riskBadge(level) {
  return level ? `<span class="badge ${level}">${Labels.risk[level]}</span>` : "";
}

let templatesCache = null;
async function loadTemplates() {
  templatesCache ??= await api("/api/therapist/note-templates");
  return templatesCache;
}

/** Zamućena pozadina + kartica u sredini ekrana. Vraća { el, close }. */
function openModal(html, { onClose } = {}) {
  const backdrop = document.createElement("div");
  backdrop.className = "modal-backdrop";
  backdrop.innerHTML = `<div class="modal" role="dialog" aria-modal="true">${html}</div>`;
  document.body.appendChild(backdrop);
  const close = () => { backdrop.remove(); document.removeEventListener("keydown", onKey); onClose?.(); };
  const onKey = e => { if (e.key === "Escape") close(); };
  document.addEventListener("keydown", onKey);
  return { el: backdrop.querySelector(".modal"), close, backdrop };
}

function showFieldErrors(form, errors) {
  form.querySelectorAll(".field-error").forEach(e => e.textContent = "");
  form.querySelectorAll(".input").forEach(i => i.classList.remove("invalid"));
  for (const [key, msgs] of Object.entries(errors || {})) {
    const el = form.querySelector(`.field-error[data-for="${key}"]`);
    if (el) el.textContent = msgs.join(" ");
    form.querySelector(`[name="${key}"]`)?.classList.add("invalid");
  }
}
