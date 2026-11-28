// Applies the theme before React loads, so the page never flashes the wrong theme.
// Kept as a file (not inline) so a strict Content-Security-Policy needs no script hash. Mirrors src/theme/theme.ts.
(function () {
  var choice = "system";
  try {
    choice = localStorage.getItem("legaldesk.theme") || "system";
  } catch (e) {
    // storage blocked: follow the system
  }
  var dark = choice === "dark" || (choice === "system" && matchMedia("(prefers-color-scheme: dark)").matches);
  document.documentElement.classList.toggle("dark", dark);
})();
