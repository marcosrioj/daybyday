import { afterEach, describe, expect, it } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { eventDraft, eventFields, newEvent } from "../src/domains/planning/calendar";
import { ProviderLink } from "../src/domains/planning/editor-controls";
import { search } from "../src/domains/planning/items";

const zone = "America/Vancouver";
const fresh = newEvent("2026-12-17", "Planning");
afterEach(cleanup);

describe("Google event editor", () => {
  it("includes the start day and applies only the active recurrence controls", () => {
    const fields = {
      ...eventFields(fresh, zone),
      recurrence: "weekly",
      days: ["MO", "TU"],
      interval: 2,
      ends: "until",
      until: "2027-01-01",
    };
    const weekly = eventDraft(fresh, fields, zone);
    expect(weekly).toMatchObject({
      recurrenceDays: ["MO", "TU", "TH"],
      recurrenceUntil: fields.until,
      recurrenceInterval: 2,
    });
    expect(weekly).not.toHaveProperty("recurrenceCount");
    const yearly = eventDraft(
      fresh,
      { ...fields, recurrence: "yearly", ends: "count", count: 4 },
      zone,
    );
    expect(yearly.recurrenceCount).toBe(4);
    expect(yearly).not.toHaveProperty("recurrenceDays");
    expect(yearly).not.toHaveProperty("recurrenceUntil");
  });

  it("omits unchanged options and never modifies the whole series", () => {
    const instance = {
      ...fresh,
      etag: '"revision"',
      recurring: true,
      visibility: "private",
      colorId: "1",
      location: "Téa shop",
      reminderMode: "custom",
      reminders: [{ method: "email", minutes: 45 }],
    };
    const draft = eventDraft(
      instance,
      {
        ...eventFields(instance, zone),
        visibility: "public",
        recurrence: "weekly",
        colorId: "default",
        location: "",
      },
      zone,
    );
    expect(draft).toMatchObject({ recurrence: "none", colorId: "default", location: "" });
    for (const key of [
      "recurrenceInterval",
      "recurrenceDays",
      "visibility",
      "transparency",
      "reminderMode",
      "reminders",
    ])
      expect(draft).not.toHaveProperty(key);
    expect(search([instance], "tea shop")).toEqual([instance]);
  });

  it("keeps clock values in the event zone and reinterprets only intentional zone changes", () => {
    const timed = {
      ...fresh,
      zone: "America/Toronto",
      startUtc: "2026-12-17T17:30:00Z",
      endUtc: "2026-12-17T18:30:00Z",
      dueDate: null,
      endDate: null,
    };
    const fields = eventFields(timed, zone);
    expect(fields).toMatchObject({ start: "12:30", end: "13:30", zone: "America/Toronto" });
    expect(eventDraft(timed, fields, zone).startUtc).toBe(timed.startUtc);
    expect(eventDraft(timed, { ...fields, zone }, zone).startUtc).toBe("2026-12-17T20:30:00Z");
  });
});

it("rejects unsafe provider links and identifies external task resources", () => {
  render(
    <>
      <ProviderLink href="javascript:void(0)" resource>
        Unsafe
      </ProviderLink>
      <ProviderLink href="https://tasks.google.com.example.invalid/">Impersonation</ProviderLink>
      <ProviderLink href="https://tasks.google.com/">Google Tasks</ProviderLink>
      <ProviderLink href="https://example.invalid/guide" resource>
        Guide
      </ProviderLink>
    </>,
  );
  expect(screen.getAllByRole("link")).toHaveLength(2);
  expect(screen.getByRole("link", { name: "Google Tasks" }).getAttribute("rel")).toContain(
    "noreferrer",
  );
  expect(screen.getByRole("link", { name: /Guide · example.invalid/ })).toBeTruthy();
});
