import { afterEach, describe, expect, it, vi } from "vitest";
import {
  ApiFailure,
  authenticate,
  client,
  getSession,
  message,
} from "../src/platform/api";

afterEach(() => vi.unstubAllGlobals());

describe("API contracts", () => {
  it("returns an MCP key only from vault creation and keeps it out of unlock", async () => {
    const key = "ab".repeat(32);
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(Response.json(key))
      .mockResolvedValueOnce(Response.json({ required: false, options: null }))
      .mockResolvedValueOnce(Response.json(true));
    vi.stubGlobal("fetch", fetch);
    const setup = {
      bootstrap: "test-code",
      recoveryKey: "test-recovery",
      passphrase: "test passphrase",
    };
    const signal = new AbortController().signal;
    await expect(authenticate("test", setup, signal)).resolves.toBe(key);
    expect(fetch).toHaveBeenNthCalledWith(
      1,
      "/api/session/setup",
      expect.objectContaining({
        method: "POST",
        cache: "no-store",
        headers: { "Content-Type": "application/json", "X-CSRF": "test" },
        body: JSON.stringify(setup),
      }),
    );
    await expect(
      authenticate("test", { passphrase: setup.passphrase }, signal),
    ).resolves.toBeUndefined();
    expect(fetch).toHaveBeenCalledTimes(3);
    expect(JSON.stringify(fetch.mock.calls)).not.toContain(key);
  });

  it("rejects malformed vault creation responses without echoing their contents", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue(Response.json("private sentinel")),
    );
    await expect(
      authenticate(
        "test",
        { bootstrap: "test", recoveryKey: "test", passphrase: "test" },
        new AbortController().signal,
      ),
    ).rejects.toThrow("Invalid setup response");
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
    expect(message(failure)).toBe(
      "Check the schedule expression and time zone.",
    );
    expect(message(new ApiFailure(422, "private sentinel"))).toBe(
      "Check the fields and try again.",
    );
  });

  it("sends the displayed key ID, selected MCP permissions and expiry with CSRF", async () => {
    const current = {
      enabled: true,
      keyId: "initial",
      scopes: ["today:read"],
      createdUtc: "2026-12-17T12:00:00Z",
      expiresUtc: null,
    };
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(Response.json(current))
      .mockResolvedValueOnce(Response.json("test-token"))
      .mockResolvedValueOnce(Response.json(""));
    vi.stubGlobal("fetch", fetch);
    const api = client(
      { csrf: "unit-test", initialized: true, unlocked: true, idleMinutes: 5 },
      vi.fn(),
    );
    await expect(api.mcpAccess()).resolves.toEqual(current);
    const replacement = {
      passphrase: "example",
      enabled: true,
      expectedKeyId: current.keyId,
      scopes: ["planning:read", "automation:read"],
      expiresInDays: 30,
    };
    await expect(api.configureMcpAccess(replacement)).resolves.toBe(
      "test-token",
    );
    expect(fetch).toHaveBeenNthCalledWith(
      2,
      "/api/mcp-access",
      expect.objectContaining({
        method: "POST",
        cache: "no-store",
        headers: { "Content-Type": "application/json", "X-CSRF": "unit-test" },
        body: JSON.stringify(replacement),
      }),
    );
    await expect(
      api.configureMcpAccess({
        ...replacement,
        enabled: false,
        expectedKeyId: "replacement",
        scopes: [],
        expiresInDays: 1,
      }),
    ).resolves.toBe("");
    expect(message(new ApiFailure(422, "invalid_mcp_grant"))).toBe(
      "Check the MCP permissions and key expiry.",
    );
  });
});
