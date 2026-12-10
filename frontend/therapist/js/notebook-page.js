// =====================================================================
// Prikaz i izmena sesije (preko celog ekrana) - sesija uživo ili AI chat iz aplikacije.
// Transkript i AI komentari se ne mogu menjati; terapeut dopunjuje beleške šablona
// i dodaje komentare ispod onoga što je rekao pacijent ili ispod AI komentara.
// =====================================================================

(async () => {
  if (!PortalAuth.require()) return;
  mountTopbar();

  const params = new URLSearchParams(location.search);
  const kind = params.get("kind") === "ai" ? "ai" : "live";
  const id = Number(params.get("id"));
  const $ = x => document.getElementById(x);
  const base = kind === "ai" ? `/api/therapist/ai-sessions/${id}` : `/api/therapist/sessions/${id}`;

  let data;
  try {
    data = await api(base);
  } catch (err) {
    $("title").textContent = err.status === 404 ? "Session not found." : err.message;
    return;
  }

  const patient = data.patient;
  const backToChart = () => location.href = `patient.html?id=${patient.id}`;

  // ------------------------------------------------------------------
  // Zaglavlje
  // ------------------------------------------------------------------
  let summary, cells, hints = {};
  if (kind === "live") {
    const s = data.session;
    if (s.status === "in_progress") { location.replace(`live-session.html?id=${id}`); return; }
    hints = Object.fromEntries((data.template?.sections || []).map(x => [x.key, x.hint]));
    $("title").textContent = s.topic;
    $("sub").innerHTML = `
      <span class="kind-chip live">In person</span>
      <span class="tmpl-chip">${escapeHtml(data.template?.name || s.noteTemplate)}</span>
      <span>${escapeHtml(patient.firstName)} ${escapeHtml(patient.lastName)}</span> ·
      <span>${Fmt.dateTime(s.startedAt)} - ${Fmt.time(s.endedAt)}</span> ·
      <span>planned ${s.plannedDurationMin} min</span>`;
    summary = s;
    cells = Notebook.fromLive(data.cells);
  } else {
    const s = data.session;
    $("title").textContent = s.title;
    $("sub").innerHTML = `
      <span class="kind-chip ai">AI chat</span>
      <span class="tmpl-chip">AI check-in</span>
      <span>${escapeHtml(patient.firstName)} ${escapeHtml(patient.lastName)}</span> ·
      <span>${Fmt.dateTime(s.startedAt)} - ${Fmt.time(s.endedAt)}</span>`;
    summary = s;
    cells = Notebook.fromAi(data);
  }
  document.title = `${$("title").textContent} - Session review`;

  if (summary.aiSummary) {
    $("summary").innerHTML = `
      <div class="card summary-card">
        <h3>🧠 AI model summary for the session</h3>
        <p>${escapeHtml(summary.aiSummary)}</p>
        <div class="stats">${riskBadge(summary.aiRiskLevel)}
          ${summary.aiMoodScore != null ? `<span class="badge none">Mood ${summary.aiMoodScore}/10</span>` : ""}</div>
      </div>`;
  }

  // ------------------------------------------------------------------
  // Notebook
  // ------------------------------------------------------------------
  const nb = new Notebook($("notebook"), {
    hints,
    onChange: refreshButtons,
    transcriptLabel: kind === "ai" ? "Conversation with the AI assistant" : "Session transcript",
    emptyText: "This session has no transcript."
  });
  nb.setCells(cells);

  function refreshButtons() {
    const dirty = nb.hasChanges();
    $("saveBtn").disabled = !dirty;
    $("saveState").textContent = dirty ? "Unsaved changes" : "";
  }

  // ------------------------------------------------------------------
  // Sačuvaj / Otkaži
  // ------------------------------------------------------------------
  $("saveBtn").addEventListener("click", async () => {
    const changes = nb.getChanges();
    if (nb.isEmpty(changes)) { refreshButtons(); return; }
    $("saveBtn").disabled = true;
    $("saveState").textContent = "Saving...";
    try {
      const res = await api(`${base}/notebook`, { method: "PUT", body: changes });
      nb.applySaved(changes, res);
      refreshButtons();
      $("saveState").textContent = `Saved ✓ ${Fmt.time(new Date())}`;
    } catch (err) {
      toast(`Save failed: ${err.message}`);
      refreshButtons();
    }
  });

  $("cancelBtn").addEventListener("click", () => {
    if (nb.hasChanges() && !confirm("Discard unsaved changes?")) return;
    window.removeEventListener("beforeunload", warn);
    backToChart();
  });

  const warn = e => { if (nb.hasChanges()) { e.preventDefault(); e.returnValue = ""; } };
  window.addEventListener("beforeunload", warn);

  // Ctrl+S = Sačuvaj
  document.addEventListener("keydown", e => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "s") {
      e.preventDefault();
      if (!$("saveBtn").disabled) $("saveBtn").click();
    }
  });
})();
