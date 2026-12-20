const key = "dbd.completeChecklist";
let tabPreference: boolean | undefined;

export function autoCompleteChecklist() {
  try {
    return tabPreference ?? localStorage.getItem(key) === "true";
  } catch {
    return tabPreference ?? false;
  }
}

export function setAutoCompleteChecklist(enabled: boolean) {
  try {
    localStorage.setItem(key, String(enabled));
    tabPreference = undefined;
  } catch {
    tabPreference = enabled;
  }
  window.dispatchEvent(new Event(key));
}

export function watchChecklistPreference(refresh: () => void) {
  window.addEventListener("storage", refresh);
  window.addEventListener(key, refresh);
  return () => {
    window.removeEventListener("storage", refresh);
    window.removeEventListener(key, refresh);
  };
}
