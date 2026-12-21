import { expect, test, type Page, type Request } from "@playwright/test";
import { newEvent } from "../src/domains/planning/calendar";
import { createItem } from "../src/domains/planning/items";
import { fixtures, lists } from "./fixtures";

const day = "2026-12-17";
const description = "## Supplies\r\n\r\n- [x] Reserve a table\r\n- [ ] Bring chalk";
const checked = description.replace("[ ]", "[x]");
const article = (page: Page) => page.getByRole("article");
const last = (page: Page) => article(page).getByRole("checkbox", { name: "Bring chalk" });
const automatic = (page: Page) => article(page).getByRole("switch", { name: /Auto-complete/ });
const undo = (page: Page) => article(page).getByRole("button", { name: "Undo text change" });

function writesOn(page: Page) {
  const writes: Request[] = [];
  page.on("request", (request) => {
    if (request.method() !== "GET") writes.push(request);
  });
  return writes;
}

async function taskFixture(page: Page, text = description) {
  let version = 1;
  const task = {
    ...createItem(lists[0], day, "Prepare the workshop"),
    id: "chalk",
    etag: '"v1"',
    description: text,
    deadline: "2026-12-20",
  };
  const other = {
    ...task,
    listId: lists[1].id,
    etag: '"v2"',
    description: checked,
    title: "Another list",
    readOnly: true,
  };
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks: [other, task] } }),
  );
  await page.route("**/api/planning/google-tasks/chalk", (route) => {
    const body = route.request().postDataJSON();
    expect(body.etag).toEqual(task.etag);
    task.description = body.description;
    task.etag = `"v${++version}"`;
    return route.fulfill({ json: task.id });
  });
  await page.goto("/#/calendar/task/view/demo/chalk");
  return task;
}

test("checking the last item only offers completion until explicitly accepted", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const writes = writesOn(page);
  const task = await taskFixture(page);
  await page.route("**/api/planning/google-tasks/chalk/completion", (route) => {
    task.completed = true;
    task.etag = '"v3"';
    return route.fulfill({ json: task.id });
  });
  await expect(automatic(page)).not.toBeChecked();
  await last(page).press("Space");
  const finish = article(page).getByRole("button", { name: "Complete this task" });
  await expect(finish).toBeEnabled();
  await expect(undo(page)).toBeVisible();
  expect(writes).toHaveLength(1);
  expect(writes[0].method()).toBe("PUT");
  expect(writes[0].postDataJSON()).toEqual({
    title: task.title,
    listId: task.listId,
    description: checked,
    etag: '"v1"',
    dueDate: day,
    completed: false,
    priority: 0,
    clearDeadline: false,
  });
  await finish.click();
  await expect(article(page).getByRole("button", { name: "Reopen task" })).toBeEnabled();
  expect(writes).toHaveLength(2);
  expect(writes[1].postDataJSON()).toEqual({
    etag: '"v2"',
    listId: task.listId,
    dueDate: day,
    completed: true,
  });
  await expect(undo(page)).toHaveCount(0);
  await page.reload();
  await expect(last(page)).toBeChecked();
  await expect(finish).toHaveCount(0);
  expect(writes).toHaveLength(2);
});

test("table checks update the source row after sorting and filtering", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const writes = writesOn(page);
  const source = [
    "- [x] Reserve a table",
    "",
    "| Material | Ready |",
    "| --- | --- |",
    "| Paper | [x] |",
    "| Chalk | [ ] |",
  ].join("\r\n");
  const done = source.replace("[ ]", "[x]");
  await taskFixture(page, source);
  const record = article(page);
  const rows = record.getByRole("row");
  const box = rows.filter({ hasText: "Chalk" }).getByRole("checkbox");
  const finish = record.getByRole("button", { name: "Complete this task" });
  await expect(record).toContainText("2 of 3 done");
  await record.getByRole("button", { name: "Sort by Material" }).click();
  await expect(rows.nth(1)).toContainText("Chalk");
  await record.getByRole("textbox", { name: "Filter rows" }).fill("Chalk");
  await expect(rows).toHaveCount(2);
  expect(writes).toHaveLength(0);
  await box.click();
  await expect(finish).toBeEnabled();
  await expect(box).toBeChecked();
  await expect(record).toContainText("3 of 3 done");
  expect(writes).toHaveLength(1);
  await box.press("Space");
  await expect(record).toContainText("2 of 3 done");
  await expect(box).not.toBeChecked();
  await expect(finish).toHaveCount(0);
  await undo(page).click();
  await expect(box).toBeChecked();
  await expect(undo(page)).toHaveCount(0);
  await expect(finish).toHaveCount(0);
  expect(writes.map((request) => request.postDataJSON().description)).toEqual([done, source, done]);
});

test("a changed date in the refresh prevents automatic completion", async ({ context, page }) => {
  await fixtures(context);
  const writes = writesOn(page);
  const task = await taskFixture(page);
  await automatic(page).check();
  await page.route("**/api/planning/google-tasks/chalk", (route) => {
    task.dueDate = "2026-12-19";
    return route.fallback();
  });
  await last(page).click();
  await expect(article(page).getByRole("alert")).toContainText("Review the latest details");
  await expect(last(page)).toBeChecked();
  await expect(undo(page)).toHaveCount(0);
  expect(writes).toHaveLength(1);
});

test("leaving during a save never completes the task or edits a different list", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const writes = writesOn(page);
  await taskFixture(page);
  let release!: () => void;
  const pending = new Promise<void>((resolve) => {
    release = resolve;
  });
  await page.route("**/api/planning/google-tasks/chalk", async (route) => {
    await pending;
    return route.fallback();
  });
  await automatic(page).check();
  await last(page).click();
  await expect(last(page)).toBeDisabled();
  await page.goto("/#/calendar/task/view/books/chalk");
  const record = article(page);
  await expect(record.getByRole("heading", { name: "Another list" })).toBeVisible();
  const refreshed = page.waitForResponse((response) =>
    response.url().endsWith("/api/planning/google-tasks"),
  );
  release();
  await refreshed;
  await expect(record.getByRole("checkbox").first()).toBeDisabled();
  await expect(automatic(page)).toHaveCount(0);
  await expect(undo(page)).toHaveCount(0);
  await page.goto("/#/calendar/task/view/demo/chalk");
  await expect(last(page)).toBeChecked();
  await expect(record.getByRole("button", { name: "Complete this task" })).toHaveCount(0);
  expect(writes).toHaveLength(1);
});

test("a failed completion keeps the saved checklist and never replays a write", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const writes = writesOn(page);
  await taskFixture(page);
  await page.route("**/api/planning/google-tasks/chalk/completion", (route) =>
    route.fulfill({ status: 409, json: { errorCode: "revision_conflict" } }),
  );
  await automatic(page).check();
  await last(page).click();
  const alert = article(page).getByRole("alert");
  await expect(alert).toContainText("Checklist saved. Completion could not be confirmed.");
  await expect(alert).toContainText("Concurrent change");
  await expect(last(page)).toBeChecked();
  await page.reload();
  await expect(last(page)).toBeChecked();
  await expect(automatic(page)).toBeChecked();
  await expect(article(page).getByRole("button", { name: "Mark task done" })).toBeEnabled();
  expect(writes).toHaveLength(2);
});

test("a shared event asks once, preserves the selected occurrence and undoes only text", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const writes = writesOn(page);
  const event = {
    ...newEvent(day, "Drawing group"),
    id: "group_20261217",
    etag: '"v1"',
    description,
    attendeeCount: 4,
    recurring: true,
    seriesId: "group",
    zone: "America/Toronto",
    visibility: "private",
    location: "Studio",
    dueDate: null,
    endDate: null,
    startUtc: day + "T14:00:33Z",
    endUtc: day + "T15:00:33Z",
  };
  await page.route("**/api/planning/calendar/group_20261217**", (route) => {
    if (route.request().method() === "GET") return route.fulfill({ json: event });
    const body = route.request().postDataJSON();
    expect(body.etag).toBe(event.etag);
    if (route.request().url().endsWith("/completion")) event.completed = body.completed;
    else event.description = body.description;
    event.etag = '"v' + (writes.length + 1) + '"';
    return route.fulfill({ json: event.id });
  });
  await page.goto("/#/calendar/view/" + event.id);
  await automatic(page).check();
  await last(page).click();
  const dialog = page.getByRole("dialog", { name: "Update shared event" });
  await expect(dialog).toContainText("does not email them");
  await dialog.getByRole("button", { name: "Cancel" }).click();
  await expect(last(page)).not.toBeChecked();
  expect(writes).toHaveLength(0);
  await last(page).click();
  await dialog.getByRole("button", { name: "Save and mark done" }).click();
  await expect(article(page).getByRole("button", { name: "Reopen this occurrence" })).toBeEnabled();
  await expect(undo(page)).toBeEnabled();
  expect(writes).toHaveLength(2);
  expect(writes[0].postDataJSON()).toEqual({
    id: event.id,
    etag: '"v1"',
    title: event.title,
    description: checked,
    zone: event.zone,
    dueDate: null,
    endDate: null,
    startUtc: event.startUtc,
    endUtc: event.endUtc,
    recurrence: "none",
  });
  expect(writes[1].postDataJSON()).toEqual({ etag: '"v2"', completed: true });
  await undo(page).click();
  await dialog.getByRole("button", { name: "Save description" }).click();
  await expect(last(page)).not.toBeChecked();
  expect(writes).toHaveLength(3);
  expect(writes[2].postDataJSON()).toMatchObject({ description, etag: '"v3"' });
  expect(event.completed).toBe(true);
});

test("sorting an answer is local until saved, keeps tags and rejects a stale edit", async ({
  context,
  page,
}) => {
  await fixtures(context, false);
  const writes = writesOn(page);
  const header = "| Item | Qty |\n| --- | --- |\n";
  const answer = header + "| Paper | 10 |\n| Chalk | 2 |\n\n- [ ] Check stock";
  const sorted = header + "| Chalk | 2 |\n| Paper | 10 |\n\n- [ ] Check stock";
  const item = {
    id: "3744ab34-27d9-49f7-97bd-e485f4c51672",
    version: 7,
    question: "Which supplies should I bring?",
    tags: ["art", "weekly"],
    answer,
    source: "web",
    createdUtc: day + "T10:00:00Z",
    updatedUtc: day + "T10:00:00Z",
  };
  await page.route("**/api/questions/" + item.id, (route) => {
    if (route.request().method() === "GET") return route.fulfill({ json: item });
    const body = route.request().postDataJSON();
    expect(body.version).toBe(item.version);
    item.version++;
    if (item.version === 10) {
      item.answer = "- [ ] New instructions";
      return route.fulfill({ status: 409, json: { errorCode: "revision_conflict" } });
    }
    item.answer = body.answer;
    return route.fulfill({ json: true });
  });
  await page.goto("/#/questions/view/" + item.id);
  const record = article(page);
  await record.getByRole("button", { name: "Sort by Qty" }).click();
  await expect(record.getByRole("row").nth(1)).toContainText("Chalk");
  expect(writes).toHaveLength(0);
  await record.getByRole("button", { name: "Save order" }).click();
  await expect(undo(page)).toBeEnabled();
  expect(writes[0].postDataJSON()).toEqual({
    question: item.question,
    tags: item.tags,
    answer: sorted,
    version: 7,
  });
  await undo(page).click();
  await expect(record.getByRole("row").nth(1)).toContainText("Paper");
  await expect(automatic(page)).toHaveCount(0);
  await record.getByRole("checkbox", { name: "Check stock" }).click();
  await expect(record.getByRole("alert")).toContainText("Concurrent change");
  await expect(record.getByRole("checkbox", { name: "New instructions" })).not.toBeChecked();
  await expect(undo(page)).toHaveCount(0);
  expect(writes).toHaveLength(3);
});

test("guests added during the refresh prevent automatic completion", async ({ context, page }) => {
  await fixtures(context);
  const writes = writesOn(page);
  const event = {
    ...newEvent(day, "Drawing workshop"),
    id: "workshop",
    etag: '"v1"',
    description,
    attendeeCount: 0,
  };
  await page.route("**/api/planning/calendar/workshop**", (route) => {
    if (route.request().method() === "GET") return route.fulfill({ json: event });
    event.etag = '"v2"';
    event.description = checked;
    event.attendeeCount = 1;
    return route.fulfill({ json: event.id });
  });
  await page.goto("/#/calendar/view/workshop");
  await automatic(page).check();
  await last(page).click();
  await expect(article(page).getByRole("alert")).toContainText("Review the latest details");
  await expect(last(page)).toBeChecked();
  expect(writes).toHaveLength(1);
});
