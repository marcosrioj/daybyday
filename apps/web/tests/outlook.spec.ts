import { expect, test } from "@playwright/test";
import { fixtures, lists } from "./fixtures";
import { demoCalendar } from "../dev/calendar";
import { createItem } from "../src/domains/planning/items";

const today = "2026-12-17";
test.beforeEach(async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  const demo = demoCalendar(today);
  await page.route("**/api/planning/calendar?*", async (route) => {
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

test("Today previews the future, with upcoming, date and single-series navigation", async ({
  page,
}, info) => {
  await page.setViewportSize({ width: 1440, height: 960 });
  await page.goto("/");
  const upcoming = page
    .getByRole("region", { name: "Planning overview" })
    .getByRole("button", { name: /Upcoming/ });
  await expect(upcoming).toContainText("7");
  await expect(page.getByText("Coming up")).toBeVisible();
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("outlook.png"), fullPage: true });
  await page.getByRole("button", { name: /Friday, December 18 · 1 event/ }).click();
  await expect(page.getByText("Waterfront walk")).toHaveCount(0);
  await page.getByRole("button", { name: "View calendar" }).click();
  await expect(page).toHaveURL(/#\/calendar\/day\/2026-12-18$/);
  await expect(page.getByText("Art supply delivery")).toBeVisible();
  await page.goBack();
  await upcoming.click();
  await expect(page).toHaveURL(/#\/calendar\/upcoming$/);
  await expect(page.getByText("Weekly studio review", { exact: true })).toHaveCount(2);
  await expect(page.getByText("Waterfront walk")).toBeVisible();
  await page.getByLabel("Event type").selectOption("recurring");
  await expect(page.getByText("Waterfront walk")).toHaveCount(0);
  await page
    .getByRole("button", { name: /Show series/ })
    .first()
    .click();
  await expect(page.getByRole("button", { name: "Series · Weekly studio review" })).toBeVisible();
  await page.getByLabel("Find events").fill("studio 4");
  await expect(page.getByText("Weekly studio review", { exact: true })).toHaveCount(2);
  await page.screenshot({ path: info.outputPath("series.png"), fullPage: true });
  await page.getByText("Weekly studio review", { exact: true }).first().click();
  await expect(page).toHaveURL(
    /#\/calendar\/upcoming\/series\/studio\/edit\/2026-12-24\/brief-next$/,
  );
  await page.reload();
  await expect(page.getByRole("dialog").getByLabel("Title")).toHaveValue("Weekly studio review");
  await page.goBack();
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await page.goForward();
  await expect(page.getByRole("dialog")).toBeVisible();
  await page.keyboard.press("Escape");
  await page.getByRole("button", { name: "Next 30 days" }).click();
  await expect(page).toHaveURL(/upcoming\/2027-01-16\/series\/studio$/);
  await page.reload();
  await expect(page.getByLabel("Date", { exact: true })).toHaveValue("2027-01-16");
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
  await page.getByRole("button", { name: /Overdue 2/ }).click();
  await expect(page).toHaveURL(/#\/tasks\/overdue$/);
  const check = page.getByLabel("Select this page");
  await check.check();
  await expect(page.getByText("2 of 2 selected")).toBeVisible();
  await page.getByRole("button", { name: /All dates/ }).click();
  await expect(check).not.toBeChecked();
  await expect(page.getByLabel(/Select task/)).toHaveCount(4);
  await page.getByLabel("Filter", { exact: true }).fill("book");
  await expect(page.getByLabel(/Select task/)).toHaveCount(1);
  await page.getByLabel("Filter", { exact: true }).fill("");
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
  await page.goto("/#/calendar/upcoming");
  await page.getByRole("button", { name: "Select events" }).click();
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
  await page.getByLabel("Event type").selectOption("recurring");
  await expect(page.getByText("0 of 2 selected")).toBeVisible();
});

test("phone routes support task edits and clear bulk approvals when reloaded", async ({ page }) => {
  await page.setViewportSize({ width: 360, height: 780 });
  await page.goto("/#/inbox/overdue");
  await page.getByText("Read the manuscript").click();
  await page.reload();
  await expect(page.getByLabel("Title", { exact: true })).toHaveValue("Read the manuscript");
  await page.keyboard.press("Escape");
  await page.getByLabel("Select this page").check();
  await page.getByRole("button", { name: "Complete", exact: true }).click();
  await expect(page).toHaveURL(/#\/inbox\/overdue\/bulk\/tasks\/complete$/);
  await page.reload();
  await expect(page).toHaveURL(/#\/inbox\/overdue$/);
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await expect(page.getByLabel("Select this page")).not.toBeChecked();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);
});
