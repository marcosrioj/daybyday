import { expect, test } from "@playwright/test";
import { createItem } from "../src/domains/planning/items";
import { fixtures, lists } from "./fixtures";

const today = "2026-12-17";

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
    return route.fulfill({ json: { connected: true, lists, tasks } });
  });
  await page.goto("/#/tasks");
  await page.getByRole("button", { name: "Check schedules" }).click();
  const dialog = page.getByRole("dialog");
  const rows = dialog.getByRole("article");
  await expect(rows).toHaveCount(3);
  await expect(rows.last()).toContainText("Read-only");
  await expect(rows.last().getByRole("button")).toHaveCount(0);
  await expect(rows.first()).toContainText("Every week on Thursday");
  await expect(dialog).toHaveJSProperty("open", true);
  expect(await dialog.evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
  await dialog.getByLabel("Filter schedules").fill("workshop");
  expect(page.url()).not.toContain("workshop");
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("task-schedules.png") });
  await rows.first().getByRole("button", { name: "Complete this occurrence" }).click();
  await expect(rows.first()).toContainText("Completed");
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
  await page.getByText("Check workshop supplies", { exact: true }).first().click();
  await expect(dialog).toContainText("Every week on Thursday");
  await expect(dialog).toContainText("only this occurrence");
  expect(writes).toHaveLength(2);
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
  await page.goto("/#/tasks/future");
  await page.getByRole("button", { name: "Check schedules" }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText("Connect task schedules");
  await dialog.getByRole("button", { name: "Open Google settings" }).click();
  await expect(page.getByRole("heading", { name: "Google Tasks and Calendar" })).toBeVisible();
  expect(reads).toEqual([]);
});
