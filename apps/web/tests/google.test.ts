import { afterEach, describe, expect, it, vi } from "vitest";
import {
  finishGoogleRedirect,
  googleConsentUrl,
  googleRedirect,
  isGoogleHost,
  takeGoogleRedirect,
} from "../src/platform/google";

const session = { csrf: "synthetic", unlocked: true, initialized: true, idleMinutes: 5 };
function localPage(path: string) {
  const replaceState = vi.fn();
  vi.stubGlobal("location", new URL(path, googleRedirect));
  vi.stubGlobal("history", { replaceState });
  return replaceState;
}

afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
  sessionStorage.clear();
});

describe("Google authorization", () => {
  it("only navigates to Google consent with exactly the registered return URI", () => {
    const consent = "https://accounts.google.com/o/oauth2/v2/auth?redirect_uri=";
    const valid = consent + encodeURIComponent(googleRedirect);
    expect(googleConsentUrl(valid)).toBe(valid);
    expect(() => googleConsentUrl(valid.replace(".com", ".com.invalid"))).toThrow();
    expect(() => googleConsentUrl(consent + "https://example.invalid/")).toThrow();
    expect(() => googleConsentUrl(valid + "&redirect_uri=https://example.invalid/")).toThrow();
  });

  it("removes the query before exchanging a code in the unlocked session", async () => {
    const replace = localPage("/?state=first&code=temporary&scope=unused");
    const send = vi.fn().mockResolvedValue(Response.json(true));
    vi.stubGlobal("fetch", send);
    const redirect = takeGoogleRedirect();
    expect(replace).toHaveBeenCalledWith(null, "", "/");
    expect(send).not.toHaveBeenCalled();
    expect(await finishGoogleRedirect(session, redirect!)).toContain("connected");
    expect(send).toHaveBeenCalledExactlyOnceWith(
      "/api/planning/google/connect",
      expect.objectContaining({
        body: JSON.stringify({ code: "temporary", state: "first" }),
        method: "POST",
        redirect: "error",
        headers: expect.objectContaining({ "X-CSRF": session.csrf }),
      }),
    );
    expect(localStorage.length + sessionStorage.length).toBe(0);
  });

  it("never exchanges credentials for an unexpected origin, cancellation or a locked vault", async () => {
    const send = vi.fn();
    vi.stubGlobal("fetch", send);
    const replace = localPage("https://example.invalid/?state=test&code=temporary");
    expect(isGoogleHost()).toBe(false);
    expect(takeGoogleRedirect()).toBeUndefined();
    expect(replace).toHaveBeenCalledWith(null, "", "/");
    localPage("/?error=denied&state=test&code=ignored");
    expect(await finishGoogleRedirect(session, takeGoogleRedirect()!)).toContain("cancelled");
    localPage("/?code=temporary&state=test");
    expect(
      await finishGoogleRedirect({ ...session, unlocked: false }, takeGoogleRedirect()!),
    ).toContain("locked");
    expect(send).not.toHaveBeenCalled();
  });
});
