import { expect, test, type Page } from "@playwright/test";
import { createItem } from "../src/domains/planning/items";
import { shift } from "../src/shared/lib/time";
import type { Schema } from "../src/shared/types/contracts";
import { fixtures, lists } from "./fixtures";

const today = "2026-12-17";
type Occurrence = Schema["GoogleTaskOccurrenceDto"];

function weekly(id: string, title: string, scheduledDate: string): Occurrence {
  return {
    id: "mcp/" + id,
    title,
    scheduledDate,
    completed: false,
    recurrence: "Every week",
    countLimited: false,
    nextDate: shift(scheduledDate, 7),
    webLink: "https://tasks.google.com/task/" + id,
    updatedUtc: null,
    readOnly: true,
  };
}

function writable(row: Occurrence) {
  return {
    ...createItem(lists[0], row.scheduledDate, row.title),
    id: "saved",
    etag: '"v1"',
    webLink: row.webLink,
  };
}

async function schedules(page: Page, occurrences: Occurrence[], saved?: Occurrence) {
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks: saved ? [writable(saved)] : [] } }),
  );
  await page.route("**/api/planning/google-tasks/occurrences?*", (route) => {
    const params = new URL(route.request().url()).searchParams;
    const from = params.get("from")!;
    const to = params.get("to")!;
    return route.fulfill({
      json: {
        connected: true,
        occurrences: occurrences.filter(
          (row) => row.scheduledDate >= from && row.scheduledDate < to,
        ),
      },
    });
  });
}

test.beforeEach(async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  await page.route("**/api/session", (route) =>
    route.fulfill({
      json: {
        authenticated: true,
        expiresUtc: "2099-01-01T00:00:00Z",
        configured: true,
        connected: true,
        occurrencesConfigured: true,
        occurrencesConnected: true,
        email: "sample@example.invalid",
        csrf: "unit-test",
      },
    }),
  );
});

test("Today and Tasks count open schedules once and keep day eight outside Next 7 days", async ({
  page,
}, info) => {
  const saved = weekly("paint", "Order paint", "2026-12-21");
  const tomorrow = weekly("keys", "Collect the keys", "2026-12-18");
  const last = weekly("supplies", "Check supplies", "2026-12-24");
  const later = weekly("agenda", "Send the agenda", "2026-12-25");
  const done = weekly("dues", "Pay dues", "2026-12-19");
  await schedules(page, [tomorrow, { ...done, completed: true }, saved, last, later], saved);
  await page.setViewportSize({ width: 1440, height: 960 });
  await page.goto("/#/today");
  const next = page.getByRole("button", { name: /Next 7 days 3/ });
  await expect(next).toBeVisible();
  const future = page.getByRole("region", { name: "Future tasks" });
  await expect(future.getByRole("heading")).toHaveText("Future tasks 4");
  for (const row of [tomorrow, saved, last]) {
    await expect(future.getByText(row.title, { exact: true })).toBeVisible();
  }
  await expect(future.getByText(later.title)).toHaveCount(0);
  await page.evaluate(() => document.fonts.ready);
  const height = await page.getByRole("main").evaluate((area) => area.scrollHeight + 32);
  await page.setViewportSize({ width: 1440, height });
  await page.screenshot({ path: info.outputPath("scheduled-items.png"), fullPage: true });

  await next.click();
  await expect(page).toHaveURL(/#\/tasks\/next$/);
  await expect(page.locator(".week-board")).toHaveCount(0);
  await expect(page.getByText(tomorrow.title, { exact: true })).toBeVisible();
  await expect(page.getByText(saved.title, { exact: true })).toHaveCount(1);
  await expect(page.getByText(last.title, { exact: true })).toBeVisible();
  await expect(page.getByText(later.title)).toHaveCount(0);
  await expect(page.getByText(done.title)).toHaveCount(0);
  await expect(page.getByLabel(/Select task/)).toHaveCount(1);
  await expect(page.getByLabel("Select task · " + saved.title)).toBeEnabled();
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByRole("button", { name: /All future 4/ }).click();
  await expect(page).toHaveURL(/#\/tasks\/future$/);
  await expect(page.getByText(later.title, { exact: true })).toBeVisible();
  await expect(page.getByText(saved.title, { exact: true })).toHaveCount(1);
  await page.getByLabel("Filter", { exact: true }).fill("supplies");
  await expect(page.getByText(last.title, { exact: true })).toBeVisible();
  await expect(page.getByText(saved.title)).toHaveCount(0);
  await expect(page.getByLabel(/Select task/)).toHaveCount(0);
});

test("a future schedule appears on Today even when there are no regular tasks", async ({
  page,
}) => {
  const repeat = weekly("books", "Return books", "2026-12-18");
  await schedules(page, [repeat]);
  await page.goto("/");
  await expect(page.getByRole("button", { name: /Next 7 days 1/ })).toBeVisible();
  const future = page.getByRole("region", { name: "Future tasks" });
  await expect(future.getByText(repeat.title, { exact: true })).toBeVisible();
  await expect(future.getByText("Read-only", { exact: true })).toBeVisible();
  await expect(future.getByRole("button", { name: /Complete or reopen/ })).toHaveCount(0);
  await future.getByRole("button", { name: "View all" }).click();
  await expect(page).toHaveURL(/#\/tasks\/future$/);
  await expect(page.locator(".week-board")).toHaveCount(0);
  await expect(page.getByText(repeat.title, { exact: true })).toBeVisible();
  await expect(page.getByText("Read-only", { exact: true })).toBeVisible();
  await expect(page.getByRole("link", { name: "Open Google Tasks" })).toHaveAttribute(
    "href",
    repeat.webLink!,
  );
  await expect(page.getByRole("button", { name: /Complete or reopen|Defer one day/ })).toHaveCount(
    0,
  );
  await expect(page.getByLabel(/Select task/)).toHaveCount(0);
});

test("opening an overdue repeat from Today offers completion for its original date", async ({
  page,
}, info) => {
  const overdue = weekly("review", "Review orders", "2026-12-16");
  await schedules(page, [overdue], overdue);
  await page.setViewportSize({ width: 375, height: 800 });
  await page.goto("/#/today");
  await page.getByRole("link", { name: "Edit task · " + overdue.title }).click();
  const editor = page.getByRole("form", { name: "Google task" });
  const action = editor.getByRole("button", { name: "Mark this day’s task as done" });
  await expect(action).toBeEnabled();
  await expect(action).toHaveAccessibleDescription(/2026-12-16.*2026-12-23/);
  await expect(editor.getByLabel("Scheduled date", { exact: true })).toHaveValue("2026-12-16");
  await page.evaluate(() => document.fonts.ready);
  await expect(action).toBeInViewport({ ratio: 1 });
  await page.screenshot({ path: info.outputPath("task-day-action.png") });
});

test("a failed schedule lookup keeps regular tasks visible and can be retried", async ({
  page,
}) => {
  const saved = weekly("paper", "Order paper", "2026-12-18");
  const preview = weekly("ink", "Order ink", "2026-12-19");
  await schedules(page, [saved, preview], saved);
  await page.route(
    "**/api/planning/google-tasks/occurrences?*",
    (route) =>
      route.fulfill({ status: 502, json: { errorCode: "google_task_occurrences_unavailable" } }),
    { times: 1 },
  );
  await page.goto("/#/tasks/next");
  const retry = page.getByRole("button", { name: "Retry schedules" });
  await expect(retry).toBeEnabled();
  await expect(page.getByText(saved.title, { exact: true })).toBeVisible();
  await expect(page.getByText(preview.title)).toHaveCount(0);
  await retry.click();
  await expect(page.getByText(preview.title, { exact: true })).toBeVisible();
  await expect(page.getByText(saved.title, { exact: true })).toHaveCount(1);
  await expect(retry).toHaveCount(0);
});

test("a regular task returned by Google replaces its schedule preview after day completion", async ({
  page,
}) => {
  const original = weekly("current", "Review orders", "2026-12-16");
  const next = weekly("following", original.title, "2026-12-23");
  await schedules(page, [original, next], original);
  const writes: string[] = [];
  await page.route("**/api/planning/google-tasks/saved/complete-day", async (route) => {
    writes.push(route.request().method());
    expect(route.request().postDataJSON()).toEqual({
      etag: '"v1"',
      listId: lists[0].id,
      dueDate: original.scheduledDate,
      nextDate: next.scheduledDate,
    });
    original.completed = true;
    await route.fulfill({ json: "saved" });
  });
  await page.route("**/api/planning/google-tasks", (route) => {
    if (!original.completed) return route.fallback();
    const tasks = [
      { ...writable(original), completed: true, etag: '"v2"' },
      { ...writable(next), id: "next" },
    ];
    return route.fulfill({ json: { connected: true, lists, tasks } });
  });

  await page.goto("/#/today");
  const future = page.getByRole("region", { name: "Future tasks" });
  const preview = future.getByText("Read-only", { exact: true });
  await expect(preview).toBeVisible();
  await page.getByRole("link", { name: "Edit task · " + original.title }).click();
  const editor = page.getByRole("form", { name: "Google task" });
  await editor.getByRole("button", { name: "Mark this day’s task as done" }).click();
  await expect(editor).toHaveCount(0);
  await expect(future.getByRole("button", { name: /Complete or reopen/ })).toBeEnabled();
  await expect(preview).toHaveCount(0);
  await page.getByRole("button", { name: /Next 7 days 1/ }).click();
  await expect(page.getByText(next.title, { exact: true })).toHaveCount(1);
  await expect(page.getByLabel("Select task · " + next.title)).toBeEnabled();
  expect(writes).toEqual(["POST"]);
});

test("an uncertain day request refreshes both sources without replaying the old task", async ({
  page,
}) => {
  const original = weekly("review", "Review orders", today);
  const next = weekly("review", original.title, "2026-12-24");
  await schedules(page, [original, next], original);
  const writes: string[] = [];
  let taskReads = 0;
  let scheduleReads = 0;
  await page.route("**/api/planning/google-tasks**", (route) => {
    const request = route.request();
    if (request.method() !== "GET") {
      writes.push(request.method() + " " + new URL(request.url()).pathname);
      original.completed = true;
      return route.fulfill({ status: 502, json: { errorCode: "google_task_day_unconfirmed" } });
    }
    if (!original.completed) return route.fallback();
    if (request.url().includes("/occurrences")) {
      scheduleReads++;
      return route.fallback();
    }
    taskReads++;
    const tasks = [{ ...writable(original), completed: true, etag: '"v2"' }];
    return route.fulfill({ json: { connected: true, lists, tasks } });
  });
  await page.goto("/#/today");
  await page.getByRole("link", { name: "Edit task · " + original.title }).click();
  const editor = page.getByRole("article");
  await editor.getByRole("button", { name: "Mark this day’s task as done" }).click();
  await expect(editor.getByRole("alert")).toContainText("Check the selected date in Google Tasks");
  await expect(editor).toContainText(today);
  await expect(editor.getByRole("link", { name: "Open Google Tasks" })).toHaveAttribute(
    "href",
    original.webLink!,
  );
  await expect(editor.getByRole("button", { name: /Mark this day|Save|Delete/ })).toHaveCount(0);
  await expect.poll(() => taskReads).toBeGreaterThan(0);
  await expect.poll(() => scheduleReads).toBeGreaterThan(0);
  await editor.getByRole("button", { name: "Back to planner" }).click();
  await expect(page.getByRole("button", { name: /Tasks today 0/ })).toBeVisible();
  await expect(page.getByRole("button", { name: /Next 7 days 1/ })).toBeVisible();
  expect(writes).toEqual(["POST /api/planning/google-tasks/saved/complete-day"]);
});

test("a stale task keeps unsaved notes visible and blocks another save or delete", async ({
  page,
}) => {
  const original = weekly("order", "Order paper", today);
  await schedules(page, [original], original);
  const writes: string[] = [];
  await page.route("**/api/planning/google-tasks/saved", (route) => {
    writes.push(route.request().method());
    return route.fulfill({ status: 409, json: { errorCode: "revision_conflict" } });
  });
  await page.route("**/api/planning/google-tasks", (route) =>
    writes.length
      ? route.fulfill({ json: { connected: true, lists, tasks: [] } })
      : route.fallback(),
  );
  // A deep link doesn't have the in-memory snapshot provided by clicking a task.
  await page.goto("/#/today/task/edit/" + lists[0].id + "/saved");
  const editor = page.getByRole("form", { name: "Google task" });
  const notes = editor.getByLabel("Description", { exact: true });
  await notes.fill("Bring the sample");
  await editor.getByRole("button", { name: "Save", exact: true }).click();
  await expect(editor.getByRole("alert")).toContainText("Copy any edits");
  await expect(notes).not.toBeEditable();
  await expect(notes).toHaveValue("Bring the sample");
  await expect(editor.getByRole("button", { name: /Mark this day|Save|Delete/ })).toHaveCount(0);
  await editor.evaluate((form: HTMLFormElement) => form.requestSubmit());
  await page.keyboard.press("Escape");
  await expect(page.getByText("Read-only", { exact: true })).toHaveCount(1);
  expect(writes).toEqual(["PUT"]);
});

test("Check schedules flags a separate task even beside a completed repeat", async ({ page }) => {
  const repeated = weekly("delivery", "Check delivery", today);
  const standalone = {
    ...weekly("separate", repeated.title, today),
    recurrence: null,
    nextDate: null,
  };
  const later = { ...standalone, id: "mcp/later", scheduledDate: shift(today, 1) };
  await schedules(page, [{ ...repeated, completed: true }, standalone, later], standalone);
  await page.goto("/#/tasks");
  await page.getByRole("button", { name: "Check schedules" }).click();
  const rows = page.getByRole("dialog").getByRole("article");
  await expect(rows).toHaveCount(3);
  await expect(rows.first()).toContainText("Completed");
  const hint = rows.filter({ hasText: "A repeating task has the same title and date" });
  await expect(hint).toHaveCount(1);
  await expect(hint.getByRole("link", { name: "Open Google Tasks" })).toHaveAttribute(
    "href",
    standalone.webLink!,
  );
  await expect(hint.getByRole("button", { name: /Mark this day/ })).toHaveCount(0);
});
