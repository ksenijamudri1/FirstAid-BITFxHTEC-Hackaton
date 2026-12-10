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
  back.innerHTML = `${Icons.back} Nazad na pretragu`;
  back.addEventListener("click", e => {
    // Vrati se na istu pretragu ako je pacijent otvoren iz nje
    if (document.referrer.includes("/search.html")) { e.preventDefault(); history.back(); }
  });
  document.getElementById("startBtn").innerHTML = `${Icons.play} Započni sesiju`;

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
      `<div class="alert alert-error">${err.status === 404 ? "Pacijent nije pronađen." : escapeHtml(err.message)}</div>`;
    return;
  }

  document.title = `${patient.firstName} ${patient.lastName} - Karton`;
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
            <span class="badge none">${p.age} god.</span>
            ${p.isMinor ? `<span class="badge medium">Maloletan</span>` : ""}
            ${p.hasAppAccount
              ? `<span class="badge low">Koristi mobilnu aplikaciju</span>`
              : `<span class="badge none" title="AI sesije se prikazuju kada se pacijent registruje u aplikaciji sa ovim email-om">Nema nalog u aplikaciji</span>`}
          </div>
        </div>
      </div>
      <dl class="info-grid">
        <div><dt>Ime</dt><dd>${escapeHtml(p.firstName)}</dd></div>
        <div><dt>Prezime</dt><dd>${escapeHtml(p.lastName)}</dd></div>
        <div><dt>Email</dt><dd>${escapeHtml(p.email)}</dd></div>
        <div><dt>Broj telefona</dt><dd>${escapeHtml(p.phone || "-")}</dd></div>
        <div><dt>Datum rođenja</dt><dd>${Fmt.date(p.dateOfBirth)}</dd></div>
        <div><dt>Pol</dt><dd>${Labels.gender[p.gender] || "-"}</dd></div>
        <div><dt>U evidenciji od</dt><dd>${Fmt.date(p.createdAt)}</dd></div>
        <div><dt>Broj sesija</dt><dd>${sessions.length}</dd></div>
      </dl>`;

    if (p.isMinor) {
      const g = p.guardian;
      const wrap = document.createElement("div");
      wrap.innerHTML = `
        <button class="collapse-toggle" type="button" aria-expanded="false" aria-controls="guardianBody">
          <span class="arrow">${Icons.chevron}</span> Podaci o staratelju
        </button>
        <div class="collapse-body hidden" id="guardianBody">
          ${g ? `<dl class="info-grid">
              <div><dt>Ime</dt><dd>${escapeHtml(g.firstName)}</dd></div>
              <div><dt>Prezime</dt><dd>${escapeHtml(g.lastName)}</dd></div>
              <div><dt>Broj telefona</dt><dd>${escapeHtml(g.phone)}</dd></div>
            </dl>` : `<span class="muted">Podaci o staratelju nisu uneti.</span>`}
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
    sel.add(new Option("AI check-in (mobilna aplikacija)", "AI_CHECKIN"));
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
          ? "Nijedna sesija ne odgovara filterima."
          : "Pacijent još nema sesija. Započnite prvu sesiju dugmetom desno."}</span>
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
            ${inProgress ? `<span class="status-chip">U toku</span>` : ""}
            ${riskBadge(s.aiRiskLevel)}
          </div>
        </span>
        <span><div class="cell-label">Početak</div><div class="cell-value">${Fmt.dateTime(s.startedAt)}</div></span>
        <span><div class="cell-label">Završetak</div><div class="cell-value">${inProgress ? "-" : Fmt.dateTime(s.endedAt)}</div></span>
        <span><div class="cell-label">Trajanje</div><div class="cell-value">${inProgress ? "u toku" : Fmt.duration(s.durationMinutes)}</div></span>
        <span><div class="cell-label">Raspoloženje</div><div class="cell-value">${s.aiMoodScore != null ? `${s.aiMoodScore}/10` : "-"}</div></span>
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
    box.innerHTML = `<p class="muted">Učitavanje...</p>`;
    try {
      const t = await api(`/api/therapist/patients/${patientId}/trends`);
      box.innerHTML = `
        <p class="page-sub" style="margin-bottom:12px">Metrike glasa izračunate su iz kratkih audio segmenata pacijenta i sažete po sesiji. One opisuju snimljeni signal, ne utvrđuju emocije niti kliničko stanje; jačina i visina glasa zavise i od mikrofona, okruženja i načina govora.</p>
        <div class="params">${t.parameters.map(p => `
          <div class="param ${p.available ? "" : "off"}">
            <b>${escapeHtml(p.name)}</b>
            <p>${escapeHtml(p.description)}</p>
            ${p.available ? `<span class="badge low">Dostupno</span>` : `<span class="badge none">Čeka AI model</span>`}
          </div>`).join("")}
        </div>
        <div class="voice-trend-grid">
          <div class="panel trend-card"><h3>Visina glasa</h3><p class="hint">Prosek medijane osnovne frekvencije po segmentima sesije (Hz); računaju se pouzdano detektovani okviri.</p><div id="pitchChart"></div></div>
          <div class="panel trend-card"><h3>Promenljivost visine</h3><p class="hint">Prosečan raspon između 5. i 95. percentila procenjene visine glasa u segmentima (Hz).</p><div id="pitchRangeChart"></div></div>
          <div class="panel trend-card"><h3>Nivo audio signala</h3><p class="hint">Prosečan RMS nivo po segmentu (dBFS); nije standardizovana glasnoća.</p><div id="loudnessChart"></div></div>
          <div class="panel trend-card"><h3>Govorna aktivnost</h3><p class="hint">Udeo segmenta iznad praga za tišinu (%).</p><div id="activityChart"></div></div>
          <div class="panel trend-card"><h3>Pauze</h3><p class="hint">Broj pauza od najmanje 250 ms u minuti i procenat trajanja segmenta.</p><div id="pausesChart"></div></div>
        </div>
        <div class="trend-grid">
          <div class="panel trend-card">
            <h3>Raspoloženje kroz vreme</h3>
            <p class="hint">Procena AI modela po sesiji (1 = veoma loše, 10 = odlično).</p>
            <div id="moodChart"></div>
          </div>
          <div style="display:flex; flex-direction:column; gap:20px">
            <div class="panel trend-card">
              <h3>Nivo rizika po sesijama</h3>
              <p class="hint">Broj sesija po najvišem prepoznatom nivou rizika.</p>
              <div class="risk-tiles">
                <div class="risk-tile low"><div class="num">${t.risk.low}</div>${riskBadge("low")}</div>
                <div class="risk-tile medium"><div class="num">${t.risk.medium}</div>${riskBadge("medium")}</div>
                <div class="risk-tile high"><div class="num">${t.risk.high}</div>${riskBadge("high")}</div>
              </div>
            </div>
            <div class="panel trend-card">
              <h3>Učestalost emocija</h3>
              <p class="hint">Koliko puta je AI prepoznao emociju.</p>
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
      <h2>Nova sesija</h2>
      <form id="newSession" novalidate>
        <div class="field">
          <label>Pacijent</label>
          <input class="input" readonly value="${escapeHtml(`${patient.firstName} ${patient.lastName}`)}">
        </div>
        <div class="field">
          <label for="topic">Tema sesije</label>
          <input class="input" id="topic" name="topic" maxlength="300" placeholder="Jednom rečenicom: o čemu je ova sesija?" required>
          <div class="field-error" data-for="topic"></div>
        </div>
        <div class="field">
          <label for="noteTemplate">Tip beleški</label>
          <select class="input" id="noteTemplate" name="noteTemplate" required>
            <option value="">Izaberite šablon beleški...</option>
            ${templates.map(t => `<option value="${t.code}">${escapeHtml(t.name)}</option>`).join("")}
          </select>
          <div class="tmpl-desc" id="tmplDesc"></div>
          <div class="field-error" data-for="noteTemplate"></div>
        </div>
        <div class="row2">
          <div class="field">
            <label>Datum</label>
            <input class="input" readonly value="${Fmt.date(now)}">
          </div>
          <div class="field">
            <label>Vreme početka</label>
            <input class="input" readonly value="${Fmt.time(now)}">
          </div>
        </div>
        <div class="field">
          <label>Trajanje sesije</label>
          <div class="segmented" id="duration" role="group" aria-label="Trajanje sesije">
            ${[30, 45, 60, 75, 90].map(m => `<button type="button" data-value="${m}" aria-pressed="false">${m} min</button>`).join("")}
          </div>
          <div class="field-error" data-for="plannedDurationMin"></div>
        </div>
        <div class="modal-actions">
          <button class="btn btn-outline" type="button" id="cancelBtn">Otkaži</button>
          <button class="btn btn-primary" type="submit">${Icons.play} Pokreni</button>
        </div>
      </form>`);

    const form = el.querySelector("#newSession");
    let duration = null;
    el.querySelector("#topic").focus();
    el.querySelector("#cancelBtn").addEventListener("click", close);
    el.querySelector("#noteTemplate").addEventListener("change", e => {
      const t = templates.find(x => x.code === e.target.value);
      el.querySelector("#tmplDesc").textContent = t ? `${t.description} · sekcije: ${t.sections.map(s => s.title).join(", ")}` : "";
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
