import { Temporal } from "@js-temporal/polyfill";
import type { Page } from "../../shared/constants/app";
import type { Entry } from "../../shared/types/contracts";
import { when } from "../../shared/lib/time";
import type { TaskPeriod } from "./outlook";

const periods: TaskPeriod[] = ["today", "overdue", "next", "future", "undated", "deadline"];
export function taskPeriod(path: string[]): TaskPeriod {
  return periods.find((period) => period === path[0]) ?? "any";
}

export function isDay(value: string) {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  try {
    return Temporal.PlainDate.from(value).year > 0;
  } catch {
    return false;
  }
}

export function calendarBase(path: string[]) {
  if (!["day", "week", "list", "upcoming"].includes(path[0])) return [];
  return path.slice(0, isDay(path[1]) ? 2 : 1);
}

export function planningRoute(page: Page, path: string[]) {
  let base: string[] = [];
  let kind: string | undefined;
  let rest = path;
  if (page === "calendar") {
    kind = "event";
    base = calendarBase(path);
    if (path[base.length] === "series" && path[base.length + 1])
      base = path.slice(0, base.length + 2);
    rest = path.slice(base.length);
  } else if (page === "tasks" || page === "inbox") {
    kind = "task";
    if (taskPeriod(path) !== "any") base = path.slice(0, 1);
    rest = path.slice(base.length);
  } else if (page === "today") {
    if (path[0] === "agenda" && (path[1] === "upcoming" || isDay(path[1]))) base = path.slice(0, 2);
    kind = path[base.length];
    rest = path.slice(base.length + 1);
  }
  const [action, group, id] = rest;
  if ((kind !== "event" && kind !== "task") || (action !== "new" && action !== "edit"))
    return { base };
  return {
    base,
    editor: { kind, action, group, id, key: JSON.stringify([kind, action, group, id]) },
  };
}

export function editorPath(page: Page, base: string[], entry: Entry, zone: string) {
  const onToday = page === "today";
  const destination = onToday
    ? "today"
    : entry.kind === "event"
      ? "calendar"
      : page === "inbox"
        ? "inbox"
        : "tasks";
  const parts = destination === page ? [...base] : [];
  if (onToday) parts.push(entry.kind);
  const day = entry.kind === "event" ? when(entry, zone) : entry.dueDate;
  if (entry.etag) parts.push("edit", entry.kind === "task" ? entry.listId : day!, entry.id);
  else {
    parts.push("new");
    if (entry.kind === "task") parts.push(entry.listId);
    if (day) parts.push(day);
  }
  return { destination, path: parts } as const;
}
