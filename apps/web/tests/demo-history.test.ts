import { expect, it } from "vitest";
import { createDemo } from "../dev/demo";
import type { Activity } from "../src/shared/types/contracts";

function planner() {
  const demo = createDemo("2026-12-18");
  const request = (path: string, options?: RequestInit) =>
    demo(new Request(new URL("/api/" + path, "https://localhost"), options));
  const history = async (target: string, query = ""): Promise<Activity[]> =>
    (await request("activity?" + query, { headers: { "DayByDay-Target": target } })).json();
  return { request, history };
}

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
  expect(await history(target, "changesOnly=true")).toEqual([update]);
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

it("matches task list and ID, revealing only changed fields in an interaction", async () => {
  const { request, history } = planner();
  const target = "list=demo task=supplies";
  const path = "planning/google-tasks";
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
  expect(await history("list=reading task=supplies")).toEqual([]);
  const [interaction] = await (await request("activity?interactionId=" + edit.id)).json();
  expect(interaction.changes).toEqual([{ field: "Title", before: task.title, after: title }]);
});
