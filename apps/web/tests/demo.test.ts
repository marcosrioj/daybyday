import { describe, expect, it } from "vitest";
import type { CalendarRecord, TaskRecord } from "../src/shared/types/contracts";
import { createDemo } from "../dev/demo";

const day = "2026-12-18";
const tasks = "/api/planning/tasks";

function request(path: string, method = "GET", body?: unknown) {
  return new Request(new URL(path, "http://127.0.0.1:5173"), {
    method,
    body: JSON.stringify(body),
  });
}

describe("local UI demo", () => {
  it("models task revisions in one page until reload", async () => {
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
    const edit = {
      ...draft,
      title: "Read the minutes",
      etag: records.find((row: TaskRecord) => row.id === id).etag,
    };
    expect((await demo(request(path, "PUT", edit))).ok).toBe(true);
    expect((await demo(request(path, "PUT", edit))).status).toBe(409);
    const reloaded = createDemo(day);
    expect((await (await reloaded(request(tasks))).json()).tasks).not.toContainEqual(
      expect.objectContaining({ id }),
    );
  });

  it("completes a repeating task and opens it once on its next date", async () => {
    const demo = createDemo(day);
    const read = async (): Promise<TaskRecord[]> =>
      (await (await demo(request(tasks))).json()).tasks;
    const chapter = (await read()).find((task) => task.id === "chapter")!;
    const path = tasks + "/" + chapter.id;
    const nextDate = "2026-12-26";
    const next = async () =>
      (await demo(request(tasks + "/occurrences?from=" + nextDate + "&to=2026-12-27"))).json();
    expect((await next()).occurrences).toEqual([
      {
        id: chapter.id,
        listId: chapter.listId,
        title: chapter.title,
        scheduledDate: nextDate,
        recurrence: "RRULE:FREQ=WEEKLY",
      },
    ]);
    const before = await read();
    const { etag, listId, dueDate } = chapter;
    const complete = () =>
      demo(request(path + "/completion", "PUT", { etag, listId, dueDate, completed: true }));
    expect((await complete()).ok).toBe(true);
    const after = await read();
    expect(after.find((task) => task.id === chapter.id)?.completed).toBe(true);
    const added = after.filter((task) => !before.some((row) => row.id === task.id));
    expect(added).toMatchObject([{ title: chapter.title, dueDate: nextDate, completed: false }]);
    expect((await next()).occurrences).toMatchObject([{ id: added[0].id }]);
    expect((await complete()).status).toBe(409);
  });

  it("keeps local answers and tag counts consistent across revisions", async () => {
    const demo = createDemo(day);
    const path = "/api/questions";
    const tagPath = path + "/tags?search=studio";
    const draft = { question: "When do I work?", tags: ["studio"] };
    const id = await (await demo(request(path, "POST", draft))).json();
    const detail = path + "/" + id;
    expect(await (await demo(request(detail))).json()).toMatchObject({ answer: null });
    expect(
      (await (await demo(request(path + "?tag=Studio&unanswered=true"))).json()).items,
    ).toHaveLength(1);
    expect((await (await demo(request(tagPath))).json()).items).toEqual([
      { id: expect.any(String), tag: "studio", count: 1 },
    ]);
    const update = { ...draft, answer: "Wednesday", version: 1 };
    expect((await demo(request(detail, "PUT", update))).ok).toBe(true);
    expect((await demo(request(detail + "?version=1", "DELETE"))).status).toBe(409);
    expect((await (await demo(request(path + "?search=wednesday"))).json()).items).toHaveLength(1);
    expect((await demo(request(detail, "PUT", { ...draft, version: 2 }))).ok).toBe(true);
    expect(await (await demo(request(detail))).json()).toMatchObject({ answer: null });
    expect((await demo(request(detail + "?version=3", "DELETE"))).ok).toBe(true);
    expect((await demo(request(detail))).status).toBe(404);
    expect((await (await demo(request(tagPath))).json()).items).toEqual([]);
    expect((await createDemo(day)(request(detail))).status).toBe(404);
  });

  it("shows a connected provider but never starts a sign-in", async () => {
    const demo = createDemo(day);
    expect((await demo(request("/api/integrations/google/connect", "POST"))).status).toBe(501);
    expect(await (await demo(request("/api/integrations"))).json()).toMatchObject([
      { provider: "google", connected: true },
    ]);
  });
});

it("keeps sample events apart from tasks", async () => {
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
  const before = (await (await demo(request(range))).json()).events;
  const tasksBefore = (await (await demo(request(tasks))).json()).tasks;
  await demo(request(calendar, "POST", draft));
  const { events } = await (await demo(request(range))).json();
  expect(events).toHaveLength(before.length + 1);
  expect((await (await demo(request(tasks))).json()).tasks).toEqual(tasksBefore);
  expect(
    (await demo(request(calendar + "/" + draft.id, "PUT", { ...draft, etag: '"stale"' }))).status,
  ).toBe(409);
  const remove = request(calendar + "/" + draft.id, "DELETE");
  remove.headers.set(
    "If-Match",
    events.find((event: CalendarRecord) => event.id === draft.id).etag,
  );
  expect((await demo(remove)).ok).toBe(true);
  expect((await (await demo(request(range))).json()).events).toEqual(before);
});

it("manages task lists in the demo with the server's rules", async () => {
  const demo = createDemo(day);
  const lists = "/api/planning/task-lists";
  const created = await demo(request(lists, "POST", { title: "Errands" }));
  const id = await created.json();
  expect(created.ok).toBe(true);
  expect((await demo(request(lists, "POST", { title: " errands " }))).status).toBe(422);
  expect((await demo(request(lists, "POST", { title: "" }))).status).toBe(422);
  expect((await demo(request(lists + "/" + id, "PUT", { title: "Chores" }))).ok).toBe(true);
  expect((await demo(request(lists + "/" + id, "PUT", { title: "Reading" }))).status).toBe(422);
  const page = await (await demo(request("/api/planning/tasks"))).json();
  expect(page.lists.map((list: { title: string }) => list.title)).toEqual([
    "Demo",
    "Reading",
    "Chores",
  ]);

  // The first list holds the sample task, so it needs a destination.
  const first = page.lists[0].id;
  expect((await demo(request(lists + "/" + first, "DELETE"))).status).toBe(409);
  expect((await demo(request(lists + "/" + first + "?moveTo=" + first, "DELETE"))).status).toBe(
    422,
  );
  expect((await demo(request(lists + "/" + first + "?moveTo=" + id, "DELETE"))).ok).toBe(true);
  const inFirst = page.tasks.filter((task: { listId: string }) => task.listId === first);
  expect(inFirst.length).toBeGreaterThan(0);
  const after = await (await demo(request("/api/planning/tasks"))).json();
  expect(after.lists).toHaveLength(2);
  expect(after.tasks.filter((task: { listId: string }) => task.listId === id)).toHaveLength(
    inFirst.length,
  );
  expect(after.tasks).toHaveLength(page.tasks.length);
  expect((await demo(request(lists + "/" + id + "?deleteTasks=true", "DELETE"))).ok).toBe(true);
  const rest = (await (await demo(request("/api/planning/tasks"))).json()).tasks;
  expect(rest).toHaveLength(page.tasks.length - inFirst.length);
  expect(rest.every((task: { listId: string }) => task.listId !== id)).toBe(true);
  expect((await demo(request(lists + "/missing", "PUT", { title: "x" }))).status).toBe(404);
});

it("starts with a key as a new account does and changes it once a month", async () => {
  const demo = createDemo(day);
  const read = async (path: string) => (await demo(request(path))).json();
  const path = "/api/encryption";
  expect(await read(path)).toEqual({ encrypted: true, available: true });
  expect((await demo(request(path + "/key", "POST"))).ok).toBe(true);
  const { changedUtc, nextChangeUtc } = await read(path);
  expect(Date.parse(nextChangeUtc)).toBeGreaterThan(Date.parse(changedUtc) + 27 * 86_400_000);
  const refused = await demo(request(path + "/key", "POST"));
  expect(refused.status).toBe(409);
  expect(await refused.json()).toEqual({ errorCode: "key_change_too_soon" });
  const [change] = (await read("/api/activity?offset=0&limit=5")).items;
  expect(change).toMatchObject({ action: "encryption_key_change", target: "encryption" });
});

it("keeps an answer about the central memory and the rules for assistants in one page", async () => {
  const demo = createDemo(day);
  const read = async (path: string) => (await demo(request(path))).json();
  const [, waiting] = (await read("/api/oauth/connections")).items;
  expect(waiting).toMatchObject({ centralMemory: null, centralMemoryAskedUtc: null });
  const path = "/api/oauth/connections/" + waiting.id;
  expect((await demo(request(path + "/central-memory", "PUT", { confirmed: true }))).ok).toBe(true);
  expect((await read("/api/oauth/connections")).items[1]).toMatchObject({ centralMemory: true });
  expect((await read("/api/oauth/audit")).items[0]).toMatchObject({
    event: "memory_confirmed",
    detail: "settings",
  });

  const settings = "/api/mcp-access/settings";
  expect(await read(settings)).toEqual({ rules: "", askDays: 30 });
  await demo(request(settings, "PUT", { rules: " Answer in French. ", askDays: 0 }));
  expect(await read(settings)).toEqual({ rules: "Answer in French.", askDays: 0 });
  const [change] = (await read("/api/activity?offset=0&limit=5")).items;
  expect(change).toMatchObject({ action: "mcp_settings_update", target: "assistants" });

  expect((await demo(request(path, "DELETE"))).ok).toBe(true);
  expect((await read("/api/oauth/connections")).items).toHaveLength(1);
  expect((await demo(request(path, "DELETE"))).status).toBe(404);
});
