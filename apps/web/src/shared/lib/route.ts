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

export function visit(page: Page, path: string[] = [], replace = false) {
  const hash = "#/" + [page, ...path].map(encodeURIComponent).join("/");
  if (current() === hash) return;
  if (replace) history.replaceState(null, "", hash);
  else history.pushState(null, "", hash);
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
  return { page, path, navigate };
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
