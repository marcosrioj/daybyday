import { Temporal } from "@js-temporal/polyfill";
import { shift } from "../../shared/lib/time";
import type { CalendarRecord, Item } from "../../shared/types/contracts";
import { eventsOnDay } from "./calendar";
import { actionDate, isOverdue, taskKey } from "./items";

export type TaskPeriod =
  "any" | "overdue" | "new" | "today" | "next" | "future" | "undated" | "deadline";
export type PlanningTarget = {
  period?: TaskPeriod;
  tasks?: boolean;
  calendarDay?: string;
};

export function taskPeriods(items: Item[], today: string, fresh: ReadonlySet<string> = new Set()) {
  const through = shift(today, 7);
  const filters: { key: TaskPeriod; label: string; matches: (item: Item) => boolean }[] = [
    { key: "any", label: "All dates", matches: () => true },
    {
      key: "overdue",
      label: "Overdue",
      matches: (item) => isOverdue(item, today),
    },
    {
      key: "new",
      label: "New",
      matches: (item) => fresh.has(taskKey(item)),
    },
    { key: "today", label: "Today", matches: (item) => actionDate(item) === today },
    {
      key: "next",
      label: "Next 7 days",
      matches: (item) => {
        const day = actionDate(item);
        return !!day && day > today && day <= through;
      },
    },
    {
      key: "future",
      label: "All future",
      matches: (item) => (actionDate(item) ?? "") > today,
    },
    { key: "undated", label: "No date", matches: (item) => !actionDate(item) },
    { key: "deadline", label: "Has deadline", matches: (item) => !!item.deadline },
  ];
  return filters.map(({ key, label, matches }) => ({ key, label, items: items.filter(matches) }));
}

export function upcomingEvents(events: CalendarRecord[], today: string, now: number) {
  return events.filter((event) => {
    if (event.completed) return false;
    if (event.endUtc) return Date.parse(event.endUtc) > now;
    if (event.endDate) return event.endDate > today;
    return !!event.dueDate && event.dueDate >= today;
  });
}

// Keep the furthest busy end so nested meetings are also marked. Free time never blocks a slot.
export function conflictingIds(events: CalendarRecord[]) {
  const busy = events
    .flatMap(({ id, startUtc, endUtc, transparency }) =>
      startUtc && endUtc && transparency !== "transparent"
        ? [{ id, start: Date.parse(startUtc), end: Date.parse(endUtc) }]
        : [],
    )
    .sort((a, b) => a.start - b.start);
  const conflicts = new Set<string>();
  let longest: (typeof busy)[number] | undefined;
  for (const event of busy) {
    if (longest && event.start < longest.end) {
      conflicts.add(longest.id);
      conflicts.add(event.id);
    }
    if (!longest || event.end > longest.end) longest = event;
  }
  return conflicts;
}

export function daysWithEvents(
  events: CalendarRecord[],
  first: string,
  count: number,
  zone: string,
) {
  return Array.from({ length: count }, (_, index) => {
    const day = shift(first, index);
    return { day, entries: eventsOnDay(events, day, zone) };
  });
}

// The calendar week runs Monday to Sunday and always holds seven days.
export function weekStart(day: string) {
  return shift(day, 1 - Temporal.PlainDate.from(day).dayOfWeek);
}

export function daysLate(day: string, today: string) {
  return Temporal.PlainDate.from(today).since(Temporal.PlainDate.from(day), {
    largestUnit: "days",
  }).days;
}
