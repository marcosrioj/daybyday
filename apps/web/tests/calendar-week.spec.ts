import { expect, test, type Page } from "@playwright/test";
import { fixtures, lists, pageOf } from "./fixtures";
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

async function seed(page: Page) {
  const demo = demoCalendar(today);
  await page.route("**/api/planning/calendar**", async (route) => {
    const response = await demo(new Request(route.request().url()));
    return route.fulfill({ json: await response.json() });
  });
  const tasks = [
    { id: "late", title: "Send the invoice", dueDate: "2026-12-15" },
    { id: "fresh", title: "Book the studio", dueDate: "2026-12-18" },
    { id: "plants", title: "Water the plants", dueDate: "2026-12-18" },
    { id: "frame", title: "Call the framer", dueDate: null },
    { id: "pass", title: "Renew the pass", dueDate: "2027-01-20" },
  ].map((task) => ({ ...createItem(lists[0], today), etag: '"v1"', ...task }));
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks } }),
  );
  // Google Tasks has no creation date, so DayByDay reads its own successful create entries.
  await page.route("**/api/activity?*", (route) =>
    route.fulfill({
      json: pageOf([
        created("fresh", "2026-12-17T18:00:00Z"),
        created("frame", "2026-12-17T17:30:00Z"),
        created("plants", "2026-12-17T15:00:00Z"),
      ]),
    }),
  );
}

test.beforeEach(async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  await seed(page);
});

const days = (page: Page) => page.getByRole("group", { name: "Days of this week" });
const row = (page: Page, title: string) => page.locator(".item-row", { hasText: title });

test("Calendar opens on the week without view tabs and a chosen day narrows the list", async ({
  page,
}) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/#/calendar");
  await expect(page.getByRole("navigation", { name: "Calendar view" })).toHaveCount(0);
  await expect(page.getByRole("heading", { level: 2, name: /Dec 14.*Dec 20/ })).toBeVisible();
  await expect(days(page).getByRole("button")).toHaveCount(7);
  await expect(page.locator(".day-panel:not([data-overdue])")).toHaveCount(7);

  const friday = days(page).getByRole("button", { name: /^Friday, December 18/ });
  await friday.click();
  await expect(page).toHaveURL(/#\/calendar\/day\/2026-12-18$/);
  await expect(friday).toHaveAttribute("aria-pressed", "true");
  await expect(friday).toBeFocused();
  await expect(page.locator(".day-panel")).toHaveCount(1);
  await expect(page.getByRole("heading", { name: "Friday, December 18" })).toBeVisible();
  await expect(page.getByText("Art supply delivery")).toBeVisible();
  await expect(page.getByText("Book the studio")).toBeVisible();
  await expect(page.getByText("Waterfront walk")).toHaveCount(0);
  await expect(page.getByText("Send the invoice")).toHaveCount(0);
  await expect(page.getByText("Showing only")).toContainText("Friday, December 18");

  // Another day replaces the choice. Choosing it again returns to the whole week.
  const saturday = days(page).getByRole("button", { name: /^Saturday, December 19/ });
  await saturday.click();
  await expect(friday).toHaveAttribute("aria-pressed", "false");
  await expect(page.getByText("Book club")).toBeVisible();
  await saturday.click();
  await expect(page).toHaveURL(/#\/calendar\/week\/2026-12-14$/);
  await expect(saturday).toHaveAttribute("aria-pressed", "false");
  await expect(page.locator(".day-panel:not([data-overdue])")).toHaveCount(7);

  // Week navigation keeps working and drops the chosen day.
  await friday.click();
  await page.getByRole("button", { name: "Next week" }).click();
  await expect(page).toHaveURL(/#\/calendar\/week\/2026-12-21$/);
  await expect(page.getByRole("heading", { level: 2, name: /Dec 21.*Dec 27/ })).toBeVisible();
  await expect(days(page).locator("[aria-pressed=true]")).toHaveCount(0);
  await expect(page.getByText("Life drawing class")).toBeVisible();
  await page
    .locator(".calendar-controls")
    .getByRole("button", { name: "Today", exact: true })
    .click();
  await expect(page).toHaveURL(/#\/calendar\/week\/2026-12-17$/);
});

test("a chosen day survives opening a record and returning to the list", async ({ page }) => {
  await page.goto("/#/calendar/day/2026-12-18");
  await page.getByRole("link", { name: /^Book the studio/ }).click();
  await expect(page).toHaveURL(/#\/calendar\/day\/2026-12-18\/task\/view\/demo\/fresh$/);
  await page.goBack();
  await expect(page).toHaveURL(/#\/calendar\/day\/2026-12-18$/);
  await expect(days(page).getByRole("button", { name: /^Friday, December 18/ })).toHaveAttribute(
    "aria-pressed",
    "true",
  );
  await expect(page.locator(".day-panel")).toHaveCount(1);
});

test("events, tasks, overdue work and new tasks each carry their own label and count", async ({
  page,
}) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/#/calendar");

  const overdue = page.locator(".day-panel[data-overdue]");
  await expect(overdue.getByRole("heading", { name: /Overdue tasks/ })).toBeVisible();
  await expect(overdue.locator(".item-row")).toHaveCount(1);
  await expect(row(page, "Send the invoice")).toContainText("Overdue · 2 days");
  await expect(row(page, "Send the invoice")).toContainText("Task");
  await expect(row(page, "Waterfront walk")).toContainText("Event");
  await expect(row(page, "Waterfront walk").locator(".kind-tag", { hasText: "Task" })).toHaveCount(
    0,
  );
  await expect(row(page, "Book the studio").locator(".kind-tag", { hasText: "New" })).toHaveCount(
    1,
  );
  await expect(row(page, "Water the plants").locator(".kind-tag", { hasText: "New" })).toHaveCount(
    0,
  );
  // The overdue task is not repeated in the day it came from, which says where it went.
  await expect(row(page, "Send the invoice")).toHaveCount(1);
  await expect(page.getByText("1 overdue task is listed above.")).toBeVisible();

  // The clickable days carry the same counts.
  await expect(
    days(page).getByRole("button", { name: /^Friday, December 18/ }),
  ).toHaveAccessibleName("Friday, December 18 · 1 event · 2 tasks · 1 new");
  await expect(
    days(page).getByRole("button", { name: /^Tuesday, December 15/ }),
  ).toHaveAccessibleName("Tuesday, December 15 · 0 events · 1 task · 1 overdue");
  const shortcuts = page.getByRole("group", { name: "Task shortcuts" });
  await expect(shortcuts.getByRole("button", { name: /^Overdue/ })).toContainText("1");
  await expect(shortcuts.getByRole("button", { name: /^New/ })).toContainText("2");
  await expect(shortcuts.getByRole("button", { name: /^No date/ })).toContainText("1");

  // Choosing the other days of that week shows the late task in place.
  await days(page)
    .getByRole("button", { name: /^Tuesday, December 15/ })
    .click();
  await expect(row(page, "Send the invoice")).toContainText("Overdue · 2 days");
  await expect(page.locator(".day-panel[data-overdue]")).toHaveCount(0);
});

test("the New shortcut lists recent tasks across all dates and returns to the week", async ({
  page,
}) => {
  await page.goto("/#/calendar");
  const shortcuts = page.getByRole("group", { name: "Task shortcuts" });
  const news = shortcuts.getByRole("button", { name: /^New/ });
  await news.click();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/new$/);
  await expect(news).toHaveAttribute("aria-pressed", "true");
  await expect(page.getByRole("heading", { level: 2, name: "New tasks" })).toBeVisible();
  await expect(page.getByText("Book the studio")).toBeVisible();
  await expect(page.getByText("Call the framer")).toBeVisible();
  await expect(page.getByText("Water the plants")).toHaveCount(0);
  await expect(page.getByText("Waterfront walk")).toHaveCount(0);
  await expect(page.getByText(/Tasks created in the last 2 hours/)).toBeVisible();
  await news.click();
  await expect(page).toHaveURL(/#\/calendar\/week\/2026-12-17$/);
  await page.getByRole("button", { name: /^No date/ }).click();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/undated$/);
  await page.getByRole("button", { name: "Back to the week" }).click();
  await expect(days(page).getByRole("button")).toHaveCount(7);
});

test("the Events and Tasks buttons narrow the week to one kind", async ({ page }) => {
  await page.goto("/#/calendar");
  const kinds = page.getByRole("group", { name: "Show", exact: true });
  await kinds.getByRole("button", { name: /^Events/ }).click();
  await expect(page.locator(".item-row[data-kind=task]")).toHaveCount(0);
  await expect(page.locator(".item-row[data-kind=event]").first()).toBeVisible();
  await kinds.getByRole("button", { name: /^Tasks/ }).click();
  await expect(page.locator(".item-row[data-kind=event]")).toHaveCount(0);
  await expect(page.locator(".item-row[data-kind=task]").first()).toBeVisible();
  await kinds.getByRole("button", { name: /^Tasks/ }).click();
  await expect(page.locator(".item-row[data-kind=event]").first()).toBeVisible();
  await expect(page.locator(".item-row[data-kind=task]").first()).toBeVisible();
});

test("quick add follows the chosen day and the week fits a phone", async ({ page }) => {
  await page.setViewportSize({ width: 360, height: 780 });
  await page.goto("/#/calendar");
  await expect(page.getByLabel("New task", { exact: true })).toHaveAttribute(
    "placeholder",
    /for today…$/,
  );
  await days(page)
    .getByRole("button", { name: /^Saturday, December 19/ })
    .click();
  await expect(page.getByLabel("New task", { exact: true })).toHaveAttribute(
    "placeholder",
    /for Saturday, December 19…$/,
  );
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);
  for (const button of await days(page).getByRole("button").all()) {
    const box = (await button.boundingBox())!;
    expect(box.x + box.width).toBeLessThanOrEqual(360);
  }
});
