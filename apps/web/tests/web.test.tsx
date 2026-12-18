import { describe, it, expect, afterEach } from "vitest";
import { render, screen, fireEvent, cleanup } from "@testing-library/react";
import { PreferencesProvider } from "../src/providers/preferences";
import { Access } from "../src/domains/security/access";
import { asInstant, when, overlaps } from "../src/shared/lib/time";
import { createItem, occurrences, search } from "../src/domains/planning/items";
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
    expect(
      screen.getByRole("heading", { name: "Create my vault" }),
    ).toBeTruthy();
    expect(localStorage.getItem("dbd.locale")).toBeNull();
    expect(localStorage.getItem("dbd.zone")).toBe("UTC");
    expect(
      screen.getByLabelText("Vault recovery key").getAttribute("type"),
    ).toBe("password");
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
    expect(occurrences([event], "2024-03-10", 1, zone)[0].startUtc).toBe(
      "2024-03-10T16:00:00Z",
    );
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
it("meets AA contrast for base text pairs and dark mode", () => {
  const css = readFileSync("src/css/app.css", "utf-8").toLowerCase();
  for (const [a, b] of [
    ["#58666a", "#f6f8f7"],
    ["#2a3d45", "#f6f8f7"],
    ["#2f6f73", "#edf4f1"],
    ["#87621d", "#ffffff"],
    ["#e0a838", "#1f3a3d"],
    ["#ffce70", "#334d49"],
    ["#e0a838", "#172b2e"],
    ["#d2dfde", "#1a3134"],
    ["#95d4d4", "#243f43"],
    ["#a3302c", "#f6f8f7"],
    ["#ffafac", "#1a3134"],
  ]) {
    for (const token of [a, b])
      if (token !== "#ffffff") expect(css).toContain(token);
    const [hi, lo] = [a, b].map(luminance).sort((x, y) => y - x);
    expect((hi + 0.05) / (lo + 0.05), a + " / " + b).toBeGreaterThanOrEqual(
      4.5,
    );
  }
});

it("refuses WebAuthn challenges that weaken RP or verification requirements", async () => {
  const { assertKey, registerKey, AuthenticatorError } =
    await import("../src/platform/webauthn");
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
    assertKey(
      { challenge: "AA", rpId: "localhost", userVerification: "preferred" },
      signal,
    ),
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
