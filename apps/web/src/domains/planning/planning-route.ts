import { Temporal } from "@js-temporal/polyfill";
import type { Page } from "../../shared/constants/app";
import type { Entry } from "../../shared/types/contracts";
import { when } from "../../shared/lib/time";
import { weekStart, type TaskPeriod } from "./outlook";

const periods: TaskPeriod[] = ["today", "overdue", "new", "next", "future", "undated", "deadline"];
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

// A week opens on its first date. A day selects one date inside that week. The list shows a series
// over 30 days. The task view carries an optional task group such as overdue.
export function calendarBase(path: string[]) {
  if (path[0] === "tasks") return path.slice(0, taskPeriod(path.slice(1)) !== "any" ? 2 : 1);
  if (!["day", "week", "list"].includes(path[0])) return [];
  return path.slice(0, isDay(path[1]) ? 2 : 1);
}

// Choosing a day inside a week is not a new view, so it keeps the scroll position and focus.
export function calendarSection(base: string[], today: string) {
  if (!base.length || base[0] === "day" || base[0] === "week")
    return ["week", weekStart(isDay(base[1]) ? base[1] : today)];
  return base;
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
    // Events keep their short paths. Tasks add a marker because their paths carry the list.
    if (rest[0] === "task") {
      kind = "task";
      rest = rest.slice(1);
    }
  } else if (page === "today") {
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
  const destination = onToday ? "today" : "calendar";
  const parts = destination === page ? [...base] : [];
  if (onToday || entry.kind === "task") parts.push(entry.kind);
  const day = entry.kind === "event" ? when(entry, zone) : entry.dueDate;
  if (entry.etag) parts.push("edit", entry.kind === "task" ? entry.listId : day!, entry.id);
  else {
    parts.push("new");
    if (entry.kind === "task") parts.push(entry.listId);
    if (day) parts.push(day);
  }
  return { destination, path: parts } as const;
}
