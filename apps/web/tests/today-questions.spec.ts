import { expect, test, type Page } from "@playwright/test";
import { fixtures, lists } from "./fixtures";
import { demoCalendar } from "../dev/calendar";
import { createItem } from "../src/domains/planning/items";

const today = "2026-12-17";

// The number groups appear once there are tasks or events to count.
async function plan(page: Page) {
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  const demo = demoCalendar(today);
  await page.route("**/api/planning/calendar**", async (route) => {
    const response = await demo(new Request(route.request().url()));
    return route.fulfill({ json: await response.json() });
  });
  const tasks = [
    { id: "reading", title: "Read the manuscript", dueDate: "2026-12-15" },
    { id: "books", title: "Return books", dueDate: today },
  ].map((item) => ({ ...createItem(lists[0], today), etag: '"v1"', ...item }));
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks } }),
  );
}

async function fits(page: Page) {
  await page.evaluate(() => document.fonts.ready);
  for (const area of [page.locator("html"), page.getByRole("main")]) {
    expect(await area.evaluate((el) => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
  }
}

const board = (page: Page) => page.getByRole("region", { name: "Questions this week" });

test("Today groups tasks, events and questions and shows what changed each day", async ({
  context,
  page,
}, info) => {
  await fixtures(context);
  await plan(page);
  await page.setViewportSize({ width: 1440, height: 960 });
  await page.goto("/");
  const overview = page.getByRole("region", { name: "Planning overview" });
  for (const name of ["Tasks", "Events", "Questions"])
    await expect(overview.getByRole("region", { name, exact: true })).toBeVisible();
  const questions = overview.getByRole("region", { name: "Questions", exact: true });
  await expect(questions.getByRole("button", { name: "Questions unanswered: 1" })).toBeVisible();
  await expect(questions.getByRole("button", { name: "Questions updated today: 4" })).toBeVisible();
  await expect(
    questions.getByRole("button", { name: "Questions updated in the last 7 days: 4" }),
  ).toBeVisible();

  // One bar for each of the last seven days, with today last.
  const days = board(page).getByRole("list", { name: "Questions updated in the last 7 days" });
  await expect(days.getByRole("listitem")).toHaveCount(7);
  await expect(days.getByRole("button").last()).toHaveAccessibleName(
    "Thursday, December 17: 4 questions updated",
  );
  await expect(days.getByRole("button").first()).toHaveAccessibleName(
    "Friday, December 11: 0 questions updated",
  );

  // What still needs an answer and what arrived lately, both linking to the record.
  await expect(board(page).getByRole("heading", { name: /Needs an answer/ })).toContainText("1");
  await expect(board(page).getByRole("heading", { name: /Updated this week/ })).toContainText("4");
  await expect(board(page).getByRole("link", { name: /weekly review/ })).toHaveCount(2);
  await expect(board(page).getByText("Unanswered", { exact: true })).toBeVisible();
  await expect(board(page).getByText("Answered", { exact: true }).first()).toBeVisible();
  await fits(page);
  await page.screenshot({ path: info.outputPath("today-questions.png"), fullPage: true });

  await board(page)
    .getByRole("link", { name: /weekly review/ })
    .first()
    .click();
  await expect(page).toHaveURL(/#\/questions\/view\/[\da-f-]{36}$/);
});

test("Today opens Questions at the list, the editor or the unanswered filter", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await plan(page);
  await page.setViewportSize({ width: 1440, height: 960 });
  await page.goto("/");
  await page.getByRole("button", { name: "Questions unanswered: 1" }).click();
  await expect(page).toHaveURL(/#\/questions$/);
  await expect(page.getByRole("button", { name: /^Unanswered/ })).toHaveAttribute(
    "aria-pressed",
    "true",
  );
  await expect(
    page.getByRole("list", { name: "Questions and answers" }).getByRole("listitem"),
  ).toHaveCount(1);

  await page.getByRole("button", { name: "Today", exact: true }).click();
  await page.getByRole("button", { name: "Questions updated today: 4" }).click();
  await expect(page.getByRole("button", { name: /^Unanswered/ })).toHaveAttribute(
    "aria-pressed",
    "false",
  );
  await expect(page.getByRole("button", { name: "Remove filter Updated Dec 17" })).toBeVisible();
  await page.getByRole("button", { name: "Today", exact: true }).click();
  await board(page).getByRole("button", { name: "New question" }).click();
  await expect(page).toHaveURL(/#\/questions\/new$/);
});

test("Today keeps the question context without Google", async ({ context, page }, info) => {
  await fixtures(context, false);
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  await page.setViewportSize({ width: 1440, height: 960 });
  await page.goto("/");
  await expect(board(page)).toBeVisible();
  await expect(board(page).getByRole("link", { name: /weekly review/ })).toHaveCount(2);
  await expect(
    page.getByRole("navigation", { name: "Quick access" }).getByRole("button", {
      name: /Questions · 1 unanswered/,
    }),
  ).toBeVisible();
  await page.setViewportSize({ width: 360, height: 900 });
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("start-mobile.png") });
  await board(page).getByRole("button", { name: "All questions" }).click();
  await expect(page).toHaveURL(/#\/questions$/);
});

test("Today stacks the number groups on a phone", async ({ context, page }, info) => {
  await fixtures(context);
  await plan(page);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/");
  await expect(page.getByRole("button", { name: "Questions unanswered: 1" })).toBeVisible();
  // Each number keeps its label, so the three groups stack instead of shrinking.
  const tops = await page
    .locator(".readout-group")
    .evaluateAll((nodes) => nodes.map((node) => Math.round(node.getBoundingClientRect().top)));
  expect(tops).toHaveLength(3);
  expect(new Set(tops).size).toBe(3);
  await expect(board(page)).toBeVisible();
  await fits(page);
  await page.emulateMedia({ colorScheme: "dark", reducedMotion: "reduce" });
  await page.screenshot({ path: info.outputPath("today-questions-mobile.png"), fullPage: true });
});

test("Today reports when questions cannot be loaded", async ({ context, page }) => {
  await fixtures(context);
  await plan(page);
  await page.route("**/api/questions?*", (route) =>
    route.fulfill({ status: 500, json: { errorCode: "unavailable" } }),
  );
  await page.goto("/");
  await expect(board(page).getByRole("alert")).toContainText("Questions are unavailable.");
  await expect(
    page.getByRole("button", { name: "Questions unanswered: unavailable" }),
  ).toBeVisible();
  await page.unroute("**/api/questions?*");
  await board(page).getByRole("button", { name: "Retry" }).click();
  await expect(board(page).getByRole("alert")).toHaveCount(0);
});

const list = (page: Page) =>
  page.getByRole("list", { name: "Questions and answers" }).getByRole("listitem");

test("Each Updated number and bar opens Questions with the same questions", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await plan(page);
  await page.setViewportSize({ width: 1440, height: 960 });
  await page.goto("/");

  // Updated today: the same four questions, narrowed to one day.
  await page.getByRole("button", { name: "Questions updated today: 4" }).click();
  await expect(page).toHaveURL(/#\/questions$/);
  await expect(list(page)).toHaveCount(4);
  await expect(page.getByRole("button", { name: "Remove filter Updated Dec 17" })).toBeVisible();

  // The week number keeps its whole range.
  await page.getByRole("button", { name: "Today", exact: true }).click();
  await page.getByRole("button", { name: "Questions updated in the last 7 days: 4" }).click();
  await expect(list(page)).toHaveCount(4);
  await expect(
    page.getByRole("button", { name: "Remove filter Updated Dec 11 – Dec 17" }),
  ).toBeVisible();

  // A bar opens its own day. A quiet day shows no questions.
  await page.getByRole("button", { name: "Today", exact: true }).click();
  await board(page)
    .getByRole("button", { name: /^Thursday, December 17: 4/ })
    .click();
  await expect(list(page)).toHaveCount(4);
  await page.getByRole("button", { name: "Today", exact: true }).click();
  await board(page)
    .getByRole("button", { name: /^Friday, December 11: 0/ })
    .click();
  await expect(page.getByRole("heading", { name: "No matching questions" })).toBeVisible();
  await page.getByRole("button", { name: "Remove filter Updated Dec 11" }).click();
  await expect(list(page)).toHaveCount(4);

  await page.getByRole("button", { name: "Today", exact: true }).click();
  await board(page).getByRole("button", { name: "All updated this week" }).click();
  await expect(list(page)).toHaveCount(4);
});

test("Questions filters by the days a question was updated", async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  await page.setViewportSize({ width: 1440, height: 960 });
  await page.goto("/#/questions");
  await expect(list(page)).toHaveCount(4);
  await page.getByRole("button", { name: "Filters" }).click();
  await page.getByLabel("Updated from").fill("2026-12-18");
  await expect(page.getByRole("heading", { name: "No matching questions" })).toBeVisible();
  // Moving the start past the end drags the end along.
  await page.getByLabel("Updated to").fill("2026-12-19");
  await page.getByLabel("Updated from").fill("2026-12-20");
  await expect(page.getByLabel("Updated to")).toHaveValue("2026-12-20");
  await page.getByLabel("Updated from").fill("2026-12-17");
  await page.getByLabel("Updated to").fill("2026-12-17");
  await expect(list(page)).toHaveCount(4);
  await expect(page.getByRole("button", { name: "Remove filter Updated Dec 17" })).toBeVisible();
  await page.getByRole("button", { name: "Clear filters" }).click();
  await expect(page.getByLabel("Updated from")).toHaveValue("");
  await expect(list(page)).toHaveCount(4);
});
