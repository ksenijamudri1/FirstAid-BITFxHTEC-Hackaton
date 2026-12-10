(() => {
  const requestForm = document.getElementById("requestForm");
  const resetForm = document.getElementById("resetForm");
  const alertBox = document.getElementById("formAlert");
  const successBox = document.getElementById("formSuccess");
  const token = new URLSearchParams(location.search).get("token");
  document.querySelector(".logo-orb").innerHTML = Icons.face;

  function showAlert(message) {
    alertBox.textContent = message || "";
    alertBox.classList.toggle("hidden", !message);
  }

  function showSuccess(message) {
    successBox.textContent = message || "";
    successBox.classList.toggle("hidden", !message);
  }

  function setSubmitting(form, submitting) {
    form.querySelector("button[type=submit]").disabled = submitting;
  }

  if (token) {
    requestForm.classList.add("hidden");
    resetForm.classList.remove("hidden");
    document.querySelector(".auth-hero .brand").textContent = "Set a new password";
    document.querySelector(".auth-hero .subtitle").textContent = "Choose a new password for your account.";
  }

  requestForm.addEventListener("submit", async event => {
    event.preventDefault();
    const email = requestForm.email.value.trim();
    if (!email) {
      showAlert("Enter your email address.");
      return;
    }

    setSubmitting(requestForm, true);
    showAlert(null);
    showSuccess(null);
    try {
      const result = await api("/api/auth/password-reset/request", {
        method: "POST",
        body: { email }
      });
      showSuccess(result.message);
    } catch (error) {
      showAlert(error.message);
    } finally {
      setSubmitting(requestForm, false);
    }
  });

  resetForm.addEventListener("submit", async event => {
    event.preventDefault();
    const password = resetForm.password.value;
    const confirmPassword = resetForm.confirmPassword.value;
    if (password.length < 8) {
      showAlert("Password must be at least 8 characters long.");
      return;
    }
    if (password !== confirmPassword) {
      showAlert("Passwords do not match.");
      return;
    }

    setSubmitting(resetForm, true);
    showAlert(null);
    showSuccess(null);
    try {
      const result = await api("/api/auth/password-reset/complete", {
        method: "POST",
        body: { token, password }
      });
      resetForm.classList.add("hidden");
      showSuccess(result.message);
    } catch (error) {
      showAlert(error.message);
    } finally {
      setSubmitting(resetForm, false);
    }
  });
})();
