import { expect, it } from "vitest";
import { createDemo } from "../dev/demo";
import type { Activity, QuestionPage, TagDetails } from "../src/shared/types/contracts";

function planner() {
  const demo = createDemo("2026-12-18");
  const request = (path: string, options?: RequestInit) =>
    demo(new Request(new URL("/api/" + path, "https://localhost"), options));
  const history = async (target: string, query = ""): Promise<Activity[]> =>
    (await request("activity?" + query, { headers: { "DayByDay-Target": target } }))
      .json()
      .then((page) => page.items);
  return { request, history };
}

it("renames and removes one shared tag while preserving questions, tag order and exact history", async () => {
  const { request, history } = planner();
  const get = async (path: string) => (await request(path)).json();
  const [{ id }] = (await get("questions/tags?search=work")).items;
  const path = "questions/tags/" + id;
  const linked = async (): Promise<QuestionPage> => get("questions?tagId=" + id);
  const before = await linked();
  const item: TagDetails = await get(path);
  expect(item).toMatchObject({ id, tag: "work", count: 3 });
  expect(before.items).toHaveLength(3);
  const update = (tag: string) =>
    request(path, {
      method: "PUT",
      body: JSON.stringify({ tag, revision: item.revision }),
    });
  expect((await update(" Planning ")).status).toBe(409);
  expect((await update("invalid!")).status).toBe(422);
  expect((await update("Work")).ok).toBe(true);
  expect(await get(path)).toEqual(item);
  expect(await history("tag=" + id)).toEqual([]);
  expect((await update(" Studio ")).ok).toBe(true);
  const renamed: TagDetails = await get(path);
  expect(renamed).toMatchObject({ id, tag: "studio", count: 3 });
  expect(renamed.revision).not.toBe(item.revision);
  expect((await linked()).items).toHaveLength(3);
  expect((await get("questions?tag=work&tagId=" + id)).items).toEqual([]);
  for (const original of before.items) {
    const next = await get("questions/" + original.id);
    expect(next.tags).toEqual(original.tags.map((name) => (name === "work" ? "studio" : name)));
    expect(next.tagIds[next.tags.indexOf("studio")]).toBe(id);
    expect(next.version).toBe(Number(original.version) + 1);
    expect(await history("question=" + original.id)).toMatchObject([{ action: "question_update" }]);
  }
  const remove = (tag: TagDetails) =>
    request(path + "?revision=" + tag.revision, { method: "DELETE" });
  expect((await remove(item)).status).toBe(409);
  expect((await remove(renamed)).ok).toBe(true);
  expect((await request(path)).status).toBe(404);
  expect((await linked()).items).toEqual([]);
  for (const original of before.items) {
    expect(await get("questions/" + original.id)).toMatchObject({
      question: original.question,
      answer: original.answer,
      tags: original.tags.filter((name) => name !== "work"),
      source: "web",
      version: Number(original.version) + 2,
    });
  }
  const [deleted, edited] = await history("tag=" + id);
  expect(deleted.action).toBe("tag_delete");
  expect(edited.action).toBe("tag_update");
  expect((await get("activity?interactionId=" + edited.id)).items[0].changes).toEqual([
    { field: "Tag", before: "work", after: "studio" },
  ]);
});

it("keeps notes after question deletion and gives a reused tag a fresh ID", async () => {
  const { request, history } = planner();
  const draft = { question: "Where should we meet?", answer: null, tags: ["club"] };
  const create = async () =>
    (await request("questions", { method: "POST", body: JSON.stringify(draft) })).json();
  const id = await create();
  const target = "question=" + id;
  const path = "questions/" + id;
  const tag = async () => (await (await request("questions/tags?search=club")).json()).items[0];
  const first = await tag();
  const tagPath = "questions/tags/" + first.id;
  const { revision } = await (await request(tagPath)).json();
  const [creation] = await history(target);
  expect(creation).toMatchObject({ action: "question_create", hasChanges: true });
  await request("activity", {
    method: "POST",
    body: JSON.stringify({ interactionId: creation.id, detail: "Confirm venue." }),
  });
  await request(path, {
    method: "PUT",
    body: JSON.stringify({ ...draft, version: 1, answer: "Workshop" }),
  });
  expect((await request(tagPath + "?revision=" + revision, { method: "DELETE" })).status).toBe(409);
  expect((await request(path + "?version=2", { method: "DELETE" })).ok).toBe(true);
  expect((await request(tagPath)).status).toBe(404);
  expect(await history(target)).toMatchObject([
    { action: "question_delete" },
    { action: "question_update" },
    { action: "activity_append", interactionId: creation.id },
    creation,
  ]);
  await create();
  expect((await tag()).id).not.toBe(first.id);
});

it("looks up the exact event, including its notes, before paging activity", async () => {
  const { request, history } = planner();
  const target = "primary event=brief";
  const path = "planning/calendar/brief";
  expect(await (await request(path)).json()).toMatchObject({ id: "brief", seriesId: "studio" });
  expect(await history("primary event=brief-next")).toEqual([]);
  const [update, creation] = await history(target);
  expect(update).toMatchObject({ action: "event_update", changes: null, hasChanges: true });
  expect(creation.action).toBe("event_create");
  await request("activity", {
    method: "POST",
    body: JSON.stringify({ interactionId: update.id, detail: "Confirmed the room." }),
  });
  expect(await history(target, "limit=1")).toMatchObject([
    { action: "activity_append", interactionId: update.id, detail: "Confirmed the room." },
  ]);
  expect(await history(target, "offset=1&limit=1")).toEqual([update]);
  // A creation is a change too.
  expect(await history(target, "changesOnly=true")).toEqual([update, creation]);
  expect(await history("primary event=brief-next")).toEqual([]);
  expect(await planner().history(target)).toEqual([update, creation]);
});

it("records confirmed event changes and keeps history available after deletion", async () => {
  const { request, history } = planner();
  const path = "planning/calendar/walk";
  const target = "primary event=walk";
  const initial = await (await request(path)).json();
  const complete = () =>
    request(path + "/completion", {
      method: "PUT",
      body: JSON.stringify({ etag: initial.etag, completed: true }),
    });
  expect((await complete()).ok).toBe(true);
  expect((await complete()).status).toBe(409);
  const done = await (await request(path)).json();
  expect(done.completed).toBe(true);
  await request(path, { method: "DELETE", headers: { "If-Match": done.etag } });
  const removed = await request(path);
  expect(removed.status).toBe(404);
  expect(await removed.json()).toEqual({ errorCode: "calendar_event_missing" });
  expect((await history(target)).map((entry) => entry.action)).toEqual([
    "event_delete",
    "event_completion",
  ]);
});

it("finds a task by its ID in any list, revealing only changed fields in an interaction", async () => {
  const { request, history } = planner();
  const target = "list=demo task=supplies";
  const path = "planning/tasks";
  const task = await (await request(path + "/supplies?listId=demo")).json();
  expect(task).toMatchObject({ id: "supplies", listId: "demo" });
  expect((await request(path + "/supplies?listId=reading")).status).toBe(404);
  expect(await (await request(path + "/supplies?listId=@default")).json()).toMatchObject({
    id: "supplies",
    listId: "@default",
  });
  const title = "Pick up art supplies";
  await request(path + "/" + task.id, {
    method: "PUT",
    body: JSON.stringify({ ...task, title }),
  });
  const [edit] = await history(target);
  expect(edit).toMatchObject({ source: "web", changes: null, hasChanges: true });
  expect(await history("list=reading task=other")).toEqual([]);
  const [interaction] = (await (await request("activity?interactionId=" + edit.id)).json()).items;
  expect(interaction.changes).toEqual([{ field: "Title", before: task.title, after: title }]);

  // Deleting its list moves the task. It keeps what was logged before and says where it went.
  await request("planning/task-lists/demo?moveTo=reading", { method: "DELETE" });
  const [moved, earlier] = await history("list=reading task=supplies");
  expect(moved).toMatchObject({ action: "task_update", target: "list=reading task=supplies" });
  expect(earlier.id).toBe(edit.id);
  const [move] = (await (await request("activity?interactionId=" + moved.id)).json()).items;
  expect(move.changes).toEqual([{ field: "List", before: "Demo", after: "Reading" }]);
});
