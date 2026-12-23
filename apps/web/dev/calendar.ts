import type { CalendarRecord, CalendarWrite, Schema } from "../src/shared/types/contracts";
import type { demoActivity } from "./activity";
import { demoBatch, demoOperations } from "./operations";
import { eventDefaults } from "../src/domains/planning/calendar";
import { defaultZone } from "../src/shared/constants/app";
import { asInstant, dayOf, shift } from "../src/shared/lib/time";

// Simulate the provider contract in memory. The demo keeps one instance per created event.
function examples(today: string) {
  function event(
    id: string,
    title: string,
    offset: number,
    start: string,
    end: string,
    extra: Partial<CalendarRecord> = {},
  ): CalendarRecord {
    const day = shift(today, offset);
    return {
      ...eventDefaults(),
      id,
      title,
      description: "",
      zone: defaultZone,
      startUtc: start ? asInstant(day, start, defaultZone) : null,
      endUtc: end ? asInstant(day, end, defaultZone) : null,
      dueDate: start ? null : day,
      endDate: end ? null : shift(day, 1),
      etag: JSON.stringify(crypto.randomUUID()),
      recurring: Boolean(extra.seriesId),
      readOnly: false,
      ...extra,
    };
  }
  const workshop = {
    seriesId: "studio",
    location: "Studio 4",
    description: "Workshop agenda\nSketch in charcoal\nReview the results",
    attendeeCount: 6,
    reminderMode: "custom",
    reminders: [{ method: "popup", minutes: 30 }],
  };
  return [
    event("brief", "Weekly studio review", 0, "09:30", "10:15", workshop),
    event("walk", "Waterfront walk", 0, "17:00", "18:00", { location: "Public market" }),
    event("delivery", "Art supply delivery", 1, "", "", { transparency: "transparent" }),
    event("club", "Book club", 2, "18:00", "19:30", {
      location: "Central library",
      readOnly: true,
    }),
    event("sketch", "Life drawing class", 4, "13:00", "15:00", { location: "Community centre" }),
    event("brief-next", "Weekly studio review", 7, "09:30", "10:15", workshop),
    event("show", "Open studio", 12, "14:00", "16:30", { location: "Gallery" }),
    event("brief-later", "Weekly studio review", 14, "09:30", "10:15", workshop),
  ];
}

export function demoCalendar(today: string, record?: ReturnType<typeof demoActivity>["record"]) {
  const events = new Map(examples(today).map((entry) => [entry.id, entry]));
  const path = "/api/planning/calendar";
  const operations = demoOperations(
    () => new Map(events),
    (id, before) => {
      if (before) events.set(id, { ...before, etag: JSON.stringify(crypto.randomUUID()) });
      else events.delete(id);
    },
  );
  return async function handle(request: Request): Promise<Response> {
    const url = new URL(request.url);
    if (url.pathname === "/api/planning/history/undo")
      return operations.undo(url.searchParams.get("operation"));
    if (url.pathname === path + "/batch/delete") {
      const items: Schema["CalendarBatchDeleteItemDto"][] = await request.json();
      return operations.change(() =>
        demoBatch(items, ({ id, etag }) =>
          handle(
            new Request(new URL(path + "/" + encodeURIComponent(id), url), {
              method: "DELETE",
              headers: { "If-Match": etag },
            }),
          ),
        ),
      );
    }
    const [eventPath, action] = url.pathname.slice(path.length + 1).split("/");
    const id = decodeURIComponent(eventPath);
    const existing = events.get(id);
    if (request.method === "GET") {
      if (id) {
        return existing && !action
          ? Response.json(existing)
          : Response.json({ errorCode: "calendar_event_missing" }, { status: 404 });
      }
      const from = url.searchParams.get("from")!;
      const to = url.searchParams.get("to")!;
      const zone = url.searchParams.get("zone")!;
      const visible = [...events.values()].filter((entry) => {
        const first = entry.startUtc ? dayOf(entry.startUtc, zone) : entry.dueDate!;
        const last = entry.endUtc ? dayOf(entry.endUtc, zone) : entry.endDate!;
        return first < to && (entry.endUtc ? last >= from : last > from);
      });
      return Response.json({ events: visible });
    }
    if ((id || action) && !existing) return Response.json({}, { status: 404 });
    if (existing?.readOnly) return Response.json({}, { status: 403 });
    if (action && existing) {
      if (action !== "completion" || request.method !== "PUT")
        return Response.json({}, { status: 404 });
      const { etag, completed }: Schema["CalendarCompletionRequestDto"] = await request.json();
      if (etag !== existing.etag) return Response.json({}, { status: 409 });
      events.set(id, { ...existing, completed, etag: JSON.stringify(crypto.randomUUID()) });
      record?.("event_completion", existing, events.get(id));
      return Response.json(id);
    }
    if (request.method === "DELETE" && existing) {
      if (existing.etag !== request.headers.get("If-Match"))
        return Response.json({}, { status: 409 });
      record?.("event_delete", existing);
      return Response.json(events.delete(id));
    }
    const draft: CalendarWrite = await request.json();
    if ((id && id !== draft.id) || existing?.etag !== draft.etag || (!id && events.has(draft.id))) {
      return Response.json({}, { status: 409 });
    }
    const {
      id: eventId,
      title,
      description,
      zone,
      dueDate,
      endDate,
      startUtc,
      endUtc,
      location,
      visibility,
      transparency,
      colorId,
      reminderMode,
      reminders,
    } = draft;
    const initial = existing ?? eventDefaults();
    events.set(draft.id, {
      ...initial,
      id: eventId,
      title,
      description,
      zone,
      dueDate,
      endDate,
      startUtc,
      endUtc,
      location: location ?? initial.location,
      visibility: visibility ?? initial.visibility,
      transparency: transparency ?? initial.transparency,
      colorId: colorId === "default" ? null : (colorId ?? initial.colorId),
      reminderMode: reminderMode ?? initial.reminderMode,
      reminders: reminderMode ? (reminders ?? []) : initial.reminders,
      etag: JSON.stringify(crypto.randomUUID()),
      recurring: existing?.recurring ?? draft.recurrence !== "none",
      readOnly: false,
    });
    record?.(existing ? "event_update" : "event_create", existing, events.get(draft.id));
    return Response.json(draft.id);
  };
}
