import { local, shift } from "../../shared/lib/time";
import type { CalendarEvent, CalendarWrite, Item } from "../../shared/types/contracts";
import { eventDraft, eventFields } from "./calendar";
import { isDay } from "./planning-route";

export function deferTaskDate(item: Item, today: string): string | null {
  const { dueDate, deadline } = item;
  if (item.readOnly || item.completed || !item.id || !item.listId || !item.etag) return null;
  if (!item.title.trim() || item.title.length > 1024 || item.description.length > 8192) return null;
  if (dueDate && !isDay(dueDate)) return null;
  if (!dueDate && deadline && deadline > today) return null;
  const day = dueDate && dueDate > today ? dueDate : today;
  return isDay(day) && day < "9999-12-31" ? shift(day, 1) : null;
}

export function deferEvent(item: CalendarEvent, displayZone: string): CalendarWrite | null {
  const { id, etag, seriesId, dueDate, endDate, startUtc, endUtc } = item;
  if (item.readOnly || item.completed || !id || !etag || !item.title.trim()) return null;
  if (item.title.length > 240 || item.description.length > 10000) return null;
  if (item.recurring && (!seriesId || seriesId === id)) return null;
  if (startUtc || endUtc) {
    if (!startUtc || !endUtc || dueDate || endDate || Date.parse(startUtc) >= Date.parse(endUtc))
      return null;
  } else if (
    !dueDate ||
    !endDate ||
    !isDay(dueDate) ||
    !isDay(endDate) ||
    endDate <= dueDate ||
    endDate === "9999-12-31"
  )
    return null;

  try {
    const fields = eventFields(item, displayZone);
    if (item.zone && fields.zone !== item.zone) return null;
    // The editor displays minutes. A one-day move must also retain seconds and fractions.
    if (startUtc && endUtc) {
      fields.start = local(startUtc, fields.zone).toPlainTime().toString();
      fields.end = local(endUtc, fields.zone).toPlainTime().toString();
    }
    fields.date = shift(fields.date, 1);
    if (fields.endDate) fields.endDate = shift(fields.endDate, 1);
    if (!isDay(fields.date) || (fields.endDate && !isDay(fields.endDate))) return null;
    const draft = eventDraft(item, fields, displayZone);
    return { ...draft, title: item.title };
  } catch (error) {
    // Ask the person to pick a time in the editor if the new clock time is missing or repeated.
    if (error instanceof RangeError) return null;
    throw error;
  }
}
