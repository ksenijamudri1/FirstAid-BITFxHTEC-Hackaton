// =====================================================================
// Mali SVG grafikoni za karticu "Trendovi" (bez biblioteka).
// Boje tipova sesija (--kind-live / --kind-ai) provereni su validatorom palete.
// =====================================================================

const Charts = (() => {
  const NS = "http://www.w3.org/2000/svg";
  const KIND = {
    live: { color: "var(--kind-live)", label: "Uživo", shape: "circle" },
    ai: { color: "var(--kind-ai)", label: "AI chat", shape: "diamond" }
  };

  function svgEl(tag, attrs = {}) {
    const el = document.createElementNS(NS, tag);
    for (const [k, v] of Object.entries(attrs)) el.setAttribute(k, v);
    return el;
  }

  function tooltip(host) {
    const tip = document.createElement("div");
    tip.className = "viz-tip hidden";
    host.appendChild(tip);
    return {
      show(html, x, y) { tip.innerHTML = html; tip.style.left = x + "px"; tip.style.top = y + "px"; tip.classList.remove("hidden"); },
      hide() { tip.classList.add("hidden"); }
    };
  }

  /** Raspoloženje (1-10) kroz vreme: jedna linija, tačke označene tipom sesije (boja + oblik). */
  function moodLine(host, points) {
    host.innerHTML = "";
    if (!points.length) {
      host.innerHTML = `<div class="empty" style="padding:30px 10px">Još nema analiziranih sesija.</div>`;
      return;
    }
    host.classList.add("viz");

    const W = 640, H = 260, m = { t: 16, r: 34, b: 34, l: 34 };
    const iw = W - m.l - m.r, ih = H - m.t - m.b;
    const times = points.map(p => new Date(p.date).getTime());
    const t0 = Math.min(...times), t1 = Math.max(...times);
    const x = t => points.length === 1 || t1 === t0 ? m.l + iw / 2 : m.l + (t - t0) / (t1 - t0) * iw;
    const y = v => m.t + ih - (v - 1) / 9 * ih;

    const svg = svgEl("svg", { viewBox: `0 0 ${W} ${H}`, role: "img",
      "aria-label": `Raspoloženje po sesijama, ${points.length} tačaka` });

    // Mreža i Y osa (1, 4, 7, 10)
    for (const v of [1, 4, 7, 10]) {
      svg.appendChild(svgEl("line", { x1: m.l, x2: W - m.r, y1: y(v), y2: y(v), class: "gridline" }));
      const lbl = svgEl("text", { x: m.l - 8, y: y(v) + 4, "text-anchor": "end", class: "axis-label" });
      lbl.textContent = v;
      svg.appendChild(lbl);
    }

    // X osa: prvi i poslednji datum
    const dates = [[t0, "start"], [t1, "end"]];
    if (t1 === t0) dates.length = 1;
    for (const [t, anchor] of dates) {
      const lbl = svgEl("text", { x: x(t), y: H - 10, "text-anchor": t1 === t0 ? "middle" : anchor, class: "axis-label" });
      lbl.textContent = t1 - t0 < 2 * 86400000 ? Fmt.dateTime(t) : Fmt.date(t);
      svg.appendChild(lbl);
    }

    // Linija
    const d = points.map((p, i) => `${i ? "L" : "M"}${x(times[i]).toFixed(1)},${y(p.moodScore).toFixed(1)}`).join(" ");
    svg.appendChild(svgEl("path", { d, fill: "none", stroke: "var(--ink-3)", "stroke-width": 2,
      "stroke-linejoin": "round", "stroke-linecap": "round" }));

    // Tačke (oblik + boja po tipu), 2px prsten boje podloge
    points.forEach((p, i) => {
      const cx = x(times[i]), cy = y(p.moodScore), k = KIND[p.kind];
      const mark = k.shape === "circle"
        ? svgEl("circle", { cx, cy, r: 5.5 })
        : svgEl("rect", { x: cx - 5, y: cy - 5, width: 10, height: 10, rx: 1.5, transform: `rotate(45 ${cx} ${cy})` });
      mark.setAttribute("fill", k.color);
      mark.setAttribute("stroke", "var(--surface)");
      mark.setAttribute("stroke-width", 2);
      svg.appendChild(mark);
    });

    // Direktna oznaka samo za poslednju vrednost
    const last = points[points.length - 1];
    const lastLbl = svgEl("text", { x: x(times[times.length - 1]) + 10, y: y(last.moodScore) + 4, class: "val-label" });
    lastLbl.textContent = last.moodScore;
    svg.appendChild(lastLbl);

    // Hover: najbliža tačka po X osi
    const cross = svgEl("line", { y1: m.t, y2: m.t + ih, stroke: "var(--ink-3)", "stroke-width": 1,
      "stroke-dasharray": "3 3", visibility: "hidden" });
    svg.appendChild(cross);
    const hit = svgEl("rect", { x: m.l - 10, y: 0, width: iw + 20, height: H, fill: "transparent" });
    svg.appendChild(hit);
    host.appendChild(svg);
    const tip = tooltip(host);

    hit.addEventListener("mousemove", e => {
      const rect = svg.getBoundingClientRect();
      const mx = (e.clientX - rect.left) / rect.width * W;
      let best = 0;
      times.forEach((t, i) => { if (Math.abs(x(t) - mx) < Math.abs(x(times[best]) - mx)) best = i; });
      const p = points[best], px = x(times[best]);
      cross.setAttribute("x1", px); cross.setAttribute("x2", px); cross.setAttribute("visibility", "visible");
      tip.show(`<b>${Fmt.dateTime(p.date)}</b><br><i style="background:${KIND[p.kind].color}"></i>${KIND[p.kind].label}
        · raspoloženje <b>${p.moodScore}/10</b>${p.riskLevel ? `<br>${Labels.risk[p.riskLevel]}` : ""}`,
        px / W * rect.width, y(p.moodScore) / H * rect.height);
    });
    hit.addEventListener("mouseleave", () => { cross.setAttribute("visibility", "hidden"); tip.hide(); });

    // Legenda (2 tipa) + tabelarni prikaz
    const legend = document.createElement("div");
    legend.className = "legend";
    legend.style.margin = "8px 0 0";
    legend.innerHTML = `
      <span><svg width="12" height="12" style="vertical-align:-1px;margin-right:6px"><circle cx="6" cy="6" r="5" fill="var(--kind-live)"/></svg>Sesija uživo</span>
      <span><svg width="12" height="12" style="vertical-align:-1px;margin-right:6px"><rect x="2" y="2" width="8" height="8" transform="rotate(45 6 6)" fill="var(--kind-ai)"/></svg>AI chat</span>`;
    host.appendChild(legend);

    const details = document.createElement("details");
    details.className = "table-toggle";
    details.innerHTML = `<summary>Prikaži kao tabelu</summary>
      <table class="mini-table"><thead><tr><th>Datum</th><th>Tip</th><th>Raspoloženje</th><th>Rizik</th></tr></thead>
      <tbody>${points.map(p => `<tr><td>${Fmt.dateTime(p.date)}</td><td>${KIND[p.kind].label}</td>
        <td>${p.moodScore}/10</td><td>${p.riskLevel ? Labels.risk[p.riskLevel] : "-"}</td></tr>`).join("")}</tbody></table>`;
    host.appendChild(details);
  }

  /** Horizontalni stubići (jedna serija, jedna boja). */
  function bars(host, counts) {
    host.innerHTML = "";
    const entries = Object.entries(counts).slice(0, 8);
    if (!entries.length) {
      host.innerHTML = `<div class="empty" style="padding:20px 10px">Još nema prepoznatih emocija.</div>`;
      return;
    }
    host.classList.add("viz");
    const max = Math.max(...entries.map(([, v]) => v));
    const rowH = 30, labelW = 96, W = 360, H = entries.length * rowH;
    const iw = W - labelW - 34;
    const svg = svgEl("svg", { viewBox: `0 0 ${W} ${H}`, role: "img", "aria-label": "Učestalost emocija" });
    const tip = tooltip(host);

    entries.forEach(([name, v], i) => {
      const yy = i * rowH;
      const lbl = svgEl("text", { x: labelW - 10, y: yy + rowH / 2 + 4, "text-anchor": "end", class: "axis-label" });
      lbl.textContent = name;
      svg.appendChild(lbl);

      const w = Math.max(4, v / max * iw);
      // Zaobljen samo kraj sa podatkom (desno), ravno uz osnovu
      const h = 14, y0 = yy + (rowH - h) / 2, r = 4;
      const path = `M${labelW},${y0} H${labelW + w - r} Q${labelW + w},${y0} ${labelW + w},${y0 + r}
        V${y0 + h - r} Q${labelW + w},${y0 + h} ${labelW + w - r},${y0 + h} H${labelW} Z`;
      const bar = svgEl("path", { d: path, fill: "var(--primary)" });
      svg.appendChild(bar);

      const val = svgEl("text", { x: labelW + w + 6, y: yy + rowH / 2 + 4, class: "val-label" });
      val.textContent = v;
      svg.appendChild(val);

      const hit = svgEl("rect", { x: 0, y: yy, width: W, height: rowH, fill: "transparent" });
      hit.addEventListener("mousemove", () => {
        const rect = svg.getBoundingClientRect();
        tip.show(`<b>${escapeHtml(name)}</b>: ${v}×`, (labelW + w) / W * rect.width, y0 / H * rect.height);
      });
      hit.addEventListener("mouseleave", tip.hide);
      svg.appendChild(hit);
    });
    host.appendChild(svg);
  }

  function metricLine(host, points, key, unit, decimals = 1, secondaryKey = null) {
    host.innerHTML = "";
    const valid = (points || []).filter(point => Number.isFinite(point[key]));
    if (!valid.length) {
      host.innerHTML = `<div class="empty" style="padding:20px 10px">Još nema audio merenja.</div>`;
      return;
    }

    host.classList.add("viz");
    const W = 480, H = 190, margin = { top: 16, right: 24, bottom: 34, left: 48 };
    const innerWidth = W - margin.left - margin.right, innerHeight = H - margin.top - margin.bottom;
    const times = valid.map(point => new Date(point.date).getTime());
    const firstTime = Math.min(...times), lastTime = Math.max(...times);
    const values = valid.map(point => point[key]);
    let minValue = Math.min(...values), maxValue = Math.max(...values);
    if (minValue === maxValue) { minValue -= 0.5; maxValue += 0.5; }
    const x = time => valid.length === 1 || firstTime === lastTime
      ? margin.left + innerWidth / 2
      : margin.left + (time - firstTime) / (lastTime - firstTime) * innerWidth;
    const y = value => margin.top + innerHeight - (value - minValue) / (maxValue - minValue) * innerHeight;
    const format = value => Number(value).toFixed(decimals);
    const svg = svgEl("svg", { viewBox: `0 0 ${W} ${H}`, role: "img", "aria-label": `Audio metrika ${key} po sesijama` });

    for (let i = 0; i <= 2; i++) {
      const value = minValue + (maxValue - minValue) * i / 2;
      const yy = y(value);
      svg.appendChild(svgEl("line", { x1: margin.left, x2: W - margin.right, y1: yy, y2: yy, class: "gridline" }));
      const label = svgEl("text", { x: margin.left - 7, y: yy + 4, "text-anchor": "end", class: "axis-label" });
      label.textContent = format(value);
      svg.appendChild(label);
    }

    if (valid.length > 1) {
      const path = valid.map((point, index) => `${index ? "L" : "M"}${x(times[index]).toFixed(1)},${y(point[key]).toFixed(1)}`).join(" ");
      svg.appendChild(svgEl("path", { d: path, fill: "none", stroke: "var(--primary)", "stroke-width": 2, "stroke-linejoin": "round" }));
    }

    const tip = tooltip(host);
    valid.forEach((point, index) => {
      const cx = x(times[index]), cy = y(point[key]);
      const marker = svgEl("circle", { cx, cy, r: 5, fill: "var(--primary)", stroke: "var(--surface)", "stroke-width": 2 });
      marker.addEventListener("mousemove", () => {
        const rect = svg.getBoundingClientRect();
        const extra = secondaryKey && Number.isFinite(point[secondaryKey])
          ? `<br>Udeo pauza: <b>${format(point[secondaryKey])}%</b>` : "";
        tip.show(`<b>${Fmt.dateTime(point.date)}</b><br>${format(point[key])} ${escapeHtml(unit)}${extra}<br>${point.segmentCount} segmenata`,
          cx / W * rect.width, cy / H * rect.height);
      });
      marker.addEventListener("mouseleave", tip.hide);
      svg.appendChild(marker);
    });

    for (const [time, anchor] of [[firstTime, "start"], [lastTime, "end"]]) {
      if (time === lastTime && time !== firstTime && anchor === "end") {
        const label = svgEl("text", { x: x(time), y: H - 10, "text-anchor": anchor, class: "axis-label" });
        label.textContent = Fmt.date(time);
        svg.appendChild(label);
      } else if (time === firstTime) {
        const label = svgEl("text", { x: x(time), y: H - 10, "text-anchor": firstTime === lastTime ? "middle" : anchor, class: "axis-label" });
        label.textContent = Fmt.date(time);
        svg.appendChild(label);
      }
    }
    host.appendChild(svg);

    const table = document.createElement("details");
    table.className = "table-toggle";
    table.innerHTML = `<summary>Prikaži kao tabelu</summary><table class="mini-table"><thead><tr><th>Datum</th><th>Segmenti</th><th>Vrednost</th>${secondaryKey ? "<th>Pauze u %</th>" : ""}</tr></thead><tbody>${valid.map(point =>
      `<tr><td>${Fmt.dateTime(point.date)}</td><td>${point.segmentCount}</td><td>${format(point[key])} ${escapeHtml(unit)}</td>${secondaryKey ? `<td>${Number.isFinite(point[secondaryKey]) ? `${format(point[secondaryKey])}%` : "-"}</td>` : ""}</tr>`
    ).join("")}</tbody></table>`;
    host.appendChild(table);
  }

  return { moodLine, bars, metricLine };
})();
