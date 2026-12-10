// =====================================================================
// Chat sa AI botom (tekst ili mikrofon)
// =====================================================================

(async () => {
  if (!Auth.require("client")) return;

  const sessionId = Number(new URLSearchParams(location.search).get("id"));
  if (!sessionId) { location.replace("home.html"); return; }

  const els = {
    messages: document.getElementById("messages"),
    form: document.getElementById("composer"),
    input: document.getElementById("input"),
    send: document.getElementById("sendBtn"),
    mic: document.getElementById("micBtn"),
    recHint: document.getElementById("recHint"),
    back: document.getElementById("backBtn"),
  };

  els.back.innerHTML = Icons.back;
  els.mic.innerHTML = Icons.mic;
  els.send.innerHTML = Icons.send;

  let inputType = "text"; // "voice" ako je tekst izdiktiran
  let sending = false;

  // ---------------------------------------------------------------
  // Strelica nazad - označi kraj sesije i vrati se
  // ---------------------------------------------------------------
  els.back.addEventListener("click", () => {
    api(`/api/sessions/${sessionId}/end`, { method: "POST", keepalive: true }).catch(() => {});
    if (document.referrer && new URL(document.referrer).origin === location.origin) history.back();
    else location.href = "home.html";
  });

  // ---------------------------------------------------------------
  // Prikaz poruka
  // ---------------------------------------------------------------
  function addMessage(m) {
    const wrap = document.createElement("div");
    wrap.className = `msg ${m.sender}`;
    const bubble = document.createElement("div");
    bubble.className = "bubble";
    if (m.inputType === "voice") {
      const tag = document.createElement("div");
      tag.className = "voice-tag";
      tag.textContent = "🎙️ glasovna poruka";
      bubble.appendChild(tag);
    }
    bubble.appendChild(document.createTextNode(m.content));
    const time = document.createElement("div");
    time.className = "time";
    time.textContent = Fmt.time(m.createdAt);
    wrap.append(bubble, time);
    els.messages.appendChild(wrap);
    scrollDown();
    return wrap;
  }

  function showTyping() {
    const el = document.createElement("div");
    el.className = "msg assistant typing";
    el.innerHTML = `<div class="bubble"><span></span><span></span><span></span></div>`;
    els.messages.appendChild(el);
    scrollDown();
    return el;
  }

  function scrollDown() {
    els.messages.scrollTo({ top: els.messages.scrollHeight, behavior: "smooth" });
  }

  // ---------------------------------------------------------------
  // Učitavanje sesije
  // ---------------------------------------------------------------
  try {
    const detail = await api(`/api/sessions/${sessionId}`);
    detail.messages.forEach(addMessage);
  } catch (err) {
    toast(err.status === 404 ? "Sesija nije pronađena." : err.message);
    setTimeout(() => location.replace("home.html"), 1500);
    return;
  }

  // ---------------------------------------------------------------
  // Slanje poruke
  // ---------------------------------------------------------------
  function autoGrow() {
    els.input.style.height = "auto";
    els.input.style.height = Math.min(els.input.scrollHeight, 140) + "px";
    els.send.disabled = sending || !els.input.value.trim();
  }

  els.input.addEventListener("input", () => {
    if (!recognizing) inputType = els.input.value.trim() ? inputType : "text";
    autoGrow();
  });

  els.input.addEventListener("keydown", e => {
    if (e.key === "Enter" && !e.shiftKey) {
      e.preventDefault();
      els.form.requestSubmit();
    }
  });

  els.form.addEventListener("submit", async e => {
    e.preventDefault();
    const content = els.input.value.trim();
    if (!content || sending) return;
    if (recognizing) stopRecording();

    sending = true;
    const optimistic = addMessage({ sender: "user", content, inputType, createdAt: new Date() });
    const sentType = inputType;
    els.input.value = "";
    inputType = "text";
    autoGrow();
    const typing = showTyping();

    try {
      const res = await api(`/api/sessions/${sessionId}/messages`, {
        method: "POST",
        body: { content, inputType: sentType }
      });
      typing.remove();
      addMessage(res.assistantMessage);
    } catch (err) {
      typing.remove();
      optimistic.remove();
      els.input.value = content;
      toast(err.message);
    } finally {
      sending = false;
      autoGrow();
      els.input.focus();
    }
  });

  // ---------------------------------------------------------------
  // Mikrofon (Web Speech API - govor u tekst, radi u Chrome/Edge)
  // ---------------------------------------------------------------
  const SpeechRecognition = window.SpeechRecognition || window.webkitSpeechRecognition;
  let recognition = null;
  let recognizing = false;
  let baseText = "";

  if (SpeechRecognition) {
    recognition = new SpeechRecognition();
    recognition.lang = "sr-RS";
    recognition.continuous = true;
    recognition.interimResults = true;

    recognition.onresult = e => {
      let finalText = "", interim = "";
      for (let i = 0; i < e.results.length; i++) {
        const r = e.results[i];
        if (r.isFinal) finalText += r[0].transcript;
        else interim += r[0].transcript;
      }
      els.input.value = (baseText + " " + finalText + interim).trim();
      inputType = "voice";
      autoGrow();
    };
    recognition.onerror = e => {
      if (e.error === "not-allowed") toast("Pristup mikrofonu nije dozvoljen.");
      else if (e.error !== "no-speech" && e.error !== "aborted") toast("Greška mikrofona: " + e.error);
      stopRecording();
    };
    recognition.onend = () => { if (recognizing) stopRecording(); };
  }

  function startRecording() {
    baseText = els.input.value.trim();
    recognizing = true;
    els.mic.classList.add("recording");
    els.recHint.classList.remove("hidden");
    recognition.start();
  }

  function stopRecording() {
    recognizing = false;
    els.mic.classList.remove("recording");
    els.recHint.classList.add("hidden");
    try { recognition.stop(); } catch { /* već zaustavljeno */ }
  }

  els.mic.addEventListener("click", () => {
    if (!recognition) {
      toast("Tvoj pregledač ne podržava unos glasom. Probaj Chrome ili Edge.");
      return;
    }
    recognizing ? stopRecording() : startRecording();
  });

  els.input.focus();
})();
