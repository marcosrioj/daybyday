import { describe, expect, it } from "vitest";
import { newEvent } from "../src/domains/planning/calendar";
import { deferEvent, deferTaskDate } from "../src/domains/planning/defer-day";
import { createItem } from "../src/domains/planning/items";

const zone = "America/Vancouver";
const today = "2026-12-31";
const task = {
  ...createItem({ id: "books", title: "Reading" }, today, "Check the library"),
  id: "library",
  etag: '"v1"',
};
const event = {
  ...newEvent(today, "Studio review"),
  id: "studio",
  etag: '"v2"',
  description: "Bring notes",
};
const timed = {
  ...event,
  dueDate: null,
  endDate: null,
  zone: "America/Toronto",
  startUtc: "2026-03-07T13:30:27.1234567Z",
  endUtc: "2026-03-07T15:00:33.7654321Z",
};

describe("Defer one day", () => {
  it("moves overdue, unscheduled and current tasks to tomorrow and future tasks one day ahead", () => {
    for (const dueDate of [null, "2026-12-17", today]) {
      expect(deferTaskDate({ ...task, dueDate }, today)).toBe("2027-01-01");
    }
    const future = { ...task, dueDate: "2028-02-28", deadline: "2028-02-28" };
    expect(deferTaskDate(future, today)).toBe("2028-02-29");
    expect(future.deadline).toBe("2028-02-28");
  });

  it("leaves a future deadline without a scheduled date alone", () => {
    expect(deferTaskDate({ ...task, dueDate: null, deadline: "2027-02-01" }, today)).toBeNull();
    expect(deferTaskDate({ ...task, dueDate: null, deadline: today }, today)).toBe("2027-01-01");
  });

  it("moves all-day boundaries together, keeping the exclusive end and original text", () => {
    const original = {
      ...event,
      endDate: "2027-01-04",
      title: "  Studio review ",
    };
    expect(deferEvent(original, zone)).toEqual({
      id: original.id,
      etag: original.etag,
      title: original.title,
      description: original.description,
      zone,
      recurrence: "none",
      dueDate: "2027-01-01",
      endDate: "2027-01-05",
      startUtc: null,
      endUtc: null,
    });
    expect(original.dueDate).toBe(today);
  });

  it("keeps the clocks and sub-second precision in the event zone across a spring change", () => {
    const occurrence = {
      ...timed,
      recurring: true,
      seriesId: "weekly",
      visibility: "private",
    };
    expect(deferEvent(occurrence, "UTC")).toEqual({
      id: timed.id,
      etag: timed.etag,
      title: timed.title,
      description: timed.description,
      zone: timed.zone,
      recurrence: "none",
      dueDate: null,
      endDate: null,
      startUtc: "2026-03-08T12:30:27.1234567Z",
      endUtc: "2026-03-08T14:00:33.7654321Z",
    });
  });

  it("moves both clocks independently on a multi-day event using the workspace zone if needed", () => {
    const overnight = {
      ...timed,
      zone: null,
      startUtc: "2026-10-31T00:30:00Z",
      endUtc: "2026-10-31T14:00:00Z",
    };
    expect(deferEvent(overnight, "America/Toronto")).toMatchObject({
      zone: "America/Toronto",
      startUtc: "2026-11-01T00:30:00Z",
      endUtc: "2026-11-01T15:00:00Z",
    });
  });

  it("skips a clock time that would be missing or repeated at either boundary", () => {
    const gap = { ...timed, startUtc: "2026-03-07T07:15:00Z" };
    const fold = {
      ...timed,
      startUtc: "2026-10-31T04:00:00Z",
      endUtc: "2026-10-31T05:45:00Z",
    };
    expect(deferEvent(gap, zone)).toBeNull();
    expect(deferEvent(fold, zone)).toBeNull();
  });

  it("refuses incomplete, unsupported or out-of-range changes", () => {
    for (const change of [
      { readOnly: true },
      { completed: true },
      { id: "" },
      { etag: "" },
      { title: " " },
      { dueDate: "2026-02-30" },
      { description: "x".repeat(10001) },
    ]) {
      expect(deferTaskDate({ ...task, ...change }, today)).toBeNull();
      expect(deferEvent({ ...event, ...change }, zone)).toBeNull();
    }
    expect(deferTaskDate({ ...task, dueDate: "9999-12-31" }, today)).toBeNull();
    expect(deferEvent({ ...event, endDate: "9999-12-31" }, zone)).toBeNull();
    expect(deferEvent({ ...event, recurring: true }, zone)).toBeNull();
    expect(deferEvent({ ...event, recurring: true, seriesId: event.id }, zone)).toBeNull();
    expect(deferEvent({ ...timed, zone: "Invalid/Zone" }, zone)).toBeNull();
    expect(deferEvent({ ...timed, startUtc: null }, zone)).toBeNull();
    expect(deferEvent({ ...timed, endUtc: timed.startUtc }, zone)).toBeNull();
  });
});
