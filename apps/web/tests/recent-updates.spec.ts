import { expect, test, type Page } from "@playwright/test";
import { fixtures, lists } from "./fixtures";
import { demoCalendar } from "../dev/calendar";
import { createItem } from "../src/domains/planning/items";

const today = "2026-12-17";

function created(task: string, startedUtc: string) {
  return {
    id: "created-" + task,
    interactionId: null,
    action: "task_create",
    source: "web",
    target: "list=" + lists[0].id + " task=" + task,
    detail: "",
    status: "succeeded",
    outcome: "Google task created.",
    hasChanges: false,
    changes: null,
    startedUtc,
    finishedUtc: startedUtc,
  };
}

const question = (id: string, title: string, createdUtc: string, updatedUtc: string) => ({
  id,
  question: title,
  answer: "Synthetic answer.",
  tags: [],
  version: 2,
  createdUtc,
  updatedUtc,
  source: "web",
});

// The clock stands at 19:00 UTC, so the window opens at 17:00 UTC.
test.beforeEach(async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  const demo = demoCalendar(today);
  await page.route("**/api/planning/calendar**", async (route) => {
    const response = await demo(new Request(route.request().url()));
    return route.fulfill({ json: await response.json() });
  });
  const tasks = [
    { id: "edited", title: "Edit the budget", updatedUtc: "2026-12-17T18:30:00Z" },
    { id: "fresh", title: "Book the studio", updatedUtc: "2026-12-17T18:30:00Z" },
    { id: "old", title: "Water the plants", updatedUtc: "2026-12-16T10:00:00Z" },
    { id: "done", title: "Mail the form", updatedUtc: "2026-12-17T18:30:00Z", completed: true },
  ].map((task) => ({ ...createItem(lists[0], today), etag: '"v1"', dueDate: today, ...task }));
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks } }),
  );
  await page.route("**/api/activity?*", (route) =>
    route.fulfill({ json: [created("fresh", "2026-12-17T18:20:00Z")] }),
  );
  const items = [
    question("q-edited", "Edited half an hour ago", "2026-12-15T10:00:00Z", "2026-12-17T18:30:00Z"),
    question("q-new", "Created half an hour ago", "2026-12-17T18:30:00Z", "2026-12-17T18:45:00Z"),
    question("q-old", "Edited yesterday", "2026-12-15T10:00:00Z", "2026-12-16T10:00:00Z"),
  ];
  await page.route("**/api/questions?*", (route) =>
    route.fulfill({
      json: {
        items:
          new URL(route.request().url()).searchParams.get("unanswered") === "true" ? [] : items,
        hasMore: false,
      },
    }),
  );
});

const updated = (scope: ReturnType<Page["locator"]>) => scope.locator('[data-kind="updated"]');

test("Calendar marks tasks edited in the last 2 hours but not new or finished ones", async ({
  page,
}) => {
  await page.goto("/#/calendar");
  const row = (title: string) => page.locator(".item-row", { hasText: title });
  await expect(row("Edit the budget")).toBeVisible();
  await expect(updated(row("Edit the budget"))).toHaveText("Updated");
  // A task DayByDay created in the window is new, not updated.
  await expect(row("Book the studio").locator('[data-kind="new"]')).toHaveText("New");
  await expect(updated(row("Book the studio"))).toHaveCount(0);
  await expect(updated(row("Water the plants"))).toHaveCount(0);
  await expect(updated(row("Mail the form"))).toHaveCount(0);
});

test("Today marks recently edited tasks and questions but not new ones", async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 960 });
  await page.goto("/");
  const week = page.getByRole("region", { name: "This week", exact: true });
  await expect(updated(week.getByRole("link", { name: /Edit the budget/ }))).toHaveText("Updated");
  await expect(updated(week.getByRole("link", { name: /Book the studio/ }))).toHaveCount(0);
  await expect(updated(week.getByRole("link", { name: /Water the plants/ }))).toHaveCount(0);

  const board = page.getByRole("region", { name: "Questions this week" });
  await expect(board.getByRole("heading", { name: /Updated this week/ })).toContainText("3");
  await expect(updated(board.locator("li", { hasText: "Edited half an hour ago" }))).toHaveText(
    "Updated",
  );
  await expect(updated(board.locator("li", { hasText: "Created half an hour ago" }))).toHaveCount(
    0,
  );
  await expect(updated(board.locator("li", { hasText: "Edited yesterday" }))).toHaveCount(0);
});

test("Questions marks a question edited in the last 2 hours but not a new one", async ({
  page,
}) => {
  await page.goto("/#/questions");
  const list = page.getByRole("list", { name: "Questions and answers" });
  const row = (title: string) => list.getByRole("listitem").filter({ hasText: title });
  await expect(updated(row("Edited half an hour ago"))).toHaveText("Updated");
  await expect(updated(row("Created half an hour ago"))).toHaveCount(0);
  await expect(updated(row("Edited yesterday"))).toHaveCount(0);
});
