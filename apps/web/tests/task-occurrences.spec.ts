import { expect, test, type Request as BrowserRequest } from "@playwright/test";
import { createDemo } from "../dev/demo";
import { createItem } from "../src/domains/planning/items";
import { fixtures, lists } from "./fixtures";

const today = "2026-12-17";
const dayAction = "Mark this day’s task as done";

test("schedules distinguish dates, never write a preview ID and only toggle the linked task", async ({
  context,
  page,
}, info) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  await page.setViewportSize({ width: 375, height: 800 });
  await page.route("**/api/session", (route) =>
    route.fulfill({
      json: {
        authenticated: true,
        expiresUtc: "2099-01-01T00:00:00Z",
        configured: true,
        connected: true,
        csrf: "unit-test",
        email: "sample@example.invalid",
        occurrencesConnected: true,
        occurrencesConfigured: true,
      },
    }),
  );
  const tasks = [today, "2026-12-24"].map((date, index) => ({
    ...createItem(lists[0], date, "Check workshop supplies"),
    id: "rest-" + index,
    etag: '"v1"',
    webLink: "https://tasks.google.com/task/fixture-" + index,
  }));
  const writes: string[] = [];
  const ranges: string[] = [];
  let taskReads = 0;
  await page.route("**/api/planning/google-tasks**", (route) => {
    const request = route.request();
    const { pathname, searchParams } = new URL(request.url());
    if (request.method() !== "GET") {
      writes.push(pathname);
      expect(request.method()).toBe("PUT");
      expect(pathname).toBe("/api/planning/google-tasks/rest-0/completion");
      const task = tasks[0];
      expect(request.postDataJSON()).toEqual({
        etag: task.etag,
        listId: task.listId,
        dueDate: today,
        completed: !task.completed,
      });
      task.completed = !task.completed;
      task.etag = task.completed ? '"v2"' : '"v3"';
      return route.fulfill({ json: task.id });
    }
    if (pathname.endsWith("/occurrences")) {
      const from = searchParams.get("from")!;
      const to = searchParams.get("to")!;
      ranges.push(from + " " + to);
      const rows = [...tasks, { ...tasks[0], dueDate: "2026-12-31", completed: false }].map(
        (task, index) => ({
          id: "mcp/" + index,
          scheduledDate: task.dueDate!,
          title: task.title,
          webLink: task.webLink,
          recurrence: "Every week on Thursday",
          countLimited: false,
          nextDate: index === 0 ? "2026-12-24" : index === 1 ? null : "2027-01-07",
          completed: task.completed,
          readOnly: true,
          updatedUtc: null,
        }),
      );
      return route.fulfill({
        json: {
          connected: true,
          occurrences: rows.filter((row) => row.scheduledDate >= from && row.scheduledDate < to),
        },
      });
    }
    taskReads++;
    return route.fulfill({ json: { connected: true, lists, tasks } });
  });
  await page.goto("/#/calendar/tasks");
  await page.getByRole("button", { name: "Check schedules" }).click();
  const dialog = page.getByRole("dialog");
  const rows = dialog.getByRole("article");
  await expect(rows).toHaveCount(3);
  await expect(rows.last()).toContainText("Read-only");
  await expect(rows.last().getByRole("button")).toHaveCount(0);
  await expect(rows.first()).toContainText("Every week on Thursday");
  await expect(rows.first().getByRole("button", { name: dayAction })).toBeEnabled();
  const beforeRefresh = { taskReads, ranges: ranges.length };
  await dialog.getByRole("button", { name: "Refresh", exact: true }).click();
  await expect.poll(() => taskReads).toBeGreaterThan(beforeRefresh.taskReads);
  await expect.poll(() => ranges.length).toBeGreaterThan(beforeRefresh.ranges);
  await expect(rows.nth(1).getByRole("button", { name: dayAction })).toHaveCount(0);
  await expect(dialog).toHaveJSProperty("open", true);
  expect(await dialog.evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
  await dialog.getByLabel("Filter schedules").fill("workshop");
  expect(page.url()).not.toContain("workshop");
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("task-schedules.png") });
  await rows.first().getByRole("button", { name: "Complete this occurrence" }).click();
  await expect(rows.first()).toContainText("Completed");
  await expect(rows.first().getByRole("button", { name: dayAction })).toHaveCount(0);
  await expect(rows.nth(1)).toContainText("Open");
  expect(tasks[1].completed).toBe(false);
  await dialog.getByRole("button", { name: "Today", exact: true }).click();
  await expect(rows).toHaveCount(1);
  expect(ranges).toContain(today + " 2026-12-18");
  await rows.first().getByRole("button", { name: "Reopen this occurrence" }).click();
  await expect(
    rows.first().getByRole("button", { name: "Complete this occurrence" }),
  ).toBeVisible();
  await dialog.getByLabel("Starting date").fill("2026-12-31");
  await expect(rows.first()).toContainText("Read-only");
  expect(writes).toHaveLength(2);
  expect(tasks[1].etag).toBe('"v1"');
  await page.goBack();
  await expect(dialog).toHaveCount(0);
  await page.getByRole("link", { name: "Edit task · Check workshop supplies" }).first().click();
  const form = page.getByRole("form", { name: "Google task" });
  await expect(form).toContainText("Every week on Thursday");
  await expect(form).toContainText("only this occurrence");
  expect(writes).toHaveLength(2);
});

test("the day action sends one checked request and never falls back to plain completion", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  await page.setViewportSize({ width: 375, height: 800 });
  const demo = createDemo(today);
  const writes: BrowserRequest[] = [];
  await page.route("**/api/**", async (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname;
    if (path !== "/api/session" && !path.startsWith("/api/planning/google-tasks"))
      return route.fallback();
    if (request.method() !== "GET") {
      writes.push(request);
      if (writes.length === 1)
        return route.fulfill({ status: 502, json: { errorCode: "google_task_next_unconfirmed" } });
    }
    const response = await demo(
      new Request(request.url(), { method: request.method(), body: request.postData() }),
    );
    return route.fulfill({ status: response.status, json: await response.json() });
  });
  await page.goto("/#/calendar/tasks/future");
  const schedules = page.getByRole("dialog");
  const dayButton = schedules.getByRole("button", { name: dayAction });
  await page.getByRole("button", { name: "Check schedules" }).click();
  await expect(dayButton).toHaveCount(1);
  await expect(dayButton).toHaveAccessibleDescription(/2026-12-25/);
  await dayButton.click();
  await expect(schedules.getByRole("alert")).toContainText("No completion request was sent");
  await expect(dayButton).toBeEnabled();
  expect(writes).toHaveLength(1);
  await page.keyboard.press("Escape");
  const title = page.getByText("Read the last chapter", { exact: true });
  await expect(title).toHaveCount(2);
  await page.getByRole("link", { name: "Edit task · Read the last chapter" }).click();
  const editor = page.getByRole("form", { name: "Google task" });
  const action = editor.getByRole("button", { name: dayAction });
  await expect(action).toBeEnabled();
  await editor.getByLabel("Description", { exact: true }).fill("New notes");
  await expect(action).toBeDisabled();
  await expect(editor).toContainText("Save or discard your edits");
  await editor.getByLabel("Description", { exact: true }).clear();
  await editor.getByRole("button", { name: "Detailed" }).click();
  await editor.getByLabel("Status", { exact: true }).selectOption("completed");
  await expect(action).toBeDisabled();
  await editor.getByLabel("Status", { exact: true }).selectOption("open");
  await expect(action).toBeEnabled();
  expect(await editor.evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
  await action.click();
  await expect(editor).toHaveCount(0);
  await expect(title).toHaveCount(1);
  await page.getByRole("button", { name: "Check schedules" }).click();
  await schedules.getByLabel("Filter schedules").fill("chapter");
  const chapters = schedules.getByRole("article").filter({ hasText: "Read the last chapter" });
  await expect(chapters).toHaveCount(2);
  await expect(chapters.first()).toContainText("2026-12-18 · Completed");
  await expect(chapters.last()).toContainText("2026-12-25 · Open");
  await expect(chapters.last()).toContainText("Read-only");
  await expect(dayButton).toHaveCount(0);
  expect(writes).toHaveLength(2);
  for (const write of writes) {
    expect(write.method()).toBe("POST");
    expect(write.headers()["x-csrf"]).toBe("demo");
    expect(new URL(write.url()).pathname).toBe("/api/planning/google-tasks/chapter/complete-day");
    expect(write.postDataJSON()).toEqual({
      etag: '"first"',
      listId: "reading",
      dueDate: "2026-12-18",
      nextDate: "2026-12-25",
    });
  }
});

test("a missing schedule grant leaves regular tasks available and links to Google settings", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const reads: string[] = [];
  page.on("request", (req) => {
    if (req.url().includes("/occurrences")) reads.push(req.url());
  });
  await page.goto("/#/calendar/tasks/future");
  await page.getByRole("button", { name: "Check schedules" }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText("Connect task schedules");
  await dialog.getByRole("button", { name: "Open Google settings" }).click();
  await expect(page.getByRole("heading", { name: "Google Tasks and Calendar" })).toBeVisible();
  expect(reads).toEqual([]);
});
