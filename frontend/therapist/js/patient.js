// =====================================================================
// Karton pacijenta: podaci, staratelj (maloletni), Sesije (filteri), Trendovi,
// dugme "Započni sesiju" -> kartica "Nova sesija" na zamućenoj pozadini.
// =====================================================================

(async () => {
  if (!PortalAuth.require()) return;
  mountTopbar();

  const patientId = Number(new URLSearchParams(location.search).get("id"));
  if (!patientId) { location.replace("search.html"); return; }

  const back = document.getElementById("backLink");
  back.innerHTML = `${Icons.back} Back to search`;
  back.addEventListener("click", e => {
    // Vrati se na istu pretragu ako je pacijent otvoren iz nje
    if (document.referrer.includes("/search.html")) { e.preventDefault(); history.back(); }
  });
  document.getElementById("startBtn").innerHTML = `${Icons.play} Start session`;

  let patient, sessions = [], templates = [];
  const filters = { kind: "all", from: "", to: "", tmpl: "" };

  try {
    [patient, sessions, templates] = await Promise.all([
      api(`/api/therapist/patients/${patientId}`),
      api(`/api/therapist/patients/${patientId}/sessions`),
      loadTemplates()
    ]);
  } catch (err) {
    document.getElementById("patientCard").innerHTML =
      `<div class="alert alert-error">${err.status === 404 ? "Patient not found." : escapeHtml(err.message)}</div>`;
    return;
  }

  document.title = `${patient.firstName} ${patient.lastName} - Chart`;
  renderPatient();
  fillTemplateFilter();
  renderSessions();

  // ------------------------------------------------------------------
  // Podaci o pacijentu + staratelj
  // ------------------------------------------------------------------
  function renderPatient() {
    const p = patient;
    const card = document.getElementById("patientCard");
    card.innerHTML = `
      <div class="chart-head">
        <span class="avatar lg">${escapeHtml(Fmt.initials(p.firstName, p.lastName))}</span>
        <div>
          <h1>${escapeHtml(p.firstName)} ${escapeHtml(p.lastName)}</h1>
          <div class="chips">
            <span class="badge none">${p.age} years old</span>
            ${p.isMinor ? `<span class="badge medium">Minor</span>` : ""}
            ${p.hasAppAccount
              ? `<span class="badge low">Uses the mobile app</span>`
              : `<span class="badge none" title="AI sessions appear once the patient registers in the app with this email">No app account</span>`}
          </div>
        </div>
      </div>
      <dl class="info-grid">
        <div><dt>First name</dt><dd>${escapeHtml(p.firstName)}</dd></div>
        <div><dt>Last name</dt><dd>${escapeHtml(p.lastName)}</dd></div>
        <div><dt>Email</dt><dd>${escapeHtml(p.email)}</dd></div>
        <div><dt>Phone number</dt><dd>${escapeHtml(p.phone || "-")}</dd></div>
        <div><dt>Date of birth</dt><dd>${Fmt.date(p.dateOfBirth)}</dd></div>
        <div><dt>Gender</dt><dd>${Labels.gender[p.gender] || "-"}</dd></div>
        <div><dt>Patient since</dt><dd>${Fmt.date(p.createdAt)}</dd></div>
        <div><dt>Number of sessions</dt><dd>${sessions.length}</dd></div>
      </dl>`;

    if (p.isMinor) {
      const g = p.guardian;
      const wrap = document.createElement("div");
      wrap.innerHTML = `
        <button class="collapse-toggle" type="button" aria-expanded="false" aria-controls="guardianBody">
          <span class="arrow">${Icons.chevron}</span> Guardian details
        </button>
        <div class="collapse-body hidden" id="guardianBody">
          ${g ? `<dl class="info-grid">
              <div><dt>First name</dt><dd>${escapeHtml(g.firstName)}</dd></div>
              <div><dt>Last name</dt><dd>${escapeHtml(g.lastName)}</dd></div>
              <div><dt>Phone number</dt><dd>${escapeHtml(g.phone)}</dd></div>
            </dl>` : `<span class="muted">No guardian details entered.</span>`}
        </div>`;
      const toggle = wrap.querySelector(".collapse-toggle");
      const body = wrap.querySelector(".collapse-body");
      toggle.addEventListener("click", () => {
        const open = toggle.getAttribute("aria-expanded") !== "true";
        toggle.setAttribute("aria-expanded", open);
        body.classList.toggle("hidden", !open);
      });
      card.appendChild(wrap);
    }
  }

  // ------------------------------------------------------------------
  // Kartice
  // ------------------------------------------------------------------
  let trendsLoaded = false;
  document.querySelectorAll(".tabbar .tab").forEach(tab => tab.addEventListener("click", () => {
    document.querySelectorAll(".tabbar .tab").forEach(t => {
      t.classList.toggle("active", t === tab);
      t.setAttribute("aria-selected", t === tab);
    });
    const name = tab.dataset.tab;
    document.getElementById("tab-sessions").classList.toggle("hidden", name !== "sessions");
    document.getElementById("tab-trends").classList.toggle("hidden", name !== "trends");
    if (name === "trends" && !trendsLoaded) { trendsLoaded = true; loadTrends(); }
  }));

  // ------------------------------------------------------------------
  // Sesije + filteri (tip, datum, tip beleški)
  // ------------------------------------------------------------------

  function fillTemplateFilter() {
    const sel = document.getElementById("tmplFilter");
    for (const t of templates) sel.add(new Option(`${t.name} - ${t.description}`, t.code));
    sel.add(new Option("AI check-in (mobile app)", "AI_CHECKIN"));
  }

  document.querySelectorAll("#kindFilter button").forEach(b => b.addEventListener("click", () => {
    filters.kind = b.dataset.value;
    document.querySelectorAll("#kindFilter button").forEach(x => x.classList.toggle("active", x === b));
    renderSessions();
  }));
  document.getElementById("fromDate").addEventListener("input", e => { filters.from = e.target.value; renderSessions(); });
  document.getElementById("toDate").addEventListener("input", e => { filters.to = e.target.value; renderSessions(); });
  document.getElementById("tmplFilter").addEventListener("change", e => { filters.tmpl = e.target.value; renderSessions(); });
  document.getElementById("resetFilters").addEventListener("click", () => {
    Object.assign(filters, { kind: "all", from: "", to: "", tmpl: "" });
    document.getElementById("fromDate").value = "";
    document.getElementById("toDate").value = "";
    document.getElementById("tmplFilter").value = "";
    document.querySelectorAll("#kindFilter button").forEach(x => x.classList.toggle("active", x.dataset.value === "all"));
    renderSessions();
  });

  function renderSessions() {
    const list = document.getElementById("sessionList");
    const filtered = sessions.filter(s => {
      const day = Fmt.isoDate(s.startedAt);
      return (filters.kind === "all" || s.kind === filters.kind)
        && (!filters.from || day >= filters.from)
        && (!filters.to || day <= filters.to)
        && (!filters.tmpl || s.noteTemplate === filters.tmpl);
    });

    list.innerHTML = "";
    if (!filtered.length) {
      list.innerHTML = `<div class="empty session-empty">
        <span class="session-empty-icon" aria-hidden="true">
          <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
            <circle cx="10.8" cy="10.8" r="6.8"></circle>
            <path d="m16 16 4.5 4.5"></path>
          </svg>
        </span>
        <span>${sessions.length
          ? "No sessions match the filters."
          : "This patient has no sessions yet. Start the first session with the button on the right."}</span>
      </div>`;
      return;
    }

    for (const s of filtered) {
      const row = document.createElement("button");
      row.type = "button";
      row.className = `session-row ${s.kind}`;
      const inProgress = s.kind === "live" && s.status === "in_progress";
      row.innerHTML = `
        <span class="stripe"></span>
        <span style="min-width:0">
          <div class="title"></div>
          <div class="sub">
            <span class="kind-chip ${s.kind}">${Labels.kind[s.kind]}</span>
            <span class="tmpl-chip">${escapeHtml(Labels.template(s.noteTemplate))}</span>
            ${inProgress ? `<span class="status-chip">In progress</span>` : ""}
            ${riskBadge(s.aiRiskLevel)}
          </div>
        </span>
        <span><div class="cell-label">Start</div><div class="cell-value">${Fmt.dateTime(s.startedAt)}</div></span>
        <span><div class="cell-label">End</div><div class="cell-value">${inProgress ? "-" : Fmt.dateTime(s.endedAt)}</div></span>
        <span><div class="cell-label">Duration</div><div class="cell-value">${inProgress ? "in progress" : Fmt.duration(s.durationMinutes)}</div></span>
        <span><div class="cell-label">Mood</div><div class="cell-value">${s.aiMoodScore != null ? `${s.aiMoodScore}/10` : "-"}</div></span>
        <span class="chev muted">${Icons.chevron}</span>`;
      row.querySelector(".title").textContent = s.title;
      row.addEventListener("click", () => {
        location.href = inProgress
          ? `live-session.html?id=${s.id}`
          : `notebook.html?kind=${s.kind}&id=${s.id}`;
      });
      list.appendChild(row);
    }
  }

  // ------------------------------------------------------------------
  // Trendovi
  // ------------------------------------------------------------------
  async function loadTrends() {
    const box = document.getElementById("tab-trends");
    box.innerHTML = `<p class="muted">Loading...</p>`;
    try {
      const t = await api(`/api/therapist/patients/${patientId}/trends`);
      box.innerHTML = `
        <p class="page-sub" style="margin-bottom:12px">Voice metrics are computed from short audio segments of the patient and summarized per session. They describe the recorded signal and do not determine emotions or clinical state; loudness and pitch also depend on the microphone, environment, and speaking style.</p>
        <div class="params">${t.parameters.map(p => `
          <div class="param ${p.available ? "" : "off"}">
            <b>${escapeHtml(p.name)}</b>
            <p>${escapeHtml(p.description)}</p>
            ${p.available ? `<span class="badge low">Available</span>` : `<span class="badge none">Awaiting AI model</span>`}
          </div>`).join("")}
        </div>
        <div class="voice-trend-grid">
          <div class="panel trend-card"><h3>Voice pitch</h3><p class="hint">Average of the median fundamental frequency across session segments (Hz); only reliably detected frames are counted.</p><div id="pitchChart"></div></div>
          <div class="panel trend-card"><h3>Pitch variability</h3><p class="hint">Average range between the 5th and 95th percentile of the estimated voice pitch in segments (Hz).</p><div id="pitchRangeChart"></div></div>
          <div class="panel trend-card"><h3>Audio signal level</h3><p class="hint">Average RMS level per segment (dBFS); not a standardized loudness measure.</p><div id="loudnessChart"></div></div>
          <div class="panel trend-card"><h3>Speech activity</h3><p class="hint">Share of the segment above the silence threshold (%).</p><div id="activityChart"></div></div>
          <div class="panel trend-card"><h3>Pauses</h3><p class="hint">Number of pauses of at least 250 ms per minute, and percentage of segment duration.</p><div id="pausesChart"></div></div>
        </div>
        <div class="trend-grid">
          <div class="panel trend-card">
            <h3>Mood over time</h3>
            <p class="hint">AI model estimate per session (1 = very poor, 10 = excellent).</p>
            <div id="moodChart"></div>
          </div>
          <div style="display:flex; flex-direction:column; gap:20px">
            <div class="panel trend-card">
              <h3>Risk level by session</h3>
              <p class="hint">Number of sessions by highest detected risk level.</p>
              <div class="risk-tiles">
                <div class="risk-tile low"><div class="num">${t.risk.low}</div>${riskBadge("low")}</div>
                <div class="risk-tile medium"><div class="num">${t.risk.medium}</div>${riskBadge("medium")}</div>
                <div class="risk-tile high"><div class="num">${t.risk.high}</div>${riskBadge("high")}</div>
              </div>
            </div>
            <div class="panel trend-card">
              <h3>Emotion frequency</h3>
              <p class="hint">How many times the AI detected each emotion.</p>
              <div id="emotionChart"></div>
            </div>
          </div>
        </div>`;
      Charts.metricLine(document.getElementById("pitchChart"), t.voice, "pitchMedianHz", "Hz", 1);
      Charts.metricLine(document.getElementById("pitchRangeChart"), t.voice, "pitchRangeHz", "Hz", 1);
      Charts.metricLine(document.getElementById("loudnessChart"), t.voice, "rmsDbfs", "dBFS", 1);
      Charts.metricLine(document.getElementById("activityChart"), t.voice, "speechActivityPercent", "%", 1);
      Charts.metricLine(document.getElementById("pausesChart"), t.voice, "pauseCountPerMinute", "/min", 1, "pauseDurationPercent");
      Charts.moodLine(document.getElementById("moodChart"), t.mood);
      Charts.bars(document.getElementById("emotionChart"), t.emotions);
    } catch (err) {
      box.innerHTML = `<div class="alert alert-error">${escapeHtml(err.message)}</div>`;
    }
  }

  // ------------------------------------------------------------------
  // "Započni sesiju" -> kartica "Nova sesija"
  // ------------------------------------------------------------------
  document.getElementById("startBtn").addEventListener("click", openNewSession);

  function openNewSession() {
    const now = new Date();
    const { el, close } = openModal(`
      <h2>New session</h2>
      <form id="newSession" novalidate>
        <div class="field">
          <label>Patient</label>
          <input class="input" readonly value="${escapeHtml(`${patient.firstName} ${patient.lastName}`)}">
        </div>
        <div class="field">
          <label for="topic">Session topic</label>
          <input class="input" id="topic" name="topic" maxlength="300" placeholder="In one sentence: what is this session about?" required>
          <div class="field-error" data-for="topic"></div>
        </div>
        <div class="field">
          <label for="noteTemplate">Note type</label>
          <select class="input" id="noteTemplate" name="noteTemplate" required>
            <option value="">Choose a note template...</option>
            ${templates.map(t => `<option value="${t.code}">${escapeHtml(t.name)}</option>`).join("")}
          </select>
          <div class="tmpl-desc" id="tmplDesc"></div>
          <div class="field-error" data-for="noteTemplate"></div>
        </div>
        <div class="row2">
          <div class="field">
            <label>Date</label>
            <input class="input" readonly value="${Fmt.date(now)}">
          </div>
          <div class="field">
            <label>Start time</label>
            <input class="input" readonly value="${Fmt.time(now)}">
          </div>
        </div>
        <div class="field">
          <label>Session duration</label>
          <div class="segmented" id="duration" role="group" aria-label="Session duration">
            ${[30, 45, 60, 75, 90].map(m => `<button type="button" data-value="${m}" aria-pressed="false">${m} min</button>`).join("")}
          </div>
          <div class="field-error" data-for="plannedDurationMin"></div>
        </div>
        <div class="modal-actions">
          <button class="btn btn-outline" type="button" id="cancelBtn">Cancel</button>
          <button class="btn btn-primary" type="submit">${Icons.play} Start</button>
        </div>
      </form>`);

    const form = el.querySelector("#newSession");
    let duration = null;
    el.querySelector("#topic").focus();
    el.querySelector("#cancelBtn").addEventListener("click", close);
    el.querySelector("#noteTemplate").addEventListener("change", e => {
      const t = templates.find(x => x.code === e.target.value);
      el.querySelector("#tmplDesc").textContent = t ? `${t.description} · sections: ${t.sections.map(s => s.title).join(", ")}` : "";
    });
    el.querySelectorAll("#duration button").forEach(b => b.addEventListener("click", () => {
      duration = Number(b.dataset.value);
      el.querySelectorAll("#duration button").forEach(x => {
        const selected = x === b;
        x.classList.toggle("active", selected);
        x.setAttribute("aria-pressed", selected);
      });
    }));

    form.addEventListener("submit", async e => {
      e.preventDefault();
      const btn = form.querySelector("button[type=submit]");
      btn.disabled = true;
      try {
        const { id } = await api("/api/therapist/sessions", {
          method: "POST",
          body: { patientId, topic: form.topic.value.trim(), noteTemplate: form.noteTemplate.value, plannedDurationMin: duration ?? 0 }
        });
        location.href = `live-session.html?id=${id}`;
      } catch (err) {
        showFieldErrors(form, err.errors);
        if (!Object.keys(err.errors).length) toast(err.message);
        btn.disabled = false;
      }
    });
  }
})();
