// Puts dark on before the first paint; a module would run too late (docs/superpowers/ops-portal/specs/2026-12-18-dark-mode-design.md, decision 1).
if (localStorage.getItem("theme") === "dark") {
  document.documentElement.classList.add("dark");
  document.documentElement.style.colorScheme = "dark";
}
