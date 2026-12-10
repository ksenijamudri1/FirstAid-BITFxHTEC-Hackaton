// =====================================================================
// Stranica započete sesije
//   levo:  notebook (šablon beleški, transkript, AI komentari, komentari terapeuta)
//   desno: tajmer, podsetnik za kraj, izbor mikrofona, snimanje, kraj sesije
// Govor se pretvara u tekst preko Web Speech API-ja (Chrome/Edge); svaki konačan
// segment se šalje serveru, koji za govor pacijenta odmah dodaje AI analizu emocija.
// =====================================================================

(async () => {
  if (!PortalAuth.require()) return;
  mountTopbar();

  const sessionId = Number(new URLSearchParams(location.search).get("id"));
  if (!sessionId) { location.replace("search.html"); return; }

  const $ = id => document.getElementById(id);
  let data;
  try {
    data = await api(`/api/therapist/sessions/${sessionId}`);
  } catch (err) {
    document.querySelector(".live-notebook").innerHTML =
      `<div class="alert alert-error">${err.status === 404 ? "Sesija nije pronađena." : escapeHtml(err.message)}</div>`;
    return;
  }
  const { session, patient, template } = data;
  if (session.status === "completed") { location.replace(`notebook.html?kind=live&id=${sessionId}`); return; }

  // ------------------------------------------------------------------
  // Notebook
  // ------------------------------------------------------------------
  const hints = Object.fromEntries((template?.sections || []).map(s => [s.key, s.hint]));
  const nb = new Notebook($("notebook"), {
    hints,
    onChange: scheduleSave,
    emptyText: "Transkript će se pojaviti ovde kada pokrenete snimanje. " +
      "Ispod svakog dela transkripta ili AI komentara možete dodati svoj komentar."
  });
  nb.setCells(Notebook.fromLive(data.cells));

  $("topic").textContent = session.topic;
  document.title = `${patient.firstName} ${patient.lastName} - sesija u toku`;
  $("meta").innerHTML = `
    <b>${escapeHtml(patient.firstName)} ${escapeHtml(patient.lastName)}</b>
    ${escapeHtml(template?.name || session.noteTemplate)} · planirano ${session.plannedDurationMin} min<br>
    Početak: ${Fmt.dateTime(session.startedAt)}`;

  // ------------------------------------------------------------------
  // Automatsko čuvanje beleški i komentara
  // ------------------------------------------------------------------
  let saveTimer = null, saving = false, saveAgain = false;
  const setSaveState = t => $("saveState").textContent = t;

  function scheduleSave() {
    setSaveState("Nesačuvane izmene...");
    clearTimeout(saveTimer);
    saveTimer = setTimeout(save, 1200);
  }

  async function save() {
    clearTimeout(saveTimer);
    if (saving) { saveAgain = true; return; }
    const changes = nb.getChanges();
    if (nb.isEmpty(changes)) { if (!nb.hasChanges()) setSaveState("Sve je sačuvano ✓"); return; }
    saving = true;
    setSaveState("Čuvanje...");
    try {
      const res = await api(`/api/therapist/sessions/${sessionId}/notebook`, { method: "PUT", body: changes });
      nb.applySaved(changes, res);
      setSaveState(nb.hasChanges() ? "Nesačuvane izmene..." : `Sačuvano ✓ ${Fmt.time(new Date())}`);
    } catch (err) {
      setSaveState("Greška pri čuvanju - ponovni pokušaj za 4 s");
      saveTimer = setTimeout(save, 4000);
    } finally {
      saving = false;
      if (saveAgain) { saveAgain = false; save(); }
    }
  }

  // ------------------------------------------------------------------
  // Ko govori (oznaka segmenta transkripta)
  // ------------------------------------------------------------------
  let speaker = "patient";
  let emotionCaptureGeneration = 0;
  document.querySelectorAll("#speaker button").forEach(b => b.addEventListener("click", () => {
    if (speaker === b.dataset.value) return;
    speaker = b.dataset.value;
    emotionCaptureGeneration++;
    document.querySelectorAll("#speaker button").forEach(x => x.classList.toggle("active", x === b));
    updateEmotionButton();
    if (state === "recording") {
      restartRecognitionForSpeaker();
      if (speaker === "therapist") emotionAbortController?.abort();
      restartEmotionCapture();
    }
  }));

  // ------------------------------------------------------------------
  // Slanje transkripta (redosled se čuva preko reda čekanja)
  // ------------------------------------------------------------------
  let queue = Promise.resolve();
  function enqueueTranscript(text, who) {
    const offset = elapsed;
    queue = queue.then(async () => {
      try {
        const cells = await api(`/api/therapist/sessions/${sessionId}/transcript`, {
          method: "POST", body: { speaker: who, content: text, offsetSeconds: offset }
        });
        nb.appendCells(Notebook.fromLive(cells));
      } catch (err) {
        toast(`Transkript nije sačuvan: ${err.message}`);
      }
    });
    return queue;
  }

  // ------------------------------------------------------------------
  // Tajmer i podsetnici
  // ------------------------------------------------------------------
  // Nastavak posle osvežavanja stranice: kreni od poslednjeg segmenta
  let elapsed = Math.max(0, ...data.cells.map(c => c.offsetSeconds || 0));
  let tick = null, soundFired = false;
  $("timer").textContent = Fmt.clock(elapsed);
  $("soundMin").value = session.plannedDurationMin;
  $("autoEndMin").value = session.plannedDurationMin;

  const syncReminderInputs = () => {
    const on = $("reminderOn").checked;
    $("soundOn").disabled = !on;
    $("autoEndOn").disabled = !on;
    $("soundMin").disabled = !on || !$("soundOn").checked;
    $("autoEndMin").disabled = !on || !$("autoEndOn").checked;
  };
  ["reminderOn", "soundOn", "autoEndOn"].forEach(id => $(id).addEventListener("change", () => {
    syncReminderInputs();
    soundFired = false;
  }));
  $("soundMin").addEventListener("input", () => soundFired = false);
  syncReminderInputs();

  function startTimer() {
    clearInterval(tick);
    tick = setInterval(() => {
      elapsed++;
      $("timer").textContent = Fmt.clock(elapsed);
      if (!$("reminderOn").checked) return;
      if ($("soundOn").checked && !soundFired && elapsed >= Number($("soundMin").value) * 60) {
        soundFired = true;
        beep();
        toast(`Podsetnik: prošlo je ${$("soundMin").value} minuta sesije.`, 6000);
      }
      if ($("autoEndOn").checked && elapsed >= Number($("autoEndMin").value) * 60) finishSession();
    }, 1000);
  }

  function beep() {
    try {
      const ctx = new AudioContext();
      [0, 0.35, 0.7].forEach(t => {
        const o = ctx.createOscillator(), g = ctx.createGain();
        o.frequency.value = 880;
        g.gain.setValueAtTime(0.0001, ctx.currentTime + t);
        g.gain.exponentialRampToValueAtTime(0.25, ctx.currentTime + t + 0.02);
        g.gain.exponentialRampToValueAtTime(0.0001, ctx.currentTime + t + 0.25);
        o.connect(g).connect(ctx.destination);
        o.start(ctx.currentTime + t);
        o.stop(ctx.currentTime + t + 0.3);
      });
    } catch { /* bez zvuka */ }
  }

  // ------------------------------------------------------------------
  // Mikrofon: izbor uređaja + indikator nivoa zvuka
  // ------------------------------------------------------------------
  let stream = null, audioCtx = null, levelRaf = null;
  const micSelect = $("micSelect");

  async function listMics() {
    if (!navigator.mediaDevices?.enumerateDevices) return;
    const current = micSelect.value;
    const devices = (await navigator.mediaDevices.enumerateDevices()).filter(d => d.kind === "audioinput");
    micSelect.innerHTML = "";
    micSelect.add(new Option("Podrazumevani mikrofon", ""));
    devices.filter(d => d.deviceId !== "default" && d.deviceId !== "communications").forEach((d, i) =>
      micSelect.add(new Option(d.label || `Mikrofon ${i + 1}`, d.deviceId)));
    micSelect.value = [...micSelect.options].some(o => o.value === current) ? current : "";
  }

  async function openMic() {
    closeMic();
    const deviceId = micSelect.value;
    stream = await navigator.mediaDevices.getUserMedia({
      audio: deviceId ? { deviceId: { exact: deviceId } } : true
    });
    await listMics(); // posle dozvole pregledač otkriva nazive uređaja

    audioCtx = new AudioContext();
    const analyser = audioCtx.createAnalyser();
    analyser.fftSize = 512;
    audioCtx.createMediaStreamSource(stream).connect(analyser);
    const buf = new Uint8Array(analyser.fftSize);
    const draw = () => {
      analyser.getByteTimeDomainData(buf);
      let peak = 0;
      for (const v of buf) peak = Math.max(peak, Math.abs(v - 128));
      $("levelBar").style.width = Math.min(100, peak / 128 * 180) + "%";
      levelRaf = requestAnimationFrame(draw);
    };
    draw();
  }

  function closeMic() {
    cancelAnimationFrame(levelRaf);
    $("levelBar").style.width = "0";
    stream?.getTracks().forEach(t => t.stop());
    stream = null;
    audioCtx?.close();
    audioCtx = null;
  }

  micSelect.addEventListener("change", async () => {
    if (state !== "recording") return;
    // Promena mikrofona u toku snimanja: ponovo otvori uređaj i prepoznavanje govora
    stopEmotionCapture();
    stopRecognition();
    try { await openMic(); startRecognition(); startEmotionCapture(); } catch (err) { toast("Izabrani mikrofon nije dostupan."); }
  });
  navigator.mediaDevices?.addEventListener?.("devicechange", listMics);
  listMics();

  // ------------------------------------------------------------------
  // Prepoznavanje govora (govor -> tekst)
  // ------------------------------------------------------------------
  const SR = window.SpeechRecognition || window.webkitSpeechRecognition;
  let recognition = null, recognitionRetryTimer = null, recognitionRetryDelay = 500;
  let recognitionErrorShown = false;
  const recognitionEndWaiters = new WeakMap();

  if (!SR) {
    $("micNote").textContent = "Ovaj pregledač ne podržava automatsku transkripciju (koristite Chrome ili Edge). " +
      "Možete koristiti ručni unos u transkript.";
  }

  function startRecognition() {
    if (!SR || recognition || state !== "recording") return;
    const currentRecognition = new SR();
    const recognizedSpeaker = speaker;
    recognition = currentRecognition;
    currentRecognition.lang = "sr-RS";
    currentRecognition.continuous = true;
    currentRecognition.interimResults = true;

    currentRecognition.onresult = e => {
      const isCurrent = recognition === currentRecognition;
      if (isCurrent) {
        recognitionRetryDelay = 500;
        recognitionErrorShown = false;
      }
      let interim = "";
      for (let i = e.resultIndex; i < e.results.length; i++) {
        const r = e.results[i];
        if (r.isFinal) {
          const text = r[0].transcript.trim();
          if (text) enqueueTranscript(text, recognizedSpeaker);
        } else {
          interim += r[0].transcript;
        }
      }
      if (isCurrent) nb.setInterim(interim.trim() || null, speaker);
    };
    currentRecognition.onerror = e => {
      if (recognition !== currentRecognition) return;
      if (e.error === "not-allowed" || e.error === "service-not-allowed") {
        toast("Pregledač nije dozvolio prepoznavanje govora. Proverite dozvolu za mikrofon i koristite ručni unos.");
        pauseRecording();
      } else if (e.error === "audio-capture") {
        toast("Prepoznavanje govora ne može da pristupi mikrofonu. Proverite izabrani mikrofon.");
        pauseRecording();
      } else if (e.error === "network") {
        recognitionRetryDelay = Math.min(recognitionRetryDelay * 2, 8000);
        if (!recognitionErrorShown) toast("Veza sa servisom za transkripciju je prekinuta; pokušavam ponovo.");
        recognitionErrorShown = true;
      }
    };
    currentRecognition.onend = () => {
      const resolveEnd = recognitionEndWaiters.get(currentRecognition);
      if (resolveEnd) {
        recognitionEndWaiters.delete(currentRecognition);
        resolveEnd();
      }
      if (recognition !== currentRecognition) return;
      recognition = null;
      nb.setInterim(null);
      if (state === "recording") {
        clearTimeout(recognitionRetryTimer);
        recognitionRetryTimer = setTimeout(() => {
          recognitionRetryTimer = null;
          startRecognition();
        }, recognitionRetryDelay);
      }
    };
    runRecognition(currentRecognition);
  }

  function runRecognition(currentRecognition) {
    if (recognition !== currentRecognition || state !== "recording") return;
    const track = stream?.getAudioTracks()[0];
    try {
      // Noviji Chrome prima izabrani mikrofon; stariji pregledači koriste podrazumevani mikrofon sistema.
      if (track) currentRecognition.start(track); else currentRecognition.start();
    } catch (e) {
      if (e.name === "InvalidStateError") return;
      if (e.name === "TypeError" && track) {
        try {
          currentRecognition.start();
          return;
        } catch (fallbackError) {
          e = fallbackError;
        }
      }
      if (recognition === currentRecognition) recognition = null;
      if (!recognitionErrorShown) toast(`Transkripcija nije mogla da se pokrene: ${e.message || e.name}`);
      recognitionErrorShown = true;
      recognitionRetryDelay = Math.min(recognitionRetryDelay * 2, 8000);
      if (state === "recording") {
        clearTimeout(recognitionRetryTimer);
        recognitionRetryTimer = setTimeout(() => {
          recognitionRetryTimer = null;
          startRecognition();
        }, recognitionRetryDelay);
      }
    }
  }

  function stopRecognition() {
    const currentRecognition = recognition;
    recognition = null;
    clearTimeout(recognitionRetryTimer);
    recognitionRetryTimer = null;
    try { currentRecognition?.stop(); } catch { /* već zaustavljeno */ }
    nb.setInterim(null);
  }

  async function flushRecognitionAndTranscripts() {
    const currentRecognition = recognition;
    clearTimeout(recognitionRetryTimer);
    recognitionRetryTimer = null;

    if (currentRecognition) {
      recognition = null;
      nb.setInterim(null);
      await new Promise(resolve => {
        const timeout = setTimeout(() => {
          recognitionEndWaiters.delete(currentRecognition);
          resolve();
        }, 2000);
        recognitionEndWaiters.set(currentRecognition, () => {
          clearTimeout(timeout);
          resolve();
        });
        try {
          currentRecognition.stop();
        } catch {
          clearTimeout(timeout);
          recognitionEndWaiters.delete(currentRecognition);
          resolve();
        }
      });
    }

    await queue;
    if (state === "recording") startRecognition();
  }

  function restartRecognitionForSpeaker() {
    stopRecognition();
    if (state !== "recording") return;
    recognitionRetryTimer = setTimeout(() => {
      recognitionRetryTimer = null;
      startRecognition();
    }, 250);
  }

  // ------------------------------------------------------------------
  // Snimanje: transkripcija ostaje nezavisna od analize emocija.
  // Kratki audio segmenti pacijenta se privremeno šalju lokalnom emotion2vec servisu.
  // ------------------------------------------------------------------
  let state = "idle";
  let emotionRecorder = null, emotionTimer = null;
  let emotionBusy = false, emotionFailureShown = false, emotionSubmitRequested = false;
  let emotionAbortController = null;
  let pendingTranscriptFlush = Promise.resolve();
  let emotionRequest = Promise.resolve(), emotionStop = Promise.resolve();

  function updateEmotionButton() {
    const button = $("analyzeSegmentBtn");
    button.hidden = speaker !== "patient";
    button.disabled = state !== "recording" || !emotionRecorder || emotionRecorder.state !== "recording" || emotionBusy;
  }

  function setState(s) {
    state = s;
    const status = $("recStatus");
    status.classList.toggle("recording", s === "recording");
    $("recText").textContent = { idle: "Čeka mikrofon", recording: "Snimanje u toku", paused: "Pauzirano" }[s];
    $("recBtn").classList.toggle("recording", s === "recording");
    $("recBtnText").textContent = s === "recording" ? "Pauziraj snimanje" : s === "paused" ? "Nastavi snimanje" : "Započni snimanje";
    updateEmotionButton();
  }

  updateEmotionButton();

  function audioFileName(type) {
    if (type.includes("webm")) return "segment.webm";
    if (type.includes("ogg")) return "segment.ogg";
    if (type.includes("wav")) return "segment.wav";
    if (type.includes("mp4") || type.includes("m4a")) return "segment.m4a";
    return "segment.webm";
  }

  async function analyzeEmotionAudio(blob, offset, who, transcriptReady = queue) {
    if (who !== "patient" || speaker !== "patient") return;
    if (emotionBusy) {
      if (!emotionFailureShown) toast("Analiza emocija još traje; ovaj kratki segment nije analiziran.");
      return;
    }

    emotionBusy = true;
    const controller = new AbortController();
    emotionAbortController = controller;
    updateEmotionButton();
    try {
      await transcriptReady;
      if (controller.signal.aborted || speaker !== "patient") return;
      const form = new FormData();
      form.append("audio", blob, audioFileName(blob.type));
      form.append("speaker", who);
      form.append("offsetSeconds", String(offset));
      const cell = await apiAudio(`/api/therapist/sessions/${sessionId}/emotion-audio`, form, controller.signal);
      if (cell && speaker === "patient") nb.appendCells(Notebook.fromLive([cell]));
      emotionFailureShown = false;
    } catch (err) {
      if (err.name !== "AbortError") {
        if (!emotionFailureShown) toast(`Analiza emocija nije dostupna: ${err.message}`);
        emotionFailureShown = true;
      }
    } finally {
      if (emotionAbortController === controller) emotionAbortController = null;
      emotionBusy = false;
      updateEmotionButton();
      if (speaker === "patient" && state === "recording" && !emotionRecorder)
        setTimeout(startEmotionCapture, 0);
    }
  }

  function startEmotionCapture() {
    if (speaker !== "patient" || state !== "recording" || !stream || emotionBusy) return;
    if (!window.MediaRecorder) {
      $("micNote").textContent = "Pregledač ne podržava izdvajanje audio segmenata za emotion2vec. Transkripcija se nastavlja kao i do sada.";
      return;
    }

    const capturedStream = stream;
    const capturedSpeaker = speaker;
    const capturedOffset = elapsed;
    const captureGeneration = emotionCaptureGeneration;
    let recorder;
    try {
      const options = MediaRecorder.isTypeSupported("audio/webm;codecs=opus")
        ? { mimeType: "audio/webm;codecs=opus" }
        : undefined;
      recorder = options ? new MediaRecorder(capturedStream, options) : new MediaRecorder(capturedStream);
    } catch {
      if (!emotionFailureShown) toast("Pregledač ne može da pripremi audio segment za analizu emocija.");
      emotionFailureShown = true;
      return;
    }

    const chunks = [];
    emotionStop = new Promise(resolve => {
      recorder.addEventListener("dataavailable", event => {
        if (event.data.size) chunks.push(event.data);
      });
      recorder.addEventListener("stop", () => {
        if (emotionRecorder === recorder) emotionRecorder = null;
        const submitRequested = emotionSubmitRequested;
        emotionSubmitRequested = false;
        updateEmotionButton();
        const blob = new Blob(chunks, { type: recorder.mimeType || "audio/webm" });
        if (capturedSpeaker === "patient" && speaker === "patient" && captureGeneration === emotionCaptureGeneration && blob.size && !emotionBusy) {
          const transcriptReady = submitRequested ? pendingTranscriptFlush : queue;
          emotionRequest = analyzeEmotionAudio(blob, capturedOffset, capturedSpeaker, transcriptReady);
        } else if (capturedSpeaker === "patient" && speaker === "patient" && captureGeneration === emotionCaptureGeneration && blob.size && !emotionFailureShown) {
          toast("Analiza emocija još traje; ovaj kratki segment nije analiziran.");
          emotionFailureShown = true;
        }
        resolve();
        if (!submitRequested && speaker === "patient" && state === "recording" && capturedStream === stream)
          setTimeout(startEmotionCapture, 0);
      }, { once: true });
    });

    emotionRecorder = recorder;
    recorder.start();
    updateEmotionButton();
    emotionTimer = setTimeout(() => {
      if (recorder.state === "recording") recorder.stop();
    }, 10000);
  }

  function stopEmotionCapture() {
    clearTimeout(emotionTimer);
    emotionTimer = null;
    if (emotionRecorder?.state === "recording") emotionRecorder.stop();
    return emotionStop;
  }

  function restartEmotionCapture() {
    const recorderActive = emotionRecorder?.state === "recording";
    stopEmotionCapture();
    if (!recorderActive && speaker === "patient" && state === "recording")
      setTimeout(startEmotionCapture, 0);
  }

  $("analyzeSegmentBtn").addEventListener("click", () => {
    if (speaker === "patient" && state === "recording" && emotionRecorder?.state === "recording" && !emotionBusy) {
      emotionSubmitRequested = true;
      pendingTranscriptFlush = flushRecognitionAndTranscripts();
      stopEmotionCapture();
    }
  });

  async function startRecording() {
    try {
      await openMic();
    } catch (err) {
      toast("Pristup mikrofonu nije dozvoljen ili mikrofon nije pronađen.");
      return;
    }
    setState("recording");
    startTimer();
    startRecognition();
    startEmotionCapture();
  }

  function pauseRecording() {
    setState("paused");
    clearInterval(tick);
    stopEmotionCapture();
    stopRecognition();
    closeMic();
  }

  $("recBtn").addEventListener("click", () => state === "recording" ? pauseRecording() : startRecording());

  // ------------------------------------------------------------------
  // Kraj sesije: zamućena pozadina, izbor "Zatvori sesiju" ili "Uredi beleške"
  // ------------------------------------------------------------------
  let finishing = false;

  $("endBtn").addEventListener("click", () => {
    const { el, close } = openModal(`
      <h2>Završiti sesiju?</h2>
      <p class="subtitle">Snimanje će se zaustaviti, a transkript zaključati. Beleške i komentare možete i kasnije dopunjavati.</p>
      <div class="modal-actions">
        <button class="btn btn-outline" type="button" data-a="no">Nastavi sesiju</button>
        <button class="btn btn-primary" type="button" data-a="yes">Završi sesiju</button>
      </div>`);
    el.querySelector('[data-a="no"]').addEventListener("click", close);
    el.querySelector('[data-a="yes"]').addEventListener("click", () => { close(); finishSession(); });
  });

  async function finishSession() {
    if (finishing) return;
    finishing = true;
    if (state === "recording") pauseRecording();
    clearInterval(tick);

    try {
      await queue;       // sačekaj poslednje segmente transkripta
      await emotionStop; // sačekaj snimanje poslednjeg kratkog audio segmenta
      await emotionRequest;
      while (saving) await new Promise(r => setTimeout(r, 100));
      await save();      // sačuvaj beleške i komentare
      await api(`/api/therapist/sessions/${sessionId}/end`, { method: "POST" });
    } catch (err) {
      finishing = false;
      toast(`Sesija nije završena: ${err.message}`);
      return;
    }

    const segments = nb.cells.filter(c => c.type === "transcript").length;
    const { el } = openModal(`
      <h2>Sesija je završena</h2>
      <p class="subtitle" style="margin-bottom:16px">
        ${escapeHtml(patient.firstName)} ${escapeHtml(patient.lastName)} · trajanje snimanja ${Fmt.clock(elapsed)} · ${segments} segmenata transkripta
      </p>
      <p class="muted">Želite li da zatvorite sesiju ili da odmah dopunite beleške i komentare?</p>
      <div class="modal-actions">
        <button class="btn btn-outline" type="button" data-a="close">Zatvori sesiju</button>
        <button class="btn btn-primary" type="button" data-a="edit">Uredi beleške</button>
      </div>`);
    el.querySelector('[data-a="close"]').addEventListener("click", () => location.href = `patient.html?id=${patient.id}`);
    el.querySelector('[data-a="edit"]').addEventListener("click", () => location.href = `notebook.html?kind=live&id=${sessionId}`);
  }

  window.addEventListener("beforeunload", e => {
    if (!finishing && (state === "recording" || emotionBusy || nb.hasChanges())) { e.preventDefault(); e.returnValue = ""; }
  });

  setSaveState("Sve je sačuvano ✓");
})();
