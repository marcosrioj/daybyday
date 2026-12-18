import { describe, it, expect, afterEach } from "vitest";
import { render, screen, fireEvent, cleanup } from "@testing-library/react";
import { PreferencesProvider } from "../src/providers/preferences";
import { Access } from "../src/domains/security/access";
import { asInstant, when, overlaps } from "../src/shared/lib/time";
import { createItem, occurrences, search, tasksForToday } from "../src/domains/planning/items";
import { readFileSync } from "node:fs";
afterEach(() => {
  cleanup();
  localStorage.clear();
});

describe("vault", () => {
  it("shows English setup after a legacy locale preference and stores only the time zone", () => {
    localStorage.setItem("dbd.locale", "legacy");
    localStorage.setItem("dbd.zone", "UTC");
    render(
      <PreferencesProvider>
        <Access
          open={() => {}}
          session={{
            initialized: false,
            unlocked: false,
            csrf: "",
            idleMinutes: 5,
          }}
          failed={false}
        />
      </PreferencesProvider>,
    );
    fireEvent.change(screen.getByLabelText("Passphrase", { exact: true }), {
      target: { value: "private sentinel" },
    });
    expect(screen.getByRole("heading", { name: "Create my vault" })).toBeTruthy();
    expect(localStorage.getItem("dbd.locale")).toBeNull();
    expect(localStorage.getItem("dbd.zone")).toBe("UTC");
    expect(screen.getByLabelText("Vault recovery key").getAttribute("type")).toBe("password");
    expect(JSON.stringify(localStorage)).not.toContain("sentinel");
  });
});
describe("calendar", () => {
  const zone = "America/Vancouver";
  it("keeps undated tasks untimed and searches locally without accents", () => {
    const item = createItem("task", null, "Résumé draft");
    expect(when(item, zone)).toBeNull();
    expect(search([item], "resume")).toHaveLength(1);
  });
  it("shows due and high priority tasks while excluding inactive items and notes", () => {
    const today = "2026-12-18";
    const due = createItem("task", today, "Workshop");
    const overdue = { ...createItem("task", null), startUtc: "2026-12-18T04:00:00Z" };
    const urgent = { ...createItem("task", null), priority: 3 };
    const items = [
      urgent,
      due,
      overdue,
      createItem("note", today),
      createItem("event", today),
      createItem("task", null),
      createItem("task", "2026-12-19"),
      { ...urgent, archived: true },
      { ...urgent, completed: true },
    ];
    expect(tasksForToday(items, today, zone)).toEqual([overdue, due, urgent]);
  });

  it("rejects ambiguous and missing wall times", () => {
    expect(() => asInstant("2024-11-03", "01:30", zone)).toThrow();
    expect(() => asInstant("2024-03-10", "02:30", zone)).toThrow();
  });
  it("projects calendar dates across daylight saving and excludes touching intervals", () => {
    const event = {
      ...createItem("event", "2024-03-09"),
      startUtc: "2024-03-09T17:00:00Z",
      endUtc: "2024-03-09T18:00:00Z",
      recurrence: "daily" as const,
    };
    expect(occurrences([event], "2024-03-10", 1, zone)[0].startUtc).toBe("2024-03-10T16:00:00Z");
    expect(
      overlaps(event, {
        ...event,
        id: "b",
        startUtc: "2024-03-09T18:00:00Z",
        endUtc: "2024-03-09T18:30:00Z",
      }),
    ).toBe(false);
    expect(overlaps(event, { ...event, id: "c" })).toBe(true);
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
    ["blue", "canvas"],
    ["blue", "surface"],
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

it("refuses WebAuthn challenges that weaken RP or verification requirements", async () => {
  const { assertKey, registerKey, AuthenticatorError } = await import("../src/platform/webauthn");
  const signal = new AbortController().signal;
  expect(() =>
    assertKey(
      {
        challenge: "AA",
        rpId: "example.invalid",
        userVerification: "required",
      },
      signal,
    ),
  ).toThrow(AuthenticatorError);
  expect(() =>
    assertKey({ challenge: "AA", rpId: "localhost", userVerification: "preferred" }, signal),
  ).toThrow(AuthenticatorError);
  expect(() =>
    registerKey(
      {
        challenge: "AA",
        rp: { id: "localhost", name: "DayByDay" },
        user: { id: "AA", name: "demo", displayName: "demo" },
        pubKeyCredParams: [],
        authenticatorSelection: { userVerification: "discouraged" },
      },
      signal,
    ),
  ).toThrow(AuthenticatorError);
});
