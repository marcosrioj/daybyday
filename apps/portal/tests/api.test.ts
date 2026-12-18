import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiFailure, client, getSession, message } from "../src/platform/api";

afterEach(() => vi.unstubAllGlobals());

describe("API contracts", () => {
  it("translates known validation codes and hides server diagnostics", async () => {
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
    expect(message(failure, (pt) => pt)).toBe(
      "Confira a expressão de agendamento e o fuso horário.",
    );
    expect(
      message(new ApiFailure(422, "private sentinel"), (_, en) => en),
    ).toBe("Check the fields and try again.");
  });

  it("reads the one-time Muse token and its revocation as JSON strings", async () => {
    vi.stubGlobal(
      "fetch",
      vi
        .fn()
        .mockResolvedValueOnce(Response.json("test-token"))
        .mockResolvedValueOnce(Response.json("")),
    );
    const api = client(
      { csrf: "", initialized: true, unlocked: true, idleMinutes: 5 },
      vi.fn(),
    );
    await expect(api.grant("example", true)).resolves.toBe("test-token");
    await expect(api.grant("example", false)).resolves.toBe("");
  });
});
