import { Temporal } from "@js-temporal/polyfill";
import { asInstant, dayOf, local, shift, when } from "../../shared/lib/time";
import type { CalendarEvent, CalendarRecord, CalendarWrite } from "../../shared/types/contracts";

export function newEvent(day: string, title = ""): CalendarEvent {
  return {
    kind: "event",
    id: crypto.randomUUID().replaceAll("-", ""),
    title,
    description: "",
    dueDate: day,
    endDate: shift(day, 1),
    startUtc: null,
    endUtc: null,
    recurring: false,
    readOnly: false,
    etag: "",
  };
}

// Google expands recurring series. Only group the returned instances by their visible days.
export function eventsOnDay(events: CalendarRecord[], day: string, zone: string) {
  const next = shift(day, 1);
  const start = Temporal.PlainDate.from(day).toZonedDateTime(zone).epochMilliseconds;
  const end = Temporal.PlainDate.from(next).toZonedDateTime(zone).epochMilliseconds;
  return events.filter((event) => {
    if (event.startUtc && event.endUtc) {
      return Date.parse(event.startUtc) < end && Date.parse(event.endUtc) > start;
    }
    return (
      !!event.dueDate &&
      event.dueDate <= day &&
      (event.endDate ? event.endDate > day : event.dueDate === day)
    );
  });
}

export function eventFields(item: CalendarEvent, zone: string) {
  const time = (iso: string | null) =>
    iso ? local(iso, zone).toPlainTime().toString({ smallestUnit: "minute" }) : "";
  const date = when(item, zone) ?? "";
  const last = item.endUtc
    ? dayOf(item.endUtc, zone)
    : item.endDate
      ? shift(item.endDate, -1)
      : date;
  return {
    date,
    start: time(item.startUtc),
    end: time(item.endUtc),
    endDate: last === date ? "" : last,
    title: item.title,
    description: item.description,
    recurrence: "none" as "none" | "daily" | "weekly" | "monthly",
  };
}

export function eventDraft(
  item: CalendarEvent,
  fields: ReturnType<typeof eventFields>,
  zone: string,
): CalendarWrite {
  const { date, start, end, endDate, title, description, recurrence } = fields;
  const last = endDate || date;
  if (!date || last < date) throw new RangeError();
  const draft = {
    id: item.id,
    title: title.trim(),
    description,
    zone,
    recurrence: item.etag ? "none" : recurrence,
    ...(item.etag ? { etag: item.etag } : {}),
  };
  if (!start) {
    return { ...draft, dueDate: date, endDate: shift(last, 1), startUtc: null, endUtc: null };
  }

  // Preserve the original instant when an edit leaves a clock field unchanged, including DST folds.
  const initial = eventFields(item, zone);
  const startUtc =
    item.startUtc && date === initial.date && start === initial.start
      ? item.startUtc
      : asInstant(date, start, zone);
  const endUtc =
    item.endUtc && last === (initial.endDate || initial.date) && end === initial.end
      ? item.endUtc
      : asInstant(last, end, zone);
  if (Date.parse(endUtc) <= Date.parse(startUtc)) throw new RangeError();
  return { ...draft, dueDate: null, endDate: null, startUtc, endUtc };
}
