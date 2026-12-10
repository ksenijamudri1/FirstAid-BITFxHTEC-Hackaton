// =====================================================================
// Prijava klijenta
// =====================================================================

(() => {
  // Već prijavljen -> pravo na početnu
  if (Auth.token && Auth.user) { location.replace(Auth.homeFor(Auth.user)); return; }

  document.getElementById("logoOrb").innerHTML = Icons.face;

  const alertBox = document.getElementById("formAlert");
  const loginForm = document.getElementById("loginForm");

  function showAlert(msg) {
    alertBox.textContent = msg || "";
    alertBox.classList.toggle("hidden", !msg);
  }

  async function submit(form, handler) {
    const btn = form.querySelector("button[type=submit]");
    btn.disabled = true;
    showAlert(null);
    try {
      await handler();
    } catch (err) {
      showAlert(err.message);
    } finally {
      btn.disabled = false;
    }
  }

  // --- LOGIN ---
  loginForm.addEventListener("submit", e => {
    e.preventDefault();
    const fd = new FormData(loginForm);
    if (!fd.get("email") || !fd.get("password")) { showAlert("Enter your email and password."); return; }

    submit(loginForm, async () => {
      const res = await api("/api/auth/login", {
        method: "POST",
        body: { email: fd.get("email"), password: fd.get("password") }
      });
      Auth.save(res);
      location.href = Auth.homeFor(res.user);
    });
  });
})();
