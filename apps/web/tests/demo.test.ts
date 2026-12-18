import { describe, expect, it } from "vitest";
import { createDemo } from "../dev/demo";

const day = "2026-12-18";
const tasks = "/api/planning/google-tasks";

function request(path: string, method = "GET", body?: unknown) {
  return new Request(new URL(path, "http://127.0.0.1:5173"), {
    method,
    body: JSON.stringify(body),
  });
}

describe("local UI demo", () => {
  it("models Google Tasks revisions in one page until reload", async () => {
    const demo = createDemo(day);
    const draft = {
      title: "Read agenda",
      description: "",
      listId: "demo",
      dueDate: day,
      completed: false,
    };
    const id = await (await demo(request(tasks, "POST", draft))).json();
    const path = tasks + "/" + id;
    const { tasks: records } = await (await demo(request(tasks))).json();
    const edit = { ...draft, title: "Read the minutes", etag: records[1].etag };
    expect((await demo(request(path, "PUT", edit))).ok).toBe(true);
    expect((await demo(request(path, "PUT", edit))).status).toBe(409);
    const reloaded = createDemo(day);
    expect((await (await reloaded(request(tasks))).json()).tasks).toHaveLength(1);
  });

  it("rejects unsupported actions and stops serving records after locking", async () => {
    const demo = createDemo(day);
    expect((await demo(request("/api/operations/backups", "POST", {}))).status).toBe(501);
    await demo(request("/api/session/lock", "POST", {}));
    expect((await demo(request(tasks))).status).toBe(401);
    expect(await (await demo(request("/api/session"))).json()).toMatchObject({ unlocked: false });
  });
});

it("keeps synthetic Google Calendar events isolated from Google Tasks", async () => {
  const demo = createDemo(day);
  const calendar = "/api/planning/calendar";
  const range = calendar + "?from=2026-12-18&to=2026-12-19&zone=UTC";
  const draft = {
    id: "a".repeat(32),
    title: "Planning workshop",
    description: "",
    dueDate: day,
    endDate: "2026-12-19",
    startUtc: null,
    endUtc: null,
    zone: "UTC",
    recurrence: "none",
  };
  await demo(request(calendar, "POST", draft));
  const { events } = await (await demo(request(range))).json();
  expect(events).toHaveLength(1);
  expect((await (await demo(request(tasks))).json()).tasks).toHaveLength(1);
  expect(
    (await demo(request(calendar + "/" + draft.id, "PUT", { ...draft, etag: '"stale"' }))).status,
  ).toBe(409);
  const remove = request(calendar + "/" + draft.id, "DELETE");
  remove.headers.set("If-Match", events[0].etag);
  expect((await demo(remove)).ok).toBe(true);
  expect((await (await demo(request(range))).json()).events).toHaveLength(0);
});
