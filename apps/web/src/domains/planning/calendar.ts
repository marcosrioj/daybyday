import { Temporal } from "@js-temporal/polyfill";
import { asInstant, dayOf, local, shift, when } from "../../shared/lib/time";
import type { CalendarEvent, CalendarRecord, CalendarWrite } from "../../shared/types/contracts";

export function eventDefaults() {
  return {
    location: "",
    zone: null,
    visibility: "default",
    transparency: "opaque",
    colorId: null,
    reminderMode: "default",
    reminders: [],
    attendeeCount: 0,
    completed: false,
    seriesId: null,
    webLink: null,
    meetingLink: null,
    attachmentCount: 0,
    syncState: "local_only",
  };
}

export function newEvent(day: string, title = ""): CalendarEvent {
  return {
    ...eventDefaults(),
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

export function eventFields(item: CalendarEvent, displayZone: string) {
  const zone = eventZone(item.zone, displayZone);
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
    zone,
    location: item.location ?? "",
    visibility: item.visibility ?? "default",
    transparency: item.transparency ?? "opaque",
    colorId: item.colorId ?? "default",
    reminderMode: item.reminderMode ?? "default",
    reminders: item.reminders?.length ? item.reminders : [{ method: "popup", minutes: 10 }],
    guests: (item.attendees ?? []).map((guest) => guest.email).join("\n"),
    recurrence: "none",
    interval: 1,
    days: [] as string[],
    ends: "never",
    count: 10,
    until: "",
  };
}

function eventZone(zone: string | null, fallback: string) {
  if (!zone) return fallback;
  try {
    new Intl.DateTimeFormat("en-CA", { timeZone: zone });
    return zone;
  } catch {
    return fallback;
  }
}

export type EventFields = ReturnType<typeof eventFields>;

export const maxGuests = 200;

// The guests typed in the form: addresses separated by lines, commas, semicolons or spaces. The rules match the
// server's, which also lower-cases each address and keeps one of any repeats.
export function parseGuests(text: string): { emails: string[]; problem: string } {
  const emails: string[] = [];
  for (const raw of text.split(/[\s,;]+/).filter(Boolean)) {
    const email = raw.toLowerCase();
    const at = email.indexOf("@");
    if (
      email.length < 3 ||
      email.length > 320 ||
      at < 1 ||
      at !== email.lastIndexOf("@") ||
      at === email.length - 1 ||
      /[<>]/.test(email)
    ) {
      return { emails: [], problem: `"${raw}" is not an email address.` };
    }
    if (!emails.includes(email)) emails.push(email);
  }
  if (emails.length > maxGuests) {
    return { emails: [], problem: `Use at most ${maxGuests} guests.` };
  }
  return { emails, problem: "" };
}

export const weekdays = ["MO", "TU", "WE", "TH", "FR", "SA", "SU"];
export function weekday(date: string) {
  return weekdays[Temporal.PlainDate.from(date).dayOfWeek - 1];
}

function repeatRule(item: CalendarEvent, fields: EventFields): Partial<CalendarWrite> {
  const { recurrence, interval, date, days, ends, count, until } = fields;
  if (item.etag || recurrence === "none") return {};
  const firstDay = weekday(date);
  return {
    recurrenceInterval: interval,
    ...(recurrence === "weekly" && {
      recurrenceDays: weekdays.filter((day) => day === firstDay || days.includes(day)),
    }),
    ...(ends === "count" && { recurrenceCount: count }),
    ...(ends === "until" && { recurrenceUntil: until }),
  };
}

// Leave unchanged Google settings alone, especially series-wide visibility.
function changedSettings(
  item: CalendarEvent,
  fields: EventFields,
  initial: EventFields,
): Partial<CalendarWrite> {
  const { location, visibility, transparency, colorId, reminderMode, reminders } = fields;
  const guests = parseGuests(fields.guests).emails;
  const before = parseGuests(initial.guests).emails;
  const guestsChanged =
    guests.length !== before.length || guests.some((email, i) => email !== before[i]);
  const remindersChanged =
    reminders.length !== initial.reminders.length ||
    reminders.some(
      ({ method, minutes }, index) =>
        method !== initial.reminders[index]?.method ||
        minutes !== initial.reminders[index]?.minutes,
    );
  return {
    // Guests who stay keep their name and answer. Only a changed list is sent.
    ...(guestsChanged && {
      attendees: guests.map(
        (email) =>
          item.attendees?.find((guest) => guest.email.toLowerCase() === email) ?? {
            email,
            response: "needsAction",
            optional: false,
          },
      ),
    }),
    ...(location !== initial.location && { location }),
    ...(!item.recurring && visibility !== initial.visibility && { visibility }),
    ...(transparency !== initial.transparency && { transparency }),
    ...(colorId !== initial.colorId && { colorId }),
    ...(reminderMode !== initial.reminderMode || (reminderMode === "custom" && remindersChanged)
      ? { reminderMode, ...(reminderMode === "custom" && { reminders }) }
      : {}),
  };
}

export function eventDraft(
  item: CalendarEvent,
  fields: EventFields,
  displayZone: string,
): CalendarWrite {
  const { date, start, end, endDate, title, description, recurrence, zone } = fields;
  const initial = eventFields(item, displayZone);
  const last = endDate || date;
  if (!date || last < date) throw new RangeError();
  const draft = {
    id: item.id,
    title: title.trim(),
    description,
    zone,
    recurrence: item.etag ? "none" : recurrence,
    ...repeatRule(item, fields),
    ...changedSettings(item, fields, initial),
    ...(item.etag ? { etag: item.etag } : {}),
  };
  if (!start) {
    return { ...draft, dueDate: date, endDate: shift(last, 1), startUtc: null, endUtc: null };
  }

  // Preserve the original instant when an edit leaves a clock field unchanged, including DST folds.
  const sameZone = zone === initial.zone;
  const startUtc =
    sameZone && item.startUtc && date === initial.date && start === initial.start
      ? item.startUtc
      : asInstant(date, start, zone);
  const endUtc =
    sameZone && item.endUtc && last === (initial.endDate || initial.date) && end === initial.end
      ? item.endUtc
      : asInstant(last, end, zone);
  if (Date.parse(endUtc) <= Date.parse(startUtc)) throw new RangeError();
  return { ...draft, dueDate: null, endDate: null, startUtc, endUtc };
}
