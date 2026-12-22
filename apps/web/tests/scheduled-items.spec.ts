import { expect, test, type Page } from "@playwright/test";
import { createItem } from "../src/domains/planning/items";
import { shift } from "../src/shared/lib/time";
import type { Schema } from "../src/shared/types/contracts";
import { fixtures, lists } from "./fixtures";

const today = "2026-12-17";
type Occurrence = Schema["TaskOccurrenceDto"];
const rule = "RRULE:FREQ=WEEKLY";

const repeating = (id: string, title: string, dueDate: string) => ({
  ...createItem(lists[0], dueDate, title),
  id,
  etag: '"v1"',
  recurrence: rule,
});
type Repeating = ReturnType<typeof repeating>;

// Answers like the server: a task sits on its own date, and the feed gives the dates its weekly rule falls on.
async function serve(page: Page, tasks: Repeating[], ranges: string[] = []) {
  await page.route("**/api/planning/tasks", (route) =>
    route.request().method() === "GET"
      ? route.fulfill({ json: { lists, tasks } })
      : route.fallback(),
  );
  await page.route("**/api/planning/tasks/occurrences?*", (route) => {
    const params = new URL(route.request().url()).searchParams;
    const from = params.get("from")!;
    const to = params.get("to")!;
    ranges.push(from + " " + to);
    const occurrences = tasks
      .filter((task) => !task.completed)
      .flatMap((task) => {
        const rows: Occurrence[] = [];
        for (let date = task.dueDate!; date < to; date = shift(date, 7))
          if (date >= from)
            rows.push({
              id: task.id,
              listId: task.listId,
              title: task.title,
              scheduledDate: date,
              recurrence: rule,
            });
        return rows;
      });
    return route.fulfill({ json: { occurrences } });
  });
}

test.beforeEach(async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
});

test("Today and Tasks count each coming date once and keep day eight outside Next 7 days", async ({
  page,
}, info) => {
  const paint = repeating("paint", "Order paint", "2026-12-16");
  const supplies = repeating("supplies", "Check supplies", "2026-12-24");
  const agenda = repeating("agenda", "Send the agenda", "2026-12-25");
  await serve(page, [paint, supplies, agenda]);
  await page.setViewportSize({ width: 1440, height: 960 });
  await page.goto("/#/today");
  // The overdue task falls again on December 23 and the second one is on December 24.
  const next = page.getByRole("button", { name: "Tasks in the next 7 days: 2" });
  await expect(next).toBeVisible();
  await next.click();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/next$/);
  const list = page.getByRole("main");
  await expect(list.getByText(paint.title, { exact: true })).toHaveCount(1);
  await expect(list.getByText(supplies.title, { exact: true })).toHaveCount(1);
  await expect(list.getByText(agenda.title)).toHaveCount(0);
  await page.getByRole("button", { name: "Select", exact: true }).click();
  await expect(page.getByLabel(/Select task/)).toHaveCount(1);
  await expect(page.getByLabel("Select task · " + supplies.title)).toBeEnabled();
  await page.getByRole("button", { name: "Done selecting" }).click();
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("scheduled-items.png"), fullPage: true });
});

test("a coming date is a preview that leads back to its task", async ({ page }) => {
  const books = repeating("books", "Return books", "2026-12-16");
  await serve(page, [books]);
  await page.goto("/#/calendar/tasks/next");
  const main = page.getByRole("main");
  await expect(main.getByText("Repeats every week")).toBeVisible();
  await expect(main.getByRole("button", { name: /Complete or reopen|Defer one day/ })).toHaveCount(
    0,
  );
  await main.getByRole("link", { name: books.title }).click();
  await expect(page).toHaveURL(new RegExp("/task/view/" + lists[0].id + "/books$"));
  await expect(page.getByRole("article")).toContainText(books.title);
});

test("completing a repeating task opens it on its next date", async ({ page }) => {
  const orders = repeating("orders", "Review orders", today);
  const tasks = [orders];
  await serve(page, tasks);
  const writes: unknown[] = [];
  await page.route("**/api/planning/tasks/orders/completion", (route) => {
    writes.push(route.request().postDataJSON());
    orders.completed = true;
    tasks.push(repeating("following", orders.title, "2026-12-24"));
    return route.fulfill({ json: orders.id });
  });
  await page.goto("/#/calendar/tasks/today");
  await page.getByRole("button", { name: /Complete or reopen/ }).click();
  await expect
    .poll(() => writes)
    .toEqual([{ etag: '"v1"', listId: lists[0].id, dueDate: today, completed: true }]);
  await page.goto("/#/calendar/tasks/next");
  await expect(page.getByRole("main").getByText(orders.title, { exact: true })).toHaveCount(1);
  await expect(page.getByRole("button", { name: /Complete or reopen/ })).toBeEnabled();
});

test("a failed lookup keeps the tasks themselves visible and can be retried", async ({ page }) => {
  const paper = repeating("paper", "Order paper", "2026-12-16");
  await serve(page, [paper]);
  await page.route(
    "**/api/planning/tasks/occurrences?*",
    (route) => route.fulfill({ status: 503, json: { errorCode: "service_unavailable" } }),
    { times: 1 },
  );
  await page.goto("/#/calendar/tasks/next");
  const notice = page.getByRole("alert").filter({ hasText: "repeating tasks are unavailable" });
  await expect(notice).toBeVisible();
  await notice.getByRole("button", { name: "Retry" }).click();
  await expect(page.getByRole("main").getByText(paper.title, { exact: true })).toBeVisible();
  await expect(notice).toHaveCount(0);
});

test("without a repeating task no dates are asked for", async ({ page }) => {
  const ranges: string[] = [];
  await serve(page, [{ ...repeating("once", "Buy stamps", today), recurrence: "" }], ranges);
  await page.goto("/#/calendar/tasks/today");
  await expect(page.getByText("Buy stamps", { exact: true })).toBeVisible();
  expect(ranges).toEqual([]);
});

test("Repeating tasks lists the dates in a range and opens each task", async ({ page }, info) => {
  const ranges: string[] = [];
  const review = repeating("review", "Review orders", today);
  await serve(page, [review, repeating("water", "Water the plants", "2026-12-18")], ranges);
  await page.setViewportSize({ width: 375, height: 800 });
  await page.goto("/#/calendar/tasks");
  await page.getByRole("button", { name: "Repeating tasks" }).click();
  const dialog = page.getByRole("dialog", { name: "Repeating tasks" });
  const rows = dialog.getByRole("listitem");
  await expect(rows.filter({ hasText: review.title }).first()).toContainText(
    today + " · Repeats every week",
  );
  await dialog.getByLabel("Filter repeating tasks").fill("plants");
  await expect(rows.first()).toContainText("Water the plants");
  await expect(rows.filter({ hasText: review.title })).toHaveCount(0);
  expect(page.url()).not.toContain("plants");
  expect(await dialog.evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("repeating-tasks.png") });
  await dialog.getByLabel("Filter repeating tasks").clear();
  await dialog.getByRole("button", { name: "Today", exact: true }).click();
  await expect(rows).toHaveCount(1);
  expect(ranges).toContain(today + " 2026-12-18");
  await rows.first().getByRole("link", { name: review.title }).click();
  await expect(dialog).toHaveCount(0);
  await expect(page).toHaveURL(new RegExp("/task/view/" + lists[0].id + "/review$"));
});

test("a stale task keeps unsaved notes visible and blocks another save or delete", async ({
  page,
}) => {
  await serve(page, [repeating("saved", "Order paper", today)]);
  const writes: string[] = [];
  await page.route("**/api/planning/tasks/saved", (route) => {
    writes.push(route.request().method());
    return route.fulfill({ status: 409, json: { errorCode: "revision_conflict" } });
  });
  await page.route("**/api/planning/tasks", (route) =>
    writes.length ? route.fulfill({ json: { lists, tasks: [] } }) : route.fallback(),
  );
  // A deep link doesn't have the in-memory snapshot provided by clicking a task.
  await page.goto("/#/today/task/edit/" + lists[0].id + "/saved");
  const editor = page.getByRole("form", { name: "Task" });
  const notes = editor.getByLabel("Description", { exact: true });
  await notes.fill("Bring the sample");
  await editor.getByRole("button", { name: "Save", exact: true }).click();
  await expect(editor.getByRole("alert")).toContainText("Copy any edits");
  await expect(notes).not.toBeEditable();
  await expect(notes).toHaveValue("Bring the sample");
  await expect(editor.getByRole("button", { name: /Save|Delete/ })).toHaveCount(0);
  await editor.evaluate((form: HTMLFormElement) => form.requestSubmit());
  await page.keyboard.press("Escape");
  expect(writes).toEqual(["PUT"]);
});
