import { afterEach, describe, expect, it, vi } from "vitest";
import { consumeGoogleResult, googleConsentUrl } from "../src/platform/google";

afterEach(() => vi.unstubAllGlobals());
describe("Google sign-in", () => {
  it("accepts Google consent only when the server callback matches the current origin", () => {
    const consent = "https://accounts.google.com/o/oauth2/v2/auth?redirect_uri=";
    for (const origin of ["https://localhost:7443", "https://example.invalid"]) {
      vi.stubGlobal("location", new URL(origin));
      const valid = consent + encodeURIComponent(origin + "/api/session/google/callback");
      expect(googleConsentUrl(valid)).toBe(valid);
      expect(() => googleConsentUrl(valid.replace(".com", ".com.invalid"))).toThrow();
      expect(() => googleConsentUrl(consent + origin + "/")).toThrow();
      expect(() => googleConsentUrl(valid + "&redirect_uri=https://example.invalid/")).toThrow();
    }
  });

  it("removes the connection failure marker without echoing values", () => {
    vi.stubGlobal("location", new URL("https://example.invalid/?google=failed&detail=unused"));
    const replaceState = vi.fn();
    vi.stubGlobal("history", { replaceState });
    expect(consumeGoogleResult()).toBe("failed");
    expect(replaceState).toHaveBeenCalledWith(null, "", "/");
  });

  it("tells a full installation and a sign-up limit apart and ignores any other marker", () => {
    vi.stubGlobal("history", { replaceState: vi.fn() });
    for (const [marker, expected] of [
      ["full", "full"],
      ["limited", "limited"],
      ["connected", "connected"],
      ["<script>", "failed"],
    ]) {
      vi.stubGlobal("location", new URL("https://example.invalid/?google=" + marker));
      expect(consumeGoogleResult()).toBe(expected);
    }
  });
});
