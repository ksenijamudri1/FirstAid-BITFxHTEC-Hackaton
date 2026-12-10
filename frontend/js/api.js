// =====================================================================
// API klijent + čuvanje prijave
// =====================================================================

// Ako je frontend otvoren preko backend-a (http://localhost:5080) koristi isti origin,
// u suprotnom (npr. Live Server ili file://) gađa backend na portu 5080.
const API_BASE = window.MINDCARE_API_BASE
  || (location.port === "5080" ? "" : "http://localhost:5080");

const Auth = {
  get token() { return localStorage.getItem("mc_token") || localStorage.getItem("mc_t_token"); },
  get user() {
    try {
      const user = JSON.parse(localStorage.getItem("mc_user") || localStorage.getItem("mc_t_user"));
      return user && !user.role && localStorage.getItem("mc_t_user") ? { ...user, role: "psychotherapist" } : user;
    } catch { return null; }
  },
  save({ token, user }) {
    localStorage.removeItem("mc_t_token");
    localStorage.removeItem("mc_t_user");
    localStorage.setItem("mc_token", token);
    localStorage.setItem("mc_user", JSON.stringify(user));
  },
  clear() {
    localStorage.removeItem("mc_token");
    localStorage.removeItem("mc_user");
    localStorage.removeItem("mc_t_token");
    localStorage.removeItem("mc_t_user");
  },
  logout() {
    Auth.clear();
    location.href = "index.html";
  },
  /** Preusmerava na login ako korisnik nije prijavljen ili nema odgovarajuću ulogu. */
  require(role) {
    const u = Auth.user;
    if (!Auth.token || !u) { location.replace("index.html"); return null; }
    if (role && u.role !== role) {
      location.replace(u.role === "psychotherapist" ? "therapist/home.html" : "home.html");
      return null;
    }
    return u;
  },
  homeFor(user) { return user.role === "psychotherapist" ? "therapist/home.html" : "home.html"; }
};

class ApiError extends Error {
  constructor(message, status, errors) {
    super(message);
    this.status = status;
    this.errors = errors || {};
  }
}

async function api(path, { method = "GET", body, keepalive = false } = {}) {
  const headers = { "Accept": "application/json" };
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (Auth.token) headers["Authorization"] = `Bearer ${Auth.token}`;

  let res;
  try {
    res = await fetch(API_BASE + path, {
      method, headers, keepalive,
      body: body !== undefined ? JSON.stringify(body) : undefined
    });
  } catch {
    throw new ApiError("The server is unavailable. Is the backend running?", 0);
  }

  if (res.status === 401 && Auth.token && !path.startsWith("/api/auth/")) {
    Auth.clear();
    location.replace("index.html");
    throw new ApiError("Your session has expired.", 401);
  }

  if (res.status === 204) return null;

  const data = await res.json().catch(() => null);
  if (!res.ok) {
    const msg = data?.detail || data?.title || `Error (${res.status})`;
    throw new ApiError(msg, res.status, data?.errors);
  }
  return data;
}
