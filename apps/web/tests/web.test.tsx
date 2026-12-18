import { describe, it, expect, afterEach } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import { PreferencesProvider } from "../src/providers/preferences";
import { ThemePicker } from "../src/shared/ui/theme-picker";
import { asInstant } from "../src/shared/lib/time";
import { conflictingIds } from "../src/domains/planning/outlook";
import { createItem, search, tasksForToday } from "../src/domains/planning/items";
import { eventDraft, eventFields, eventsOnDay, newEvent } from "../src/domains/planning/calendar";
import { readFileSync } from "node:fs";
afterEach(() => {
  cleanup();
  localStorage.clear();
});

it("keeps only presentation preferences in Web Storage", () => {
  localStorage.setItem("dbd.locale", "legacy");
  localStorage.setItem("dbd.zone", "UTC");
  render(
    <PreferencesProvider>
      <ThemePicker />
    </PreferencesProvider>,
  );
  expect(screen.getByRole("radio", { name: "System" })).toBeTruthy();
  expect(screen.queryByRole("textbox")).toBeNull();
  expect(localStorage.getItem("dbd.locale")).toBeNull();
  expect(localStorage.getItem("dbd.zone")).toBe("UTC");
});
describe("calendar", () => {
  const zone = "America/Vancouver";
  const list = { id: "demo", title: "Reading" };
  it("keeps Google task dates optional and searches locally without accents", () => {
    const item = createItem(list, null, "Résumé draft");
    expect(item.dueDate).toBeNull();
    expect(search([item], "resume")).toHaveLength(1);
  });
  it("shows open Google tasks due today or overdue", () => {
    const today = "2026-12-18";
    const due = createItem(list, today, "Workshop");
    const overdue = createItem(list, "2026-12-17", "Read");
    const items = [
      due,
      overdue,
      createItem(list, null),
      createItem(list, "2026-12-19"),
      { ...due, completed: true },
    ];
    expect(tasksForToday(items, today)).toEqual([overdue, due]);
  });

  it("keeps all-day end dates exclusive and covers each visible day", () => {
    const event = { ...newEvent("2026-12-18", "Workshop"), endDate: "2026-12-21" };
    const fields = eventFields(event, zone);
    expect(fields.endDate).toBe("2026-12-20");
    expect(eventDraft(event, fields, zone).endDate).toBe("2026-12-21");
    expect(eventsOnDay([event], "2026-12-20", zone)).toHaveLength(1);
    expect(eventsOnDay([event], "2026-12-21", zone)).toHaveLength(0);
  });

  it("preserves ambiguous instants when only the title changes and excludes midnight boundaries", () => {
    const event = {
      ...newEvent("2024-11-03"),
      startUtc: "2024-11-03T08:30:42Z",
      endUtc: "2024-11-04T08:00:00Z",
    };
    const fields = { ...eventFields(event, zone), title: "Updated" };
    expect(eventDraft(event, fields, zone)).toMatchObject({
      title: "Updated",
      startUtc: event.startUtc,
      endUtc: event.endUtc,
      dueDate: null,
      endDate: null,
    });
    expect(eventsOnDay([event], "2024-11-03", zone)).toHaveLength(1);
    expect(eventsOnDay([event], "2024-11-04", zone)).toHaveLength(0);
  });

  it("rejects ambiguous and missing wall times", () => {
    expect(() => asInstant("2024-11-03", "01:30", zone)).toThrow();
    expect(() => asInstant("2024-03-10", "02:30", zone)).toThrow();
  });
  it("groups only returned instances and excludes touching intervals", () => {
    const event = {
      ...newEvent("2024-03-09"),
      startUtc: "2024-03-09T17:00:00Z",
      endUtc: "2024-03-09T18:00:00Z",
      recurring: true,
    };
    expect(eventsOnDay([event], "2024-03-10", zone)).toHaveLength(0);
    expect(
      conflictingIds([
        event,
        {
          ...event,
          id: "b",
          startUtc: "2024-03-09T18:00:00Z",
          endUtc: "2024-03-09T18:30:00Z",
        },
      ]).size,
    ).toBe(0);
    expect(conflictingIds([event, { ...event, id: "c" }])).toEqual(new Set([event.id, "c"]));
  });
});
function luminance(hex: string) {
  const [r, g, b] = hex
    .slice(1)
    .match(/../g)!
    .map((v) => parseInt(v, 16) / 255)
    .map((v) => (v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}
it("keeps body, actions, selections and errors legible in both themes", () => {
  const css = readFileSync("src/css/app.css", "utf-8");
  const colours = new Map(
    Array.from(
      css.matchAll(/--([\w-]+): light-dark\((#[\da-f]+), (#[\da-f]+)\);/g),
      ([, name, light, dark]) => [name, [light, dark]],
    ),
  );
  colours.set("white", ["#ffffff", "#ffffff"]);

  for (const [foreground, background] of [
    ["ink", "canvas"],
    ["ink", "surface"],
    ["muted", "canvas"],
    ["muted", "surface"],
    ["muted", "soft"],
    ["accent", "canvas"],
    ["accent", "surface"],
    ["white", "primary"],
    ["white", "primary-hover"],
    ["selected-ink", "selected"],
    ["risk", "surface"],
    ["risk", "canvas"],
  ]) {
    for (const theme of [0, 1]) {
      const [hi, lo] = [foreground, background]
        .map((name) => luminance(colours.get(name)![theme]))
        .sort((a, b) => b - a);
      expect((hi + 0.05) / (lo + 0.05), foreground + " / " + background).toBeGreaterThanOrEqual(
        4.5,
      );
    }
  }
});
