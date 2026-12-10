// =====================================================================
// Portal za psihoterapeute radi SAMO na računaru.
// Učitava se u <head> svake stranice portala (pre prikaza), pa telefon/tablet
// odmah preusmerava na stranicu sa obaveštenjem.
// =====================================================================
(function () {
  var ua = navigator.userAgent || "";
  var mobileUA = /Android|iPhone|iPad|iPod|Mobile|webOS|BlackBerry|IEMobile|Opera Mini|Silk/i.test(ua);
  // iPadOS se predstavlja kao Mac - prepoznaje se po ekranu na dodir
  var iPadOS = navigator.platform === "MacIntel" && navigator.maxTouchPoints > 1;
  // Mali ekran na dodir (npr. telefon sa "desktop" režimom pregledača)
  var smallTouch = window.matchMedia && window.matchMedia("(pointer: coarse)").matches &&
    Math.max(screen.width, screen.height) < 1024;

  if (mobileUA || iPadOS || smallTouch) {
    location.replace("desktop-only.html");
  }
})();
