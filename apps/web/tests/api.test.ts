import { afterEach, describe, expect, it, vi } from "vitest";
import { eventDraft, eventFields, newEvent } from "../src/domains/planning/calendar";
import { createItem } from "../src/domains/planning/items";
import { ApiFailure, client, getSession, message } from "../src/platform/api";

afterEach(() => vi.unstubAllGlobals());
const session = {
  providers: [{ id: "google", name: "Google" }],
  email: "sam@example.invalid",
  csrf: "unit-test",
};
const task = {
  ...createItem({ id: "list", title: "List" }, "2026-12-18", "Call the studio"),
  id: "ok",
  etag: "v1",
};
describe("API contracts", () => {
  it("reads linked questions by tag ID and writes only the reviewed tag revision", async () => {
    const item = { id: "tag-42", tag: "studio", count: 2, revision: "r/+&=" };
    const path = "/api/questions/tags/" + item.id;
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(Response.json(item))
      .mockResolvedValueOnce(Response.json({ items: [], hasMore: false }))
      .mockResolvedValueOnce(Response.json(true))
      .mockResolvedValueOnce(Response.json(true));
    vi.stubGlobal("fetch", fetch);
    const api = client(session, () => {});
    const signal = new AbortController().signal;
    const headers = { "Content-Type": "application/json", "X-CSRF": session.csrf };
    await expect(api.tag(item.id, signal)).resolves.toEqual(item);
    await api.questions({ tagId: item.id, offset: 0, limit: 5 }, signal);
    await expect(api.renameTag(item, "art")).resolves.toBe(true);
    await expect(api.deleteTag(item)).resolves.toBe(true);
    expect(fetch).toHaveBeenNthCalledWith(1, path, expect.objectContaining({ method: "GET" }));
    expect(fetch).toHaveBeenNthCalledWith(
      2,
      "/api/questions?tagId=tag-42&offset=0&limit=5",
      expect.objectContaining({ method: "GET" }),
    );
    expect(fetch).toHaveBeenNthCalledWith(
      3,
      path,
      expect.objectContaining({
        method: "PUT",
        headers,
        body: JSON.stringify({ tag: "art", revision: item.revision }),
      }),
    );
    expect(fetch).toHaveBeenNthCalledWith(
      4,
      path + "?revision=r%2F%2B%26%3D",
      expect.objectContaining({
        method: "DELETE",
        headers,
        body: undefined,
      }),
    );
    expect(message(new ApiFailure(409, "tag_exists"))).toContain("already exists");
    expect(message(new ApiFailure(404, "tag_not_found"))).toContain("no longer available");
  });

  it("keeps a successful receipt when activity could not be confirmed", async () => {
    const warn = vi.fn();
    const response = Response.json("ok", {
      headers: { "DayByDay-Activity": "unconfirmed", "DayByDay-Operation": "op-1" },
    });
    const fetch = vi.fn().mockResolvedValueOnce(response);
    vi.stubGlobal("fetch", fetch);
    await expect(client(session, () => {}, warn).setTaskCompletion(task, true)).resolves.toEqual({
      kind: "task",
      id: "ok",
      operation: "op-1",
    });
    expect(warn).toHaveBeenCalledOnce();
    expect(fetch).toHaveBeenCalledOnce();
  });

  it("tells a record that was already there from a new one", async () => {
    const fetch = vi.fn(async () =>
      Response.json("held", { headers: { "DayByDay-Existing": "true" } }),
    );
    vi.stubGlobal("fetch", fetch);
    const api = client(session, () => {});
    const blank = newEvent("2026-12-22", "Dentist");
    const event = eventDraft(blank, eventFields(blank, "UTC"), "UTC");
    // What was typed is not in the record that is there, so the editor must stay open.
    for (const create of [api.saveItem({ ...task, id: "" }), api.saveEvent(event)]) {
      const error = await create.then(
        () => null,
        (reason: unknown) => reason,
      );
      expect(message(error)).toContain("Nothing was added");
    }
    const question = await api.createQuestion({ question: "Q?", answer: "New", tags: [] }).then(
      () => null,
      (reason: unknown) => reason,
    );
    expect(message(question)).toContain("already have this question");
    await expect(api.saveItem(task)).resolves.toMatchObject({ kind: "task", id: "held" });
    await expect(api.saveEvent({ ...event, etag: "v1" })).resolves.toMatchObject({
      kind: "event",
      id: "held",
    });
  });

  it("changes several records in one request and tells which ones were refused", async () => {
    const failed = (index: number, code: string) => ({
      index,
      id: null,
      ok: false,
      error: { code, message: "SYNTHETIC-DIAGNOSTIC" },
    });
    const answer = (body: unknown) =>
      Response.json(body, { headers: { "DayByDay-Operation": "op-1" } });
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(
        answer([
          { index: 0, id: "ok", ok: true, etag: "v2" },
          failed(1, "ETAG_CONFLICT"),
          failed(2, "TASK_NOT_FOUND"),
          failed(3, "FORBIDDEN"),
          failed(4, "VALIDATION_ERROR"),
          failed(5, "INTERNAL_ERROR"),
        ]),
      )
      .mockImplementation(async () => answer([{ index: 0, id: "ok", ok: true }]));
    vi.stubGlobal("fetch", fetch);
    const api = client(session, () => {});
    const sent = () => {
      const [path, { method, body }] = fetch.mock.lastCall!;
      return [method, path, JSON.parse(body)];
    };
    const outcome = await api.patchTasks(Array(6).fill(task), { priority: 2 });
    expect(outcome).toEqual({
      kind: "task",
      operation: "op-1",
      problems: [
        "",
        "Changed since you selected it.",
        "No longer exists.",
        "Read-only in the connected account.",
        "This record does not allow the change.",
        "Could not be saved.",
      ],
    });
    // Only the changed field travels, so the rest of the task stays as it is.
    const edit = { id: "ok", task: { priority: 2, etag: "v1" } };
    expect(sent()).toEqual(["PATCH", "/api/planning/tasks/batch", Array(6).fill(edit)]);

    const saved = { operation: "op-1", problems: [""] };
    await expect(api.deleteTasks([task])).resolves.toEqual({ kind: "task", ...saved });
    expect(sent()).toEqual([
      "POST",
      "/api/planning/tasks/batch/delete",
      [{ id: "ok", listId: "list", etag: "v1" }],
    ]);
    const event = { ...newEvent("2026-12-22", "Dentist"), id: "visit", etag: "v4" };
    await expect(api.deleteEvents([event])).resolves.toEqual({ kind: "event", ...saved });
    expect(sent()).toEqual([
      "POST",
      "/api/planning/calendar/batch/delete",
      [{ id: "visit", etag: "v4" }],
    ]);
    const question = {
      id: "one",
      question: "Which hours?",
      answer: null,
      tags: ["work"],
      version: 3,
      source: "web",
      createdUtc: "2026-12-18T00:00:00Z",
      updatedUtc: "2026-12-18T00:00:00Z",
    };
    await expect(api.tagQuestions([{ item: question, tags: ["work", "hours"] }])).resolves.toEqual({
      kind: "question",
      ...saved,
    });
    expect(sent()).toEqual([
      "PUT",
      "/api/questions/batch",
      [
        {
          id: "one",
          entry: { question: "Which hours?", answer: null, tags: ["work", "hours"], version: 3 },
        },
      ],
    ]);
  });

  it("undoes one operation and says when nothing went back", async () => {
    const refuse = (status: number, errorCode: string) =>
      Response.json({ errorCode, message: "SYNTHETIC-DIAGNOSTIC" }, { status });
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(Response.json({ operation: "op-2", restored: ["a", "b"] }))
      .mockResolvedValueOnce(refuse(409, "revision_conflict"))
      .mockResolvedValueOnce(refuse(404, "nothing_to_undo"));
    vi.stubGlobal("fetch", fetch);
    const undo = () => client(session, () => {}).undoChange("task", "op-1");
    await expect(undo()).resolves.toMatchObject({ restored: ["a", "b"] });
    expect(fetch).toHaveBeenLastCalledWith(
      "/api/planning/history/undo?kind=task&operation=op-1",
      expect.objectContaining({ method: "POST" }),
    );
    const problem = () => undo().catch(message);
    expect(await problem()).toContain("Nothing was undone");
    expect(await problem()).toContain("already undone");
  });

  it("sends a write once when the connection is lost", async () => {
    const fetch = vi.fn().mockRejectedValueOnce(new Error("offline"));
    vi.stubGlobal("fetch", fetch);
    await expect(client(session, () => {}).setTaskCompletion(task, true)).rejects.toThrow();
    expect(fetch).toHaveBeenCalledOnce();
  });

  it.each([
    [409, "provider_disconnected", "Settings → Integrations"],
    [409, "provider_reconnect", "sign in again"],
    [409, "integration_in_use", "already connected to another user"],
    [403, "admin_only", "Only an admin"],
    [422, "variable_invalid", "Check the format"],
    [404, "variable_missing", "variable is no longer available"],
    [404, "storage_area_missing", "storage area is no longer available"],
    [503, "storage_unavailable", "File storage is unavailable"],
    [409, "last_admin", "the only admin"],
    [409, "revision_conflict", "review the latest version"],
    [409, "key_change_too_soon", "once a month"],
    [503, "encryption_unavailable", "put the right key back"],
    [409, "backup_busy", "a new encryption key"],
  ])("explains %s %s", (status, code, text) => {
    expect(message(new ApiFailure(status, code))).toContain(text);
  });

  it("uploads the original file as bytes without including its name or contents in the URL", async () => {
    const fetch = vi.fn().mockResolvedValueOnce(Response.json("synthetic-id", { status: 201 }));
    vi.stubGlobal("fetch", fetch);
    const file = new File(["synthetic text"], "sample.daybyday.json");
    await expect(client(session, () => {}).uploadBackup(file)).resolves.toBe("synthetic-id");
    expect(fetch).toHaveBeenCalledWith(
      "/api/backups/upload",
      expect.objectContaining({
        method: "POST",
        body: file,
        cache: "no-store",
        redirect: "error",
        credentials: "same-origin",
        headers: { "Content-Type": "application/octet-stream", "X-CSRF": session.csrf },
      }),
    );
  });

  it("accepts a backup attachment and rejects unexpected download responses", async () => {
    const name = "daybyday-20261217-210000-12345678.daybyday.json";
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(
        new Response("example", {
          headers: {
            "Content-Disposition": 'attachment; filename="' + name + "\"; filename*=UTF-8''" + name,
          },
        }),
      )
      .mockResolvedValueOnce(new Response("other data"))
      .mockResolvedValueOnce(
        new Response("other data", {
          headers: { "Content-Disposition": "attachment; filename=../" + name },
        }),
      );
    vi.stubGlobal("fetch", fetch);
    const api = client(session, () => {});
    const download = await api.downloadBackup("sample");
    expect(download.name).toBe(name);
    expect(await download.file.text()).toBe("example");
    await expect(api.downloadBackup("sample")).rejects.toMatchObject({ code: "invalid_backup" });
    await expect(api.downloadBackup("sample")).rejects.toMatchObject({ code: "invalid_backup" });
  });

  it("uses same-origin CSRF-protected requests for connecting and disconnecting a provider", async () => {
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(Response.json("test-url"))
      .mockResolvedValueOnce(Response.json(true));
    vi.stubGlobal("fetch", fetch);
    const api = client(session, () => {});
    await expect(api.connectIntegration("google")).resolves.toBe("test-url");
    await expect(api.disconnectIntegration("google")).resolves.toBe(true);
    for (const [path, method] of [
      ["/api/integrations/google/connect", "POST"],
      ["/api/integrations/google", "DELETE"],
    ]) {
      expect(fetch).toHaveBeenCalledWith(
        path,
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
          { errorCode: "invalid_detail", messageError: "private sentinel" },
          { status: 422 },
        ),
      );
    vi.stubGlobal("fetch", fetch);
    const failure = await getSession().catch((error: unknown) => error);
    expect(failure).toBeInstanceOf(ApiFailure);
    expect(message(failure)).toBe("Enter up to 2,000 characters of plain text.");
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

describe("user session", () => {
  it("never treats a signed-out status or a malformed session as a login", async () => {
    for (const status of [
      session,
      { ...session, authenticated: true, expiresUtc: null },
      { ...session, authenticated: true, expiresUtc: "2000-01-01T00:00:00Z" },
    ]) {
      vi.stubGlobal("fetch", vi.fn().mockResolvedValue(Response.json(status)));
      await expect(getSession()).rejects.toBeInstanceOf(ApiFailure);
    }
  });
  it("keeps login, provider consent, and logout requests separate and refuses to fetch after disposal", async () => {
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(Response.json("auth"))
      .mockResolvedValueOnce(Response.json("auth"))
      .mockResolvedValueOnce(Response.json(true));
    vi.stubGlobal("fetch", fetch);
    const api = client(session, () => {});
    const login = { provider: "google", returnTo: "/#/calendar/upcoming" };
    await api.login(login);
    await api.connectIntegration("google");
    await api.logout();
    for (const [path, data] of [
      ["session/login", login],
      ["integrations/google/connect", undefined],
      ["session/logout", undefined],
    ]) {
      expect(fetch).toHaveBeenCalledWith(
        "/api/" + path,
        expect.objectContaining({
          method: "POST",
          cache: "no-store",
          credentials: "same-origin",
          redirect: "error",
          body: JSON.stringify(data),
          headers: { "Content-Type": "application/json", "X-CSRF": session.csrf },
        }),
      );
    }
    api.dispose();
    await expect(api.mcpAccess()).rejects.toThrow();
    expect(fetch).toHaveBeenCalledTimes(3);
  });
});
