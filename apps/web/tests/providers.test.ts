import { afterEach, describe, expect, it, vi } from "vitest";
import {
  consentUrl,
  consumeConsentOutcome,
  mailLink,
  webHostName,
} from "../src/platform/providers";

afterEach(() => vi.unstubAllGlobals());

describe("provider consent", () => {
  it("accepts a consent page only when the server callback matches the current origin", () => {
    const consent = "https://accounts.google.com/o/oauth2/v2/auth?redirect_uri=";
    for (const origin of ["https://localhost:7443", "https://example.invalid"]) {
      vi.stubGlobal("location", new URL(origin));
      const valid = consent + encodeURIComponent(origin + "/api/session/google/callback");
      expect(consentUrl("google", valid)).toBe(valid);
      expect(() => consentUrl("google", valid.replace(".com", ".com.invalid"))).toThrow();
      expect(() => consentUrl("google", consent + origin + "/")).toThrow();
      expect(() =>
        consentUrl("google", valid + "&redirect_uri=https://example.invalid/"),
      ).toThrow();
      expect(() => consentUrl("unknown", valid)).toThrow();
    }
  });

  it("removes the marker from the address without echoing values", () => {
    vi.stubGlobal("location", new URL("https://example.invalid/?signin=failed&detail=unused"));
    const replaceState = vi.fn();
    vi.stubGlobal("history", { replaceState });
    expect(consumeConsentOutcome()).toEqual({ kind: "signin", result: "failed" });
    expect(replaceState).toHaveBeenCalledWith(null, "", "/");
  });

  it("tells each known outcome apart and turns any other marker into a failure", () => {
    vi.stubGlobal("history", { replaceState: vi.fn() });
    for (const [query, expected] of [
      ["signin=full", { kind: "signin", result: "full" }],
      ["signin=limited", { kind: "signin", result: "limited" }],
      ["signin=unavailable", { kind: "signin", result: "unavailable" }],
      ["signin=connected", { kind: "signin", result: "failed" }],
      ["integration=connected", { kind: "integration", result: "connected" }],
      ["integration=in-use", { kind: "integration", result: "in-use" }],
      ["integration=<script>", { kind: "integration", result: "failed" }],
      ["other=connected", null],
    ] as const) {
      vi.stubGlobal("location", new URL("https://example.invalid/?" + query));
      expect(consumeConsentOutcome()).toEqual(expected);
    }
  });
});

describe("provider links", () => {
  it("opens a message in the connected account", () => {
    expect(mailLink("google", "sam+mail@example.invalid", "18c0ffee")).toBe(
      "https://mail.google.com/mail/?authuser=sam%2Bmail%40example.invalid#all/18c0ffee",
    );
    expect(mailLink("google", null, "18c0ffee")).toBe("https://mail.google.com/mail/#all/18c0ffee");
    expect(mailLink(null, null, "18c0ffee")).toBeNull();
  });

  it("names only the web pages of a known provider", () => {
    expect(webHostName(new URL("https://calendar.google.com/event"))).toBe("Google");
    expect(webHostName(new URL("https://google.com/"))).toBe("Google");
    expect(webHostName(new URL("https://calendar.google.com.example.invalid/"))).toBeNull();
    expect(webHostName(new URL("https://notgoogle.com/"))).toBeNull();
  });
});
