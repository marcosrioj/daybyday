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
// The first instant of a calendar day in the given zone.
export function startOfDay(day: string, zone: string) {
  return Temporal.PlainDate.from(day).toZonedDateTime(zone).toInstant().toString();
}
export function shift(day: string, n: number) {
  return Temporal.PlainDate.from(day).add({ days: n }).toString();
}
export function when(item: CalendarRecord, zone: string) {
  return item.startUtc ? dayOf(item.startUtc, zone) : item.dueDate;
}
