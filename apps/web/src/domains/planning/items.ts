import { Temporal } from "@js-temporal/polyfill";
import { local, shift, when } from "../../shared/lib/time";
import type { Item } from "../../shared/types/contracts";

export function createItem(kind: Item["kind"], day: string | null, title = ""): Item {
  return {
    id: crypto.randomUUID(),
    version: 0,
    title,
    description: "",
    listName: "",
    tags: "",
    priority: 0,
    dueDate: day,
    startUtc: null,
    endUtc: null,
    kind,
    recurrence: "none",
    completed: false,
    archived: false,
  };
}
export function label(kind: Item["kind"]) {
  return {
    task: "Task",
    event: "Event",
    note: "Note",
  }[kind];
}
export function search(items: Item[], query: string) {
  const normalize = (value: string) =>
    value
      .normalize("NFD")
      .replace(/\p{Diacritic}/gu, "")
      .toLowerCase();
  const text = normalize(query.trim());
  return items.filter((x) =>
    normalize([x.title, x.description, x.listName, x.tags].join(" ")).includes(text),
  );
}
export function byDate(zone: string) {
  return (a: Item, b: Item) =>
    (when(a, zone) ?? "z").localeCompare(when(b, zone) ?? "z") ||
    (a.startUtc ?? "").localeCompare(b.startUtc ?? "") ||
    b.priority - a.priority ||
    a.id.localeCompare(b.id);
}

// Project calendar entries on demand. A projected row always opens the original series.
export function occurrences(items: Item[], first: string, count: number, zone: string) {
  const result: Item[] = [];
  for (const item of items.filter((i) => i.kind === "event" && !i.archived)) {
    const start = when(item, zone);
    if (!start) continue;
    const origin = Temporal.PlainDate.from(start);
    for (let n = 0; n < count; n++) {
      const day = shift(first, n);
      const date = Temporal.PlainDate.from(day);
      const delta = origin.until(date).days;
      if (
        delta < 0 ||
        (delta > 0 &&
          (item.recurrence === "none" ||
            (item.recurrence === "weekly" && delta % 7 !== 0) ||
            (item.recurrence === "monthly" && origin.day !== date.day)))
      )
        continue;
      const add = (iso: string | null) =>
        iso ? local(iso, zone).add({ days: delta }).toInstant().toString() : null;
      result.push({
        ...item,
        dueDate: day,
        startUtc: add(item.startUtc),
        endUtc: add(item.endUtc),
      });
    }
  }
  return result.sort(byDate(zone));
}

export function tasksForToday(items: Item[], today: string, zone: string) {
  return items
    .filter((item) => {
      if (item.archived || item.completed || item.kind !== "task") return false;
      const due = when(item, zone);
      return item.priority === 3 || (due !== null && due <= today);
    })
    .sort(byDate(zone));
}
