import { useCallback, useLayoutEffect, useMemo, useState, useSyncExternalStore } from "react";
import { pages, type Page } from "../constants/app";

const navigation = "daybyday:navigation";
const current = () => window.location.hash;

function subscribe(change: () => void) {
  const events = ["popstate", "hashchange", navigation];
  events.forEach((event) => window.addEventListener(event, change));
  return () => events.forEach((event) => window.removeEventListener(event, change));
}

// A fragment stays on the local client. Only route names, dates and opaque IDs belong here.
export function parseRoute(hash: string): { page: Page; path: string[] } {
  const home = { page: "today" as const, path: [] };
  if (!hash.startsWith("#/")) return home;
  try {
    const [name, ...path] = hash.slice(2).split("/").map(decodeURIComponent);
    const page = pages.find((page) => page === name);
    if (!page || path.some((part) => !part || /[\p{Cc}]/u.test(part))) return home;
    return { page, path };
  } catch {
    return home;
  }
}

export function routeHash(page: Page, path: string[]) {
  return "#/" + [page, ...path].map(encodeURIComponent).join("/");
}

// Ask only when following an in-app destination. Save and Cancel return directly.
export function canLeaveDraft() {
  return (
    !document.querySelector("[data-unsaved]") ||
    window.confirm("Discard your unsaved changes and leave this page?")
  );
}

export function visit(page: Page, path: string[] = [], replace = false) {
  const hash = routeHash(page, path);
  if (current() === hash) return;
  // Only mark a parent we actually visited in this tab. Closing a nested view
  // can then return one step without leaving duplicate entries behind.
  const parent = replace ? history.state?.parent : current() || routeHash("today", []);
  const grandparent = replace ? history.state?.grandparent : history.state?.parent;
  const state = parent && hash.startsWith(parent + "/") ? { parent, grandparent } : null;
  if (replace) history.replaceState(state, "", hash);
  else history.pushState(state, "", hash);
  window.dispatchEvent(new Event(navigation));
}

export function useRoute() {
  const hash = useSyncExternalStore(subscribe, current);
  const { page, path } = useMemo(() => parseRoute(hash), [hash]);
  const navigate = useCallback(
    (path: string[], replace = false) => {
      // A request can finish after Back, Forward or a new navigation.
      if (current() === hash) visit(page, path, replace);
    },
    [page, hash],
  );
  function returnTo(parent: string[], replace = false) {
    if (current() !== hash) return;
    if (history.state?.parent === routeHash(page, parent)) history.back();
    else navigate(parent, replace);
  }
  return { hash, page, path, navigate, returnTo };
}

// Bulk URLs identify the review action alone. A reload cannot recover or execute a selection.
export function useReviewRoute<T>(name: string) {
  const { path, navigate } = useRoute();
  const marker = path.findIndex((part, index) => part === "bulk" && path[index + 1] === name);
  const reviewing = marker >= 0;
  const [pending, setPending] = useState<T>();
  useLayoutEffect(() => {
    if (!reviewing && pending !== undefined) setPending(undefined);
    if (reviewing && pending === undefined) navigate(path.slice(0, marker), true);
  }, [reviewing, pending, navigate, path, marker]);

  function setReview(next: T | undefined, action?: string) {
    setPending(next);
    if (next !== undefined) navigate([...path, "bulk", name, ...(action ? [action] : [])]);
    else if (reviewing) navigate(path.slice(0, marker), true);
  }
  return [reviewing ? pending : undefined, setReview] as const;
}

export function useCloseEditor(route: { root: string[]; base: string[]; tail: string[] }) {
  const { hash, page, returnTo } = useRoute();
  return function closeEditor() {
    // A direct edit and an edit reached via details have different return paths.
    // Only skip a confirmation entry when both links are ours and still match.
    if (hash !== location.hash) return;
    const state = history.state;
    const confirming =
      route.tail[1] === "delete" && state?.parent === routeHash(page, [...route.root, "edit"]);
    const parent = confirming ? state.grandparent : state?.parent;
    const destination = parent === routeHash(page, route.root) ? route.root : route.base;
    if (confirming && parent === routeHash(page, destination)) history.go(-2);
    else returnTo(destination, true);
  };
}
