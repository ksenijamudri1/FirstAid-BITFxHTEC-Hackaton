async function apiAudio(path, formData, signal) {
  const headers = { Accept: "application/json" };
  if (PortalAuth.token) headers.Authorization = `Bearer ${PortalAuth.token}`;

  let res;
  try {
    res = await fetch(API_BASE + path, { method: "POST", headers, body: formData, signal });
  } catch (err) {
    if (err.name === "AbortError") throw err;
    throw new ApiError("The server is unavailable. Is the backend running?", 0);
  }

  if ((res.status === 401 || res.status === 403) && PortalAuth.token && !path.includes("/auth/")) {
    PortalAuth.clear();
    location.replace("index.html");
    throw new ApiError("Your sign-in has expired.", res.status);
  }
  if (res.status === 204) return null;

  const data = await res.json().catch(() => null);
  if (!res.ok) throw new ApiError(data?.detail || data?.title || `Error (${res.status})`, res.status, data?.errors);
  return data;
}
