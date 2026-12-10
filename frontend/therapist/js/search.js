// =====================================================================
// Pretraga pacijenata - lista se ažurira uživo dok terapeut kuca
// ("Mar" -> Marko, Marijana; "Mari" -> samo Marijana), paginacija 15/20 po strani.
// =====================================================================

(() => {
  if (!PortalAuth.require()) return;
  mountTopbar("search");

  const input = document.getElementById("q");
  const rows = document.getElementById("rows");
  const empty = document.getElementById("empty");
  const pager = document.getElementById("pager");
  const info = document.getElementById("resultInfo");
  const clearBtn = document.getElementById("clearBtn");
  document.getElementById("searchIcon").innerHTML = Icons.search;

  // Veličina strane prema visini ekrana: 15 na manjim, 20 na većim ekranima
  const pageSize = window.innerHeight >= 900 ? 20 : 15;

  const params = new URLSearchParams(location.search);
  let query = params.get("q") || "";
  let page = Number(params.get("page")) || 1;
  input.value = query;

  let controller = null;
  let debounce = null;

  input.addEventListener("input", () => {
    clearTimeout(debounce);
    debounce = setTimeout(() => { query = input.value.trim(); page = 1; load(); }, 120);
  });
  clearBtn.addEventListener("click", () => { input.value = ""; query = ""; page = 1; load(); input.focus(); });

  async function load() {
    clearBtn.classList.toggle("hidden", !input.value);
    // Pamti pretragu u adresi - povratak iz kartona vraća istu listu
    const url = new URL(location.href);
    url.searchParams.set("q", query);
    url.searchParams.set("page", page);
    history.replaceState(null, "", url);

    // Prekini prethodni zahtev - prikazuje se samo rezultat za poslednji uneti tekst
    controller?.abort();
    controller = new AbortController();
    try {
      const res = await api(`/api/therapist/patients?q=${encodeURIComponent(query)}&page=${page}&pageSize=${pageSize}`,
        { signal: controller.signal });
      render(res);
    } catch (err) {
      if (err.name === "AbortError") return;
      rows.innerHTML = "";
      empty.classList.remove("hidden");
      empty.textContent = err.message;
    }
  }

  function highlight(text) {
    // Označava deo imena koji se poklapa sa unetim tekstom (početak reči)
    if (!query) return escapeHtml(text);
    const q = query.toLowerCase();
    const words = text.split(/(\s+)/);
    return words.map(w => w.toLowerCase().startsWith(q)
      ? `<mark>${escapeHtml(w.slice(0, q.length))}</mark>${escapeHtml(w.slice(q.length))}`
      : escapeHtml(w)).join("");
  }

  function render({ items, total, page: current, pageSize: size }) {
    const pages = Math.max(1, Math.ceil(total / size));
    if (current > pages && total > 0) { page = pages; load(); return; }

    info.textContent = query
      ? `${total} ${total === 1 ? "pacijent odgovara" : "pacijenata odgovara"} pretrazi "${query}"`
      : `Ukupno pacijenata: ${total}`;

    rows.innerHTML = "";
    for (const p of items) {
      const tr = document.createElement("tr");
      tr.tabIndex = 0;
      const full = `${p.firstName} ${p.lastName}`;
      tr.innerHTML = `
        <td><span class="person"><span class="avatar">${escapeHtml(Fmt.initials(p.firstName, p.lastName))}</span>
            <span>${highlight(full)}</span></span></td>
        <td>${escapeHtml(p.email)}</td>
        <td>${Fmt.date(p.dateOfBirth)} <span class="muted">(${Fmt.age(p.dateOfBirth)} god.)</span></td>
        <td>${Labels.gender[p.gender] || "-"}</td>
        <td>${p.sessionCount}</td>
        <td>${p.lastSessionAt ? Fmt.dateTime(p.lastSessionAt) : '<span class="muted">nema</span>'}</td>`;
      const open = () => location.href = `patient.html?id=${p.id}`;
      tr.addEventListener("click", open);
      tr.addEventListener("keydown", e => { if (e.key === "Enter") open(); });
      rows.appendChild(tr);
    }

    empty.classList.toggle("hidden", items.length > 0);
    if (!items.length) {
      empty.innerHTML = query
        ? `<span class="emoji">🔍</span>Nijedan pacijent ne odgovara pretrazi "${escapeHtml(query)}".`
        : `<span class="emoji">🌱</span>Još nemate pacijenata. <a href="add-patient.html">Dodajte prvog pacijenta</a>.`;
    }

    renderPager(current, pages, total, size);
  }

  function renderPager(current, pages, total, size) {
    pager.innerHTML = "";
    if (total === 0) return;
    const from = (current - 1) * size + 1, to = Math.min(current * size, total);
    const left = document.createElement("span");
    left.textContent = `Prikazano ${from}-${to} od ${total}`;

    const nav = document.createElement("div");
    nav.className = "pages";
    const btn = (label, target, { active = false, disabled = false } = {}) => {
      const b = document.createElement("button");
      b.type = "button";
      b.textContent = label;
      b.disabled = disabled;
      if (active) { b.classList.add("active"); b.setAttribute("aria-current", "page"); }
      b.addEventListener("click", () => { page = target; load(); window.scrollTo({ top: 0, behavior: "smooth" }); });
      nav.appendChild(b);
    };

    btn("‹", current - 1, { disabled: current === 1 });
    // Najviše 7 brojeva oko trenutne strane
    const start = Math.max(1, Math.min(current - 3, pages - 6));
    for (let i = start; i <= Math.min(pages, start + 6); i++) btn(String(i), i, { active: i === current });
    btn("›", current + 1, { disabled: current === pages });

    pager.append(left, nav);
  }

  load();
  input.focus();
})();
