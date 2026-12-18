import type { CalendarRecord, CalendarWrite } from "../src/shared/types/contracts";
import { dayOf } from "../src/shared/lib/time";

// Simulate the provider contract in memory. The demo keeps one instance per created event.
export function demoCalendar() {
  const events = new Map<string, CalendarRecord>();
  const path = "/api/planning/calendar";
  return async (request: Request) => {
    const url = new URL(request.url);
    const id = decodeURIComponent(url.pathname.slice(path.length + 1));
    const existing = events.get(id);
    if (request.method === "GET") {
      const from = url.searchParams.get("from")!;
      const to = url.searchParams.get("to")!;
      const zone = url.searchParams.get("zone")!;
      const visible = [...events.values()].filter((entry) => {
        const first = entry.startUtc ? dayOf(entry.startUtc, zone) : entry.dueDate!;
        const last = entry.endUtc ? dayOf(entry.endUtc, zone) : entry.endDate!;
        return first < to && (entry.endUtc ? last >= from : last > from);
      });
      return Response.json({ connected: true, events: visible });
    }
    if (id && !existing) return Response.json({}, { status: 404 });
    if (request.method === "DELETE" && existing) {
      if (existing.etag !== request.headers.get("If-Match"))
        return Response.json({}, { status: 409 });
      return Response.json(events.delete(id));
    }
    const draft: CalendarWrite = await request.json();
    if (existing?.etag !== draft.etag || (!id && events.has(draft.id))) {
      return Response.json({}, { status: 409 });
    }
    events.set(draft.id, {
      id: draft.id,
      title: draft.title,
      description: draft.description,
      dueDate: draft.dueDate,
      endDate: draft.endDate,
      startUtc: draft.startUtc,
      endUtc: draft.endUtc,
      etag: JSON.stringify(crypto.randomUUID()),
      recurring: existing?.recurring ?? draft.recurrence !== "none",
      readOnly: false,
    });
    return Response.json(draft.id);
  };
}
