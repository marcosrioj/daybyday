import { describe, expect, it } from "vitest";
import { eventDraft, eventFields, newEvent, parseGuests } from "../src/domains/planning/calendar";
import type { CalendarEvent } from "../src/shared/types/contracts";

const zone = "UTC";
const saved = (): CalendarEvent => ({
  ...newEvent("2026-12-21", "Planning"),
  etag: '"v1"',
  attendees: [
    { email: "ana@example.invalid", name: "Ana Souza", response: "accepted", optional: false },
    { email: "li@example.invalid", response: "needsAction", optional: true },
  ],
  attendeeCount: 2,
});

describe("guests of an event", () => {
  it("reads addresses split by lines, commas, semicolons and spaces", () => {
    expect(
      parseGuests("A@Example.invalid, b@example.invalid;\nc@example.invalid  a@example.invalid"),
    ).toEqual({
      emails: ["a@example.invalid", "b@example.invalid", "c@example.invalid"],
      problem: "",
    });
    expect(parseGuests("  \n ")).toEqual({ emails: [], problem: "" });
  });

  it("names the first value that is not an address", () => {
    for (const text of ["plain", "@example.invalid", "a@", "a@b@c", "a<b>@example.invalid", "x@"]) {
      expect(parseGuests("ok@example.invalid " + text).problem, text).toContain(text);
    }
  });

  it("allows at most 200 guests", () => {
    const many = (count: number) =>
      Array.from({ length: count }, (_, i) => `g${i}@example.invalid`).join("\n");
    expect(parseGuests(many(200)).problem).toBe("");
    expect(parseGuests(many(201)).problem).toBe("Use at most 200 guests.");
  });

  it("fills the form with the saved guests", () => {
    expect(eventFields(saved(), zone).guests).toBe("ana@example.invalid\nli@example.invalid");
    expect(eventFields(newEvent("2026-12-21"), zone).guests).toBe("");
  });

  it("leaves guests out of a save that did not change them", () => {
    const item = saved();
    const fields = { ...eventFields(item, zone), title: "Planning, moved" };
    expect(eventDraft(item, fields, zone)).not.toHaveProperty("attendees");
    // A different order or letter case is the same list for the server, but a changed one here.
    expect(
      eventDraft(item, { ...fields, guests: "ANA@example.invalid\nli@example.invalid" }, zone),
    ).not.toHaveProperty("attendees");
  });

  it("keeps the name and answer of a guest who stays and adds the new ones", () => {
    const item = saved();
    const fields = {
      ...eventFields(item, zone),
      guests: "ana@example.invalid, kim@example.invalid",
    };
    expect(eventDraft(item, fields, zone).attendees).toEqual([
      { email: "ana@example.invalid", name: "Ana Souza", response: "accepted", optional: false },
      { email: "kim@example.invalid", response: "needsAction", optional: false },
    ]);
  });

  it("clears every guest when the field is emptied", () => {
    const item = saved();
    const fields = { ...eventFields(item, zone), guests: "" };
    expect(eventDraft(item, fields, zone).attendees).toEqual([]);
  });

  it("sends the guests of a new event", () => {
    const item = newEvent("2026-12-21", "Lunch");
    const fields = { ...eventFields(item, zone), guests: "kim@example.invalid" };
    expect(eventDraft(item, fields, zone).attendees).toEqual([
      { email: "kim@example.invalid", response: "needsAction", optional: false },
    ]);
  });
});
