// =====================================================================
// Notebook u stilu Jupyter-a (ćelije), zajednički za:
//   - stranicu započete sesije (uživo, automatsko čuvanje)
//   - pregled i izmenu završene sesije (dugmad Sačuvaj / Otkaži)
//
// Tipovi ćelija:
//   section    - sekcija šablona beleški (SOAP...)       -> terapeut piše
//   transcript - šta je rečeno (pacijent / terapeut)     -> SAMO ZA ČITANJE
//   bot        - odgovor AI asistenta u mobilnoj app     -> SAMO ZA ČITANJE
//   ai         - mišljenje AI modela o emocijama         -> SAMO ZA ČITANJE
//   comment    - komentar terapeuta ispod transkripta / AI ćelije -> terapeut piše
//
// Ključ ćelije (key) je ujedno i "anchor" za komentare: "c:12", "m:5", "i:7".
// =====================================================================

class Notebook {
  constructor(root, { hints = {}, onChange = () => {}, transcriptLabel = "Transkript sesije", emptyText = "" } = {}) {
    this.root = root;
    this.hints = hints;
    this.onChange = onChange;
    this.cells = [];
    this.dirtySections = new Set();
    this.updated = new Set();
    this.deleted = new Set();
    this.newSeq = 0;

    root.classList.add("nb");
    root.innerHTML = "";
    this.sectionsEl = document.createElement("div");
    this.sectionsEl.className = "nb-list";
    this.transcriptHead = this.divider(transcriptLabel);
    this.transcriptEl = document.createElement("div");
    this.transcriptEl.className = "nb-list";
    this.emptyEl = document.createElement("div");
    this.emptyEl.className = "nb-empty";
    this.emptyEl.textContent = emptyText;
    this.interimEl = null;
    root.append(this.sectionsEl, this.transcriptHead, this.transcriptEl, this.emptyEl);
  }

  // ------------------------------------------------------------------
  // Mapiranje podataka sa servera u ćelije
  // ------------------------------------------------------------------
  static fromLive(cells) {
    return cells.map(c => ({
      key: `c:${c.id}`, id: c.id, type: c.cellType,
      anchor: c.cellType === "comment" ? `c:${c.anchorCellId}` : null,
      title: c.title, sectionKey: c.sectionKey, content: c.content, speaker: c.speaker,
      offsetSeconds: c.offsetSeconds, createdAt: c.createdAt,
      mood: c.cellType === "ai" ? { label: c.moodLabel, score: c.moodScore, emotions: c.emotions || [], risk: c.riskLevel, model: c.modelName } : null,
      canComment: c.cellType === "transcript" || c.cellType === "ai"
    }));
  }

  static fromAi({ messages, insights, comments }) {
    const byMessage = new Map();
    for (const i of insights) {
      if (!byMessage.has(i.messageId)) byMessage.set(i.messageId, []);
      byMessage.get(i.messageId).push(i);
    }
    const insightCell = i => ({
      key: `i:${i.id}`, id: i.id, type: "ai", content: i.observation, createdAt: i.createdAt, canComment: true,
      mood: { label: i.moodLabel, score: i.moodScore, emotions: i.emotions, risk: i.riskLevel, model: i.modelName, tips: i.suggestedTips }
    });

    const cells = [];
    for (const m of messages) {
      if (m.sender === "user") {
        cells.push({ key: `m:${m.id}`, id: m.id, type: "transcript", speaker: "patient", content: m.content,
          createdAt: m.createdAt, voice: m.inputType === "voice", canComment: true });
        for (const i of byMessage.get(m.id) || []) cells.push(insightCell(i));
      } else {
        cells.push({ key: `m:${m.id}`, id: m.id, type: "bot", content: m.content, createdAt: m.createdAt, canComment: false });
      }
    }
    for (const i of byMessage.get(null) || []) cells.push(insightCell(i));
    for (const c of comments) {
      cells.push({ key: `k:${c.id}`, id: c.id, type: "comment", content: c.content, createdAt: c.createdAt,
        anchor: c.messageId ? `m:${c.messageId}` : `i:${c.insightId}` });
    }
    return cells;
  }

  // ------------------------------------------------------------------
  // Prikaz
  // ------------------------------------------------------------------
  setCells(cells) {
    this.cells = [];
    this.sectionsEl.innerHTML = "";
    this.transcriptEl.innerHTML = "";
    this.dirtySections.clear(); this.updated.clear(); this.deleted.clear();
    const sections = cells.filter(c => c.type === "section");
    if (sections.length) this.sectionsEl.appendChild(this.divider("Beleške terapeuta"));
    this.appendCells(cells, { scroll: false });
  }

  appendCells(cells, { scroll = true } = {}) {
    const nearBottom = this.isNearBottom();
    // Prvo glavne ćelije, pa komentari (da bi njihovo "sidro" već postojalo)
    for (const c of cells.filter(c => c.type !== "comment")) this.renderMain(c);
    for (const c of cells.filter(c => c.type === "comment")) this.renderComment(c);
    this.updateEmpty();
    if (scroll && nearBottom) this.scrollToEnd();
  }

  renderMain(c) {
    this.cells.push(c);
    const group = document.createElement("div");
    group.className = "nb-group";
    group.dataset.key = c.key;
    group.appendChild(this.cellEl(c));

    const comments = document.createElement("div");
    comments.className = "nb-list comments";
    group.appendChild(comments);

    if (c.canComment) {
      const add = document.createElement("button");
      add.type = "button";
      add.className = "add-comment";
      add.textContent = "+ Dodaj komentar";
      add.addEventListener("click", () => this.addComment(c.key));
      group.appendChild(add);
    }

    (c.type === "section" ? this.sectionsEl : this.transcriptEl).appendChild(group);
    // Interim (tekst koji se upravo izgovara) uvek ostaje na kraju
    if (this.interimEl) this.transcriptEl.appendChild(this.interimEl);
  }

  renderComment(c) {
    const group = this.root.querySelector(`.nb-group[data-key="${CSS.escape(c.anchor)}"] .comments`);
    if (!group) return;
    this.cells.push(c);
    const el = this.cellEl(c);
    group.appendChild(el);
    return el;
  }

  cellEl(c) {
    const cell = document.createElement("div");
    const readOnly = c.type === "transcript" || c.type === "ai" || c.type === "bot";
    cell.className = `nb-cell ${c.type} ${c.speaker || ""} ${readOnly ? "readonly" : ""}`;
    cell.dataset.key = c.key;

    const gutter = document.createElement("div");
    gutter.className = "nb-gutter";
    gutter.textContent = this.gutterLabel(c);

    const box = document.createElement("div");
    box.className = "nb-box";
    const head = document.createElement("div");
    head.className = "nb-head";
    head.innerHTML = `<span>${this.headLabel(c)}</span><span class="spacer"></span>`;
    box.appendChild(head);

    if (readOnly) {
      head.insertAdjacentHTML("beforeend", `<span class="lock" title="Transkript i AI komentari se ne mogu menjati">${Icons.lock} samo za čitanje</span>`);
      const body = document.createElement("div");
      body.className = "nb-body";
      body.appendChild(document.createTextNode(c.content));
      box.appendChild(body);
    } else {
      const ta = document.createElement("textarea");
      ta.value = c.content || "";
      ta.placeholder = c.type === "section"
        ? (this.hints[c.sectionKey] || "Unesite beleške...")
        : "Vaš komentar...";
      ta.setAttribute("aria-label", c.type === "section" ? c.title : "Komentar terapeuta");
      ta.addEventListener("input", () => { this.autoGrow(ta); this.edit(c, ta.value); });
      box.appendChild(ta);
      requestAnimationFrame(() => this.autoGrow(ta));

      if (c.type === "comment") {
        const del = document.createElement("button");
        del.type = "button";
        del.className = "del-btn";
        del.title = "Obriši komentar";
        del.innerHTML = Icons.trash;
        del.addEventListener("click", () => this.removeComment(c, cell));
        head.appendChild(del);
      }
    }

    cell.append(gutter, box);
    return cell;
  }

  gutterLabel(c) {
    switch (c.type) {
      case "section": return `[${c.sectionKey?.length <= 2 ? c.sectionKey : "§"}]`;
      case "transcript":
        return c.offsetSeconds != null ? `[${Fmt.clock(c.offsetSeconds)}]` : `[${Fmt.time(c.createdAt)}]`;
      case "bot": return `[${Fmt.time(c.createdAt)}]`;
      case "ai": return "[AI]";
      default: return "[✎]";
    }
  }

  headLabel(c) {
    switch (c.type) {
      case "section": return escapeHtml(c.title);
      case "transcript": return (c.speaker === "therapist" ? "Terapeut" : "Pacijent") + (c.voice ? " · 🎙️ glas" : "");
      case "bot": return "AI asistent (mobilna aplikacija)";
      case "ai": return "AI analiza emocija";
      default: return "Komentar terapeuta";
    }
  }

  divider(text) {
    const d = document.createElement("div");
    d.className = "nb-divider";
    d.textContent = text;
    return d;
  }

  updateEmpty() {
    const hasTranscript = this.cells.some(c => c.type !== "section" && c.type !== "comment");
    this.emptyEl.classList.toggle("hidden", hasTranscript || !!this.interimEl || !this.emptyEl.textContent);
  }

  autoGrow(ta) {
    ta.style.height = "auto";
    ta.style.height = ta.scrollHeight + "px";
  }

  isNearBottom() {
    const s = this.root.closest(".live-notebook") || document.scrollingElement;
    return s.scrollHeight - s.scrollTop - s.clientHeight < 160;
  }

  scrollToEnd() {
    const s = this.root.closest(".live-notebook") || document.scrollingElement;
    s.scrollTo({ top: s.scrollHeight, behavior: "smooth" });
  }

  /** Tekst koji se upravo izgovara (još nije konačan). null = ukloni. */
  setInterim(text, speaker) {
    if (!text) { this.interimEl?.remove(); this.interimEl = null; this.updateEmpty(); return; }
    if (!this.interimEl) {
      this.interimEl = this.cellEl({ key: "interim", type: "transcript", speaker, content: "" });
      this.interimEl.classList.add("interim");
      this.interimEl.querySelector(".lock").textContent = "snima se...";
      this.transcriptEl.appendChild(this.interimEl);
    }
    this.interimEl.className = `nb-cell transcript ${speaker} readonly interim`;
    this.interimEl.querySelector(".nb-head span").textContent = speaker === "therapist" ? "Terapeut" : "Pacijent";
    this.interimEl.querySelector(".nb-body").textContent = text;
    this.updateEmpty();
    if (this.isNearBottom()) this.scrollToEnd();
  }

  // ------------------------------------------------------------------
  // Izmene
  // ------------------------------------------------------------------
  addComment(anchorKey) {
    const c = { key: `new:${++this.newSeq}`, id: null, type: "comment", anchor: anchorKey, content: "", createdAt: new Date() };
    const el = this.renderComment(c);
    el?.querySelector("textarea").focus();
  }

  edit(c, value) {
    c.content = value;
    if (c.type === "section") this.dirtySections.add(c.id);
    else if (c.id != null) this.updated.add(c.id);
    this.onChange();
  }

  removeComment(c, el) {
    if (c.content.trim() && !confirm("Obrisati ovaj komentar?")) return;
    el.remove();
    this.cells = this.cells.filter(x => x !== c);
    if (c.id != null) { this.deleted.add(c.id); this.updated.delete(c.id); }
    c.removed = true;
    this.onChange();
  }

  hasChanges() {
    return this.dirtySections.size > 0 || this.updated.size > 0 || this.deleted.size > 0
      || this.cells.some(c => c.type === "comment" && c.id == null && c.content.trim());
  }

  /** Snimak izmena za slanje na server (NotebookChanges na backendu). */
  getChanges() {
    const byId = id => this.cells.find(c => c.id === id && (c.type === "section" || c.type === "comment"));
    return {
      sections: [...this.dirtySections].map(id => ({ id, content: byId(id)?.content ?? "" })),
      create: this.cells.filter(c => c.type === "comment" && c.id == null && c.content.trim())
        .map(c => ({ clientKey: c.key, anchor: c.anchor, content: c.content })),
      update: [...this.updated].map(id => ({ id, content: this.cells.find(c => c.type === "comment" && c.id === id)?.content ?? "" })),
      delete: [...this.deleted]
    };
  }

  isEmpty(ch) {
    return !ch.sections.length && !ch.create.length && !ch.update.length && !ch.delete.length;
  }

  /** Posle uspešnog čuvanja: dodeli id-jeve novim komentarima i očisti ono što se nije menjalo u međuvremenu. */
  applySaved(snapshot, result, removedNew = []) {
    for (const s of snapshot.sections) {
      const cell = this.cells.find(c => c.type === "section" && c.id === s.id);
      if (!cell || cell.content === s.content) this.dirtySections.delete(s.id);
    }
    for (const r of result?.created || []) {
      const sent = snapshot.create.find(x => x.clientKey === r.clientKey);
      const cell = this.cells.find(c => c.key === r.clientKey);
      if (!cell) { this.deleted.add(r.id); continue; } // obrisan dok je čuvanje trajalo
      cell.id = r.id;
      if (cell.content !== sent?.content) this.updated.add(r.id);
    }
    for (const u of snapshot.update) {
      const cell = this.cells.find(c => c.type === "comment" && c.id === u.id);
      if (!cell || cell.content === u.content) this.updated.delete(u.id);
    }
    for (const d of snapshot.delete) this.deleted.delete(d);
  }
}
