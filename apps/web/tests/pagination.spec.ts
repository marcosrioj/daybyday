import { expect, test } from "@playwright/test";
import { fixtures, lists } from "./fixtures";
import { backupFixture } from "./backup-fixture";
import { createItem } from "../src/domains/planning/items";
import { newEvent } from "../src/domains/planning/calendar";

test("task pages keep their own size, clear bulk selection and support jumping on a phone", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const tasks = Array.from({ length: 52 }, (_, i) => ({
    ...createItem(lists[0], null, "Entry " + String(i).padStart(2, "0")),
    id: String(i),
  }));
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks } }),
  );
  await page.setViewportSize({ width: 320, height: 720 });
  await page.goto("/#/tasks");
  const pager = page.getByRole("navigation", { name: "Pagination" });
  const size = pager.getByLabel("Rows per page");
  await page.getByLabel("Select this page").check();
  await size.selectOption("5");
  await expect(page.getByLabel("Select this page")).not.toBeChecked();
  await expect(pager).toContainText("Page 1 of 11");
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320);
  await pager.getByLabel("Go to page").fill("8");
  await pager.getByRole("button", { name: "Go" }).click();
  await expect(pager).toContainText("36–40 of 52");
  await pager.getByRole("button", { name: "Last page" }).click();
  await expect(pager).toContainText("51–52 of 52");
  await expect(page.getByText("Entry 51", { exact: true })).toBeVisible();
  await page.reload();
  await expect(size).toHaveValue("5");
  await page.goto("/#/inbox");
  await expect(size).toHaveValue("25");
  await size.selectOption("50");
  await page.getByLabel("Select up to 25").check();
  await expect(page.getByText("25 of 50 selected")).toBeVisible();
});

test("calendar pages count distinct events and keep agenda selection across pages", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const day = "2026-12-18";
  await page.clock.setFixedTime(new Date(day + "T19:00:00Z"));
  const events = Array.from({ length: 6 }, (_, i) => ({
    ...newEvent(day, "Workshop " + (i + 1)),
    endDate: i === 0 ? "2026-12-20" : "2026-12-19",
  }));
  await page.route("**/api/planning/calendar?*", (route) =>
    route.fulfill({ json: { connected: true, events } }),
  );
  await page.goto("/#/today");
  const agenda = page.getByRole("navigation", { name: "Agenda pages" });
  await expect(agenda).toContainText("1–5 of 6");
  await agenda.getByRole("button", { name: "Next" }).click();
  await expect(page.getByText("Workshop 6", { exact: true })).toBeVisible();
  await page.goto("/#/calendar");
  const pager = page.getByRole("navigation", { name: "Event pages" });
  await pager.getByLabel("Rows per page").selectOption("5");
  await expect(page.getByText("Workshop 1", { exact: true })).toHaveCount(2);
  await page.getByRole("button", { name: "Select events" }).click();
  await page.getByLabel("Select matching events").check();
  await pager.getByRole("button", { name: "Next" }).click();
  await expect(page.getByText("6 of 6 selected")).toBeVisible();
  await expect(pager).toContainText("6–6 of 6");
  await expect(page.getByLabel("Select event · Workshop 6")).toBeChecked();
  await page.getByLabel("Find events").fill("Workshop 1");
  await expect(pager).toHaveCount(0);
  await expect(page.getByText("0 of 1 selected")).toBeVisible();
});

test("tag and question paging are independent and recover from a shortened result", async ({
  context,
  page,
}) => {
  await fixtures(context);
  let total = 12;
  const question = (i: number) => ({
    id: "00000000-0000-4000-8000-" + String(i + 1).padStart(12, "0"),
    question: "Question " + i,
    answer: null,
    tags: [],
    source: "web",
    version: 1,
    createdUtc: "2026-12-18T19:00:00Z",
    updatedUtc: "2026-12-18T19:00:00Z",
  });
  await page.route("**/api/questions**", (route) => {
    const url = new URL(route.request().url());
    if (url.pathname === "/api/questions/" + question(6).id)
      return route.fulfill({ json: question(6) });
    const offset = Number(url.searchParams.get("offset"));
    const end = offset + Number(url.searchParams.get("limit"));
    const items = Array.from({ length: total }, (_, i) =>
      url.pathname.endsWith("tags")
        ? { id: question(i).id, tag: "tag-" + i, count: 1 }
        : question(i),
    );
    return route.fulfill({ json: { items: items.slice(offset, end), hasMore: end < total } });
  });
  await page.goto("/#/questions");
  const tags = page.getByRole("navigation", { name: "Tag pages" });
  const pager = page.getByRole("navigation", { name: "Question pages" });
  await tags.getByRole("button", { name: "Next" }).click();
  await expect(tags).toContainText("11–12");
  await pager.getByLabel("Rows per page").selectOption("5");
  await pager.getByRole("button", { name: "Next" }).click();
  await expect(pager).toContainText("6–10");
  await expect(tags).toContainText("11–12");
  await expect(pager.getByRole("button", { name: "Last page" })).toHaveCount(0);
  const view = page.getByRole("link", { name: "View question · Question 6" });
  await view.press("Enter");
  await expect(page.getByRole("heading", { name: "Question 6" })).toBeVisible();
  await page.goBack();
  await expect(view).toBeFocused();
  await expect(pager).toContainText("6–10");
  await expect(tags).toContainText("11–12");
  total = 3;
  await page.getByRole("button", { name: "Refresh questions" }).click();
  await expect(pager).toHaveCount(0);
  await expect(tags).toHaveCount(0);
  await expect(page.getByRole("link", { name: "Question 0", exact: true })).toBeVisible();
  await expect(page.getByRole("option", { name: /tag-0/ })).toBeVisible();
});

test("a short last page keeps the backup actions stable under the sticky toolbar", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await backupFixture(context, 11);
  await page.setViewportSize({ width: 1280, height: 720 });
  await page.goto("/#/settings/backups");
  const pager = page.getByRole("navigation", { name: "Backup pages" });
  await pager.getByLabel("Rows per page").selectOption("5");
  await pager.getByRole("button", { name: "Last page" }).click();
  await expect(page).toHaveURL(/#\/settings\/backups\/page\/3$/);
  await expect(page.getByRole("heading", { name: "Saved backups" })).toBeFocused();
  const restore = page.getByRole("button", { name: "Restore", exact: true });
  await expect
    .poll(() =>
      restore.evaluate(async (button) => {
        const top = button.getBoundingClientRect().top;
        for (let i = 0; i < 5; i++) {
          await new Promise(requestAnimationFrame);
          if (button.getBoundingClientRect().top !== top) return false;
        }
        return true;
      }),
    )
    .toBe(true);
  await restore.click();
  await expect(page.getByRole("dialog", { name: "Restore database?" })).toBeVisible();
});

test("activity and linked details keep separate page sizes and preserve the last page", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const entries = Array.from({ length: 11 }, (_, i) => ({
    id: String(i + 1),
    interactionId: i === 10 ? null : "11",
    action: i === 10 ? "event_update" : "activity_append",
    source: "web",
    status: "succeeded",
    detail: "Workshop follow-up " + (i + 1),
    outcome: "",
    target: "",
    startedUtc: "2026-12-17T19:00:00Z",
    finishedUtc: "2026-12-17T19:00:01Z",
  }));
  await page.route("**/api/activity?*", (route) => {
    const params = new URL(route.request().url()).searchParams;
    const start = Number(params.get("offset"));
    const limit = Number(params.get("limit"));
    return route.fulfill({ json: entries.slice(start, start + limit) });
  });
  await page.goto("/#/activity");
  const activity = page.getByRole("navigation", { name: "Activity pages" });
  await activity.getByLabel("Rows per page").selectOption("10");
  await activity.getByRole("button", { name: "Next" }).click();
  await expect(activity).toContainText("11–11");
  await page.getByText("Workshop follow-up 11", { exact: true }).click();
  const history = page.getByRole("navigation", { name: "Interaction pages" });
  await expect(history.getByLabel("Rows per page")).toHaveValue("25");
  await history.getByLabel("Rows per page").selectOption("5");
  await history.getByRole("button", { name: "Next" }).click();
  await expect(history).toContainText("6–10");
  await history.getByRole("button", { name: "Next" }).click();
  await expect(history.getByRole("button", { name: "Next" })).toBeDisabled();
  await expect(history).toContainText("11–11");
  await page.keyboard.press("Escape");
  await expect(activity).toContainText("11–11");
  await expect(activity.getByLabel("Rows per page")).toHaveValue("10");
});
