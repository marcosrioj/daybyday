import { expect, test } from "@playwright/test";
import { fixtures, lists } from "./fixtures";
import { demoCalendar } from "../dev/calendar";
import { createItem } from "../src/domains/planning/items";

const today = "2026-12-17";
test.beforeEach(async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  const demo = demoCalendar(today);
  await page.route("**/api/planning/calendar**", async (route) => {
    const response = await demo(new Request(route.request().url()));
    return route.fulfill({ json: await response.json() });
  });
  const rows = [
    { id: "reading", title: "Read the manuscript", dueDate: "2026-12-15", deadline: "2026-12-22" },
    { id: "assigned", title: "Team check-in", readOnly: true },
    { id: "books", title: "Return books", dueDate: "2026-12-18", deadline: "2026-12-16" },
    { id: "class", title: "Register for art class", dueDate: null },
    { id: "travel", title: "Reserve a train ticket", dueDate: "2026-12-19" },
  ].map((item) => ({ ...createItem(lists[0], today), etag: '"v1"', ...item }));
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks: rows } }),
  );
});

test("Today links to this week, dates and single-series navigation", async ({ page }, info) => {
  await page.setViewportSize({ width: 1440, height: 960 });
  await page.goto("/");
  const thisWeek = page
    .getByRole("region", { name: "Planning overview" })
    .getByRole("button", { name: /Events this week/ });
  await expect(thisWeek).toContainText("3");
  await page.evaluate(() => document.fonts.ready);
  // The desktop workspace scrolls independently. Include the whole dashboard in the review.
  const height = await page.getByRole("main").evaluate((area) => area.scrollHeight + 32);
  await page.setViewportSize({ width: 1440, height });
  await page.screenshot({ path: info.outputPath("outlook.png"), fullPage: true });
  await page.setViewportSize({ width: 1440, height: 960 });
  const week = page.getByRole("region", { name: "This week" });
  await expect(week.getByRole("link", { name: /Waterfront walk/ })).toBeVisible();
  await expect(
    week.getByRole("button", { name: /Mark task done · Read the manuscript/ }),
  ).toBeVisible();
  await expect(page.getByRole("region", { name: "Agenda" })).toHaveCount(0);
  await page.getByRole("button", { name: /Friday, December 18 · 1 event/ }).click();
  await expect(page).toHaveURL(/#\/calendar\/day\/2026-12-18$/);
  await expect(page.locator(".week-board")).toHaveCount(0);
  await expect(page.getByText("Art supply delivery")).toBeVisible();
  await page.goBack();
  await thisWeek.click();
  await expect(page).toHaveURL(/#\/calendar$/);
  await expect(page.locator(".week-board")).toHaveCount(0);
  await expect(page.getByRole("navigation", { name: "Calendar view" })).toHaveCount(0);
  await expect(page.getByText("Weekly studio review", { exact: true })).toHaveCount(1);
  await expect(page.getByText("Waterfront walk")).toBeVisible();
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByLabel("Event type").selectOption("recurring");
  await expect(page.getByText("Waterfront walk")).toHaveCount(0);
  await page
    .getByRole("button", { name: /Show series/ })
    .first()
    .click();
  await expect(page.getByRole("button", { name: "Series · Weekly studio review" })).toBeVisible();
  await page.getByLabel("Find events").fill("studio 4");
  await expect(page.getByText("Weekly studio review", { exact: true })).toHaveCount(3);
  await page.screenshot({ path: info.outputPath("series.png"), fullPage: true });
  const edit = page.getByRole("link", { name: "Edit event · Weekly studio review" }).first();
  await edit.click();
  await expect(page).toHaveURL(/#\/calendar\/list\/2026-12-14\/series\/studio\/view\/brief\/edit$/);
  await page.reload();
  const editor = page.getByRole("form", { name: "Google Calendar event" });
  await expect(editor.getByLabel("Title")).toHaveValue("Weekly studio review");
  await page.goBack();
  await expect(editor).toHaveCount(0);
  await expect(edit).toBeVisible();
  await page.goForward();
  await expect(editor).toBeVisible();
  await page.keyboard.press("Escape");
  await page.getByRole("button", { name: "Next 30 days" }).first().click();
  await expect(page).toHaveURL(/list\/2027-01-13\/series\/studio$/);
  await page.reload();
  await expect(page.getByLabel("Date", { exact: true })).toHaveValue("2027-01-13");
});

test("future tasks span all lists and dates and keep the filter after closing the editor", async ({
  page,
}) => {
  const tasks = [
    { ...createItem(lists[1], "2027-03-09", "Renew membership"), id: "renew" },
    { ...createItem(lists[0], "2027-01-05", "Check supplies"), id: "check" },
    { ...createItem(lists[1], null, "Reserve a seat"), deadline: "2027-02-01", id: "seat" },
    { ...createItem(lists[0], "2026-12-18", "Return books"), id: "books" },
    { ...createItem(lists[0], "2027-02-15", "Old booking"), completed: true, id: "old" },
  ].map((task) => ({ ...task, etag: '"v1"' }));
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks } }),
  );
  await page.goto("/");
  await expect(page.getByRole("region", { name: "Future tasks" })).toHaveCount(0);
  await page.goto("/#/calendar/tasks/future");
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await expect(page.getByLabel("Task dates")).toHaveValue("future");
  await expect(page.getByRole("heading", { name: "All future tasks" })).toBeVisible();
  await page.getByRole("link", { name: "Edit task · Renew membership" }).click();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/future\/task\/view\/books\/renew\/edit$/);
  await page.reload();
  await expect(page.getByLabel("Title", { exact: true })).toHaveValue("Renew membership");
  await page.keyboard.press("Escape");
  await expect(page).toHaveURL(/#\/calendar\/tasks\/future$/);
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByLabel("Task dates").selectOption("next");
  await expect(page.getByText("Renew membership")).toHaveCount(0);
  await expect(page.getByText("Return books", { exact: true })).toBeVisible();
});

test("a completed occurrence stays out of future tasks and is findable without reopening it", async ({
  page,
}) => {
  const tasks = [lists[0], lists[1]].map((list) => ({
    ...createItem(list, "2026-11-05", "Pay club dues"),
    id: "dues",
    completed: true,
    etag: '"v1"',
  }));
  const writes: string[] = [];
  await page.route("**/api/planning/google-tasks**", (route) => {
    if (route.request().method() !== "GET") writes.push(route.request().method());
    return route.fulfill({ json: { connected: true, lists, tasks } });
  });
  await page.setViewportSize({ width: 360, height: 780 });
  await page.goto("/");
  await expect(page.getByText("Pay club dues")).toHaveCount(0);
  await page.goto("/#/calendar/tasks/future");
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByRole("combobox", { name: "List", exact: true }).click();
  await page.getByRole("option", { name: "Reading", exact: true }).click();
  await page.getByLabel("Task dates").selectOption("any");
  await page.getByLabel("Find events and tasks").fill("missing");
  await expect(page.getByRole("link", { name: "Check repeats in Google Tasks" })).toBeVisible();
  await page.getByLabel("Task dates").selectOption("future");
  await page.getByLabel("Find events and tasks").fill("dues");
  await page.getByRole("button", { name: "Show completed matches across all dates (1)" }).click();
  await expect(page.getByLabel("Task status", { exact: true })).toHaveValue("done");
  await expect(page.getByText("Pay club dues", { exact: true })).toBeVisible();
  await expect(page.getByRole("combobox", { name: "List", exact: true })).toHaveValue("Reading");
  expect(page.url()).not.toContain("dues");
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);
  expect(writes).toEqual([]);
});

test("bulk rescheduling respects filters, locks, revisions, partial failures and deadlines", async ({
  page,
}, info) => {
  const writes: string[] = [];
  await page.route("**/api/planning/google-tasks/*", (route) => {
    const request = route.request();
    const body = request.postDataJSON();
    expect(body.etag).toBe('"v1"');
    expect(body.dueDate).toBe("2026-12-18");
    expect(body).not.toHaveProperty("deadline");
    expect(body.clearDeadline).toBe(false);
    writes.push(body.title);
    return body.title === "Read the manuscript"
      ? route.fulfill({ json: "reading" })
      : route.fulfill({ status: 409, json: { errorCode: "revision_conflict" } });
  });
  await page.goto("/");
  await page.getByRole("button", { name: "Tasks overdue: 2" }).click();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/overdue$/);
  await page.getByRole("button", { name: "Select", exact: true }).click();
  const check = page.getByLabel("Select matching tasks");
  await check.check();
  await expect(page.getByText("2 of 2 selected")).toBeVisible();
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByLabel("Task dates").selectOption("any");
  await expect(check).not.toBeChecked();
  await expect(page.getByLabel(/Select task/)).toHaveCount(4);
  await page.getByLabel("Find events and tasks").fill("book");
  await expect(page.getByLabel(/Select task/)).toHaveCount(1);
  await page.getByLabel("Find events and tasks").fill("");
  await check.check();
  await page.screenshot({ path: info.outputPath("task-selection.png"), fullPage: true });
  await page.getByRole("button", { name: "Reschedule" }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText("3 of 4 selected");
  await page.goBack();
  await expect(dialog).toHaveCount(0);
  expect(writes).toEqual([]);
  await page.getByRole("button", { name: "Reschedule" }).click();
  await dialog.getByRole("button", { name: "Reschedule (3)" }).click();
  await expect(dialog).toContainText("1 saved · 2 unconfirmed");
  expect(writes).toEqual([
    "Read the manuscript",
    "Reserve a train ticket",
    "Register for art class",
  ]);
  await dialog.getByRole("button", { name: "Back to list" }).click();
  await expect(check).not.toBeChecked();
});

test("copying a selection previews titles and dates without calendar writes", async ({ page }) => {
  await page.goto("/#/calendar");
  await page.getByRole("button", { name: "Select", exact: true }).click();
  await page.getByLabel("Select event · Waterfront walk").check();
  await page.getByLabel("Select event · Art supply delivery").check();
  await page.getByRole("button", { name: "Preview agenda" }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText("Waterfront walk");
  await expect(dialog).toContainText("2026-12-18 · All day");
  await expect(dialog).not.toContainText("Public market");
  await expect(dialog).not.toContainText("Book club");
  await page.goBack();
  await expect(dialog).toHaveCount(0);
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByLabel("Event type").selectOption("recurring");
  await expect(page.getByText("0 of 1 selected")).toBeVisible();
});

test("phone routes support task edits and clear bulk approvals when reloaded", async ({ page }) => {
  await page.setViewportSize({ width: 360, height: 780 });
  await page.goto("/#/calendar/tasks/overdue");
  await page.getByRole("link", { name: "Edit task · Read the manuscript" }).click();
  await page.reload();
  await expect(page.getByLabel("Title", { exact: true })).toHaveValue("Read the manuscript");
  await page.keyboard.press("Escape");
  await page.getByRole("button", { name: "Select", exact: true }).click();
  await page.getByLabel("Select matching tasks").check();
  await page.getByRole("button", { name: "Complete", exact: true }).click();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/overdue\/bulk\/tasks\/complete$/);
  await page.reload();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/overdue$/);
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await expect(page.getByLabel("Select matching tasks")).toHaveCount(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);
});

test("a day chosen in the week shows only that day and empty days accept blank searches", async ({
  page,
}) => {
  await page.goto("/#/calendar/week/2026-12-17");
  await page.getByRole("button", { name: /Friday, December 18 · 1 event/ }).click();
  await expect(page).toHaveURL(/#\/calendar\/day\/2026-12-18$/);
  await expect(page.getByText("Art supply delivery")).toBeVisible();
  await expect(page.getByText("Waterfront walk")).toHaveCount(0);
  await page.getByLabel("Date", { exact: true }).fill("2026-12-20");
  await expect(page).toHaveURL(/#\/calendar\/day\/2026-12-20$/);
  await page.getByLabel("Find events").fill("   ");
  await expect(page.getByText(/Nothing scheduled/)).toBeVisible();
  await expect(page.getByRole("button", { name: "Clear filters" })).toHaveCount(0);
});

test("Today keeps its four totals, quick add and planning actions across screen sizes", async ({
  page,
}) => {
  await page.setViewportSize({ width: 1280, height: 720 });
  await page.emulateMedia({ reducedMotion: "reduce" });
  await page.goto("/");
  const overview = page.getByRole("region", { name: "Planning overview" });
  await expect(overview.getByRole("button", { name: "Tasks in the next 7 days: 1" })).toBeVisible();
  await expect(
    overview.getByRole("progressbar", { name: "Tasks completed for today" }),
  ).toBeVisible();
  await expect(overview.getByRole("textbox", { name: "New task" })).toBeVisible();
  await expect(page.getByRole("button", { name: "Settings", exact: true })).toBeInViewport();
  await page.evaluate(() => document.fonts.ready);
  await expect(page.locator("body")).toHaveCSS("font-family", /Manrope/);
  await expect(page.locator("h1")).toHaveCSS("font-family", /Sora/);
  await expect(page.locator(".mark")).toHaveCSS("font-family", /Rubik/);
  // Tasks, events and questions each keep their own group of numbers.
  const metrics = overview.locator(".readout");
  const groups = overview.locator(".readout-group");
  const rowCounts = () =>
    groups.evaluateAll(
      (nodes) => new Set(nodes.map((node) => node.getBoundingClientRect().top)).size,
    );
  await expect(metrics).toHaveCount(8);
  await expect(groups).toHaveCount(3);
  for (const name of ["Tasks", "Events", "Questions"])
    await expect(overview.getByRole("region", { name, exact: true })).toBeVisible();
  expect(await rowCounts()).toBe(1);
  await page.setViewportSize({ width: 360, height: 800 });
  await expect(page.getByRole("button", { name: "Menu", exact: true })).toBeVisible();
  expect(await rowCounts()).toBe(3);
  await overview.getByRole("button", { name: "Review overdue" }).click();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/overdue$/);
  await page.goBack();
  await overview.getByRole("button", { name: /No date 1/ }).click();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/undated$/);
});
