import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiFailure, client, getSession, message } from "../src/platform/api";

afterEach(() => vi.unstubAllGlobals());
const session = {
  connected: true,
  configured: true,
  email: "owner@example.invalid",
  csrf: "unit-test",
};
describe("API contracts", () => {
  it("uses same-origin CSRF-protected requests for connecting and disconnecting Google", async () => {
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(Response.json("test-url"))
      .mockResolvedValueOnce(Response.json(true));
    vi.stubGlobal("fetch", fetch);
    const api = client(session, () => {});
    await expect(api.connectGoogle({})).resolves.toBe("test-url");
    await expect(api.disconnectGoogle()).resolves.toBe(true);
    for (const method of ["POST", "DELETE"]) {
      expect(fetch).toHaveBeenCalledWith(
        "/api/session/google",
        expect.objectContaining({
          method,
          cache: "no-store",
          redirect: "error",
          credentials: "same-origin",
          headers: { "Content-Type": "application/json", "X-CSRF": session.csrf },
        }),
      );
    }
  });

  it("explains known validation codes and hides server diagnostics", async () => {
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(
        Response.json(
          { errorCode: "bad_schedule", messageError: "private sentinel" },
          { status: 422 },
        ),
      );
    vi.stubGlobal("fetch", fetch);
    const failure = await getSession().catch((error: unknown) => error);
    expect(failure).toBeInstanceOf(ApiFailure);
    expect(message(failure)).toBe("Check the schedule expression and time zone.");
    expect(message(new ApiFailure(422, "private sentinel"))).toBe(
      "Check the fields and try again.",
    );
  });

  it("keeps appended text out of URLs and aborts work after a denied session", async () => {
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(Response.json("row"))
      .mockResolvedValueOnce(Response.json({}, { status: 401 }));
    vi.stubGlobal("fetch", fetch);
    const api = client(session, () => api.dispose());
    const draft = { interactionId: "synthetic", detail: "Confirm with the group." };
    await expect(api.appendActivity(draft)).resolves.toBe("row");
    expect(fetch).toHaveBeenCalledWith(
      "/api/activity",
      expect.objectContaining({
        method: "POST",
        body: JSON.stringify(draft),
        headers: { "Content-Type": "application/json", "X-CSRF": session.csrf },
      }),
    );
    await expect(
      api.activity({ offset: 0, limit: 25 }, new AbortController().signal),
    ).rejects.toThrow();
    expect(api.disposed()).toBe(true);
  });
});
