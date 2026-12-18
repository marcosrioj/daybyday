import { Temporal } from "@js-temporal/polyfill";
import type { CalendarRecord } from "../types/contracts";
export function local(iso: string, zone: string) {
  return Temporal.Instant.from(iso).toZonedDateTimeISO(zone);
}
export function dayOf(iso: string, zone: string) {
  return local(iso, zone).toPlainDate().toString();
}
export function asInstant(day: string, time: string, zone: string) {
  return Temporal.PlainDateTime.from(day + "T" + time)
    .toZonedDateTime(zone, { disambiguation: "reject" })
    .toInstant()
    .toString();
}
export function shift(day: string, n: number) {
  return Temporal.PlainDate.from(day).add({ days: n }).toString();
}
export function when(item: CalendarRecord, zone: string) {
  return item.startUtc ? dayOf(item.startUtc, zone) : item.dueDate;
}
type Interval = Pick<CalendarRecord, "id" | "startUtc" | "endUtc">;
export function overlaps(a: Interval, b: Interval) {
  return !!(
    a.id !== b.id &&
    a.startUtc &&
    a.endUtc &&
    b.startUtc &&
    b.endUtc &&
    +new Date(a.startUtc) < +new Date(b.endUtc) &&
    +new Date(a.endUtc) > +new Date(b.startUtc)
  );
}
