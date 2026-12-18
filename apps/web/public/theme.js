// Read only the display preference, before the first paint and without inline scripts.
try {
  const theme = localStorage.getItem("dbd.theme");
  if (theme === "light" || theme === "dark") {
    document.documentElement.dataset.theme = theme;
  }
} catch {
  // System colours remain available when browser storage is disabled.
}
