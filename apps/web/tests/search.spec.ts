import { expect, test, type Page } from "@playwright/test";
import { demoServer } from "./demo-server";
import { createItem } from "../src/domains/planning/items";

const today = "2026-12-17";
const lists = [{ id: "demo", title: "Demo" }];

async function openSearch(page: Page) {
  await expect(page.getByRole("button", { name: "Knowledge", exact: true })).toBeVisible();
  await page.keyboard.press("Control+k");
  const dialog = page.getByRole("dialog", { name: "Search" });
  return { dialog, field: dialog.getByRole("combobox") };
}

test.beforeEach(({ page }) => page.clock.setFixedTime(new Date(today + "T19:00:00Z")));

test("the search looks inside answers, tasks and events and keeps the typed text private", async ({
  page,
}, info) => {
  await demoServer(page, today);
  await page.goto("/#/settings/preferences");
  const { dialog, field } = await openSearch(page);
  await expect(dialog.getByText(/events of the next 62 days/)).toBeVisible();
  await field.fill("neighbourhood");
  const answers = dialog.getByRole("region", { name: "Questions and answers" });
  await expect(dialog.getByRole("status")).toHaveText("1 question");
  await expect(answers).toContainText("Group stops by neighbourhood.");
  // The page of a match in the question alone does not say the question twice.
  await field.fill("group errands");
  await expect(answers.getByRole("link")).toHaveText("How should I group errands?");
  await answers.getByRole("link").click();
  await expect(page).toHaveURL(/#\/questions\/view\/[\w-]+$/);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Question details");
  await page.goBack();
  await expect(page).toHaveURL(/#\/settings\/preferences$/);
  await expect(dialog).toHaveCount(0);

  await openSearch(page);
  await field.fill("studio");
  await expect(dialog.getByRole("status")).toHaveText("1 task · 4 events");
  await page.screenshot({ path: info.outputPath("search.png") });
  expect(page.url()).not.toContain("studio");
  expect(
    await page.evaluate(() => JSON.stringify(localStorage) + JSON.stringify(sessionStorage)),
  ).not.toContain("studio");
  // A row keeps its actions, and the results follow the change.
  const tasks = dialog.getByRole("region", { name: "Tasks" });
  await tasks.getByRole("button", { name: /^Complete or reopen/ }).click();
  await expect(tasks.locator(".done")).toHaveCount(1);
  await tasks.getByRole("link", { name: /^Pick up drawing supplies/ }).click();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Task details");
});

test("a search tells typing, loading, failing and finding nothing apart", async ({ page }) => {
  await demoServer(page, today);
  let answer = "fail";
  const requests: string[] = [];
  await page.route("**/api/overview/search?*", (route) => {
    requests.push(new URL(route.request().url()).searchParams.get("query")!);
    return answer === "fail" ? route.fulfill({ status: 503, json: {} }) : route.fallback();
  });
  await page.goto("/");
  const { dialog, field } = await openSearch(page);
  await field.fill("   ");
  await expect(dialog.getByText(/events of the next 62 days/)).toBeVisible();
  await field.pressSequentially("studio", { delay: 20 });
  await expect(dialog.getByRole("alert")).toContainText("Could not confirm");
  // One pause in the typing asks once.
  expect(requests).toEqual(["studio"]);
  answer = "find";
  await dialog.getByRole("button", { name: "Retry" }).click();
  await expect(dialog.getByRole("status")).toHaveText("1 task · 4 events");
  await field.fill("no such thing");
  await expect(dialog.getByRole("status")).toHaveText("No tasks, events or questions match.");
  await field.fill("x".repeat(130));
  await expect(field).toHaveValue("x".repeat(100));
});

test("a long list says that it is cut, and a task added a moment ago opens and loads", async ({
  page,
}) => {
  await page.setViewportSize({ width: 320, height: 640 });
  await demoServer(page, today);
  const rows = Array.from({ length: 25 }, (_, index) => ({
    ...createItem(lists[0], today, "Entry " + index),
    id: "entry-" + index,
    etag: '"v1"',
  }));
  let loaded = rows.slice(1);
  await page.route("**/api/planning/tasks", (route) =>
    route.fulfill({ json: { lists, tasks: loaded } }),
  );
  await page.route("**/api/planning/tasks/find/entry-0", (route) =>
    route.fulfill({ json: rows[0] }),
  );
  await page.route("**/api/overview/search?*", (route) =>
    route.fulfill({
      json: {
        query: "entry",
        tasks: rows.map(({ id, title, dueDate }) => ({ id, title, date: dueDate, snippet: title })),
        events: [],
        questions: [],
        mail: [],
        skipped: ["mail"],
        unavailable: [],
      },
    }),
  );
  await page.goto("/#/questions");
  await page.getByRole("button", { name: "Search DayByDay" }).click();
  const dialog = page.getByRole("dialog", { name: "Search" });
  const added = dialog.getByRole("link", { name: /^Entry 0/ });
  await dialog.getByRole("combobox").fill("entry");
  await expect(dialog.getByText(/Only the first 25 are shown/)).toBeVisible();
  await expect(added).toHaveAttribute("href", "#/calendar/task/view/%40default/entry-0");
  // It is read on its own while the loaded tasks do not have it.
  await added.click();
  await expect(page.getByRole("article")).toContainText("Entry 0");
  await page.goBack();
  await page.getByRole("button", { name: "Search DayByDay" }).click();
  await dialog.getByRole("combobox").fill("entry");
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320);
  loaded = rows;
  await dialog.getByRole("combobox").fill("entry ");
  await dialog.getByRole("combobox").fill("entr");
  await expect(dialog.getByRole("button", { name: "Complete or reopen · Entry 0" })).toBeVisible();
  await expect(added).toHaveAttribute("href", "#/calendar/task/view/demo/entry-0");
});
