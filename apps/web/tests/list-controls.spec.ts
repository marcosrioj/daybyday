import { expect, test } from "@playwright/test";
import { createItem } from "../src/domains/planning/items";
import { fixtures, lists } from "./fixtures";

test("the overdue filter survives Back and Forward while task rows adapt to the viewport", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-18T18:00:00Z"));
  const tasks = ["2026-12-16", "2026-12-17", "2026-12-18"].map((date, index) => ({
    ...createItem(lists[0], date, "Sample " + index + " " + "a".repeat(120)),
    id: "task-" + index,
  }));
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks } }),
  );
  await page.goto("/#/tasks/overdue");
  const entries = page.getByRole("list", { name: "Tasks" }).getByRole("listitem");
  await expect(entries).toHaveCount(2);
  await expect(entries.first()).toContainText("Sample 0");
  await expect(entries.last()).toContainText("Sample 1");
  const filters = page.getByRole("button", { name: "Filters", exact: true });
  await expect(filters).toHaveAttribute("aria-expanded", "false");
  await filters.click();
  await expect(
    page.getByRole("group", { name: "Filter by date" }).getByRole("button", { name: /Overdue/ }),
  ).toHaveAttribute("aria-pressed", "true");
  for (const width of [320, 360, 375, 414, 768, 1024, 1279, 1280, 1440]) {
    await page.setViewportSize({ width, height: 800 });
    const header = page.locator(".task-table .list-head");
    if (width < 1280) await expect(header).toBeHidden();
    else await expect(header).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
      width,
    );
    const navigation = width < 1280 ? "Menu" : "Collapse sidebar";
    await expect(page.getByRole("button", { name: navigation, exact: true })).toBeVisible();
    expect(await entries.first().evaluate((row) => row.scrollWidth <= row.clientWidth + 1)).toBe(
      true,
    );
  }
  await page.getByRole("button", { name: "Clear (1)" }).click();
  await expect(page).toHaveURL(/#\/tasks$/);
  await expect(entries).toHaveCount(3);
  await page.goBack();
  await expect(entries).toHaveCount(2);
  await page.goForward();
  await expect(entries).toHaveCount(3);
});

test("opening a new page of tasks returns focus to its first results on a phone", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const tasks = Array.from({ length: 51 }, (_, index) => ({
    ...createItem(lists[0], null, "Task " + String(index).padStart(2, "0")),
    id: "task-" + index,
  }));
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks } }),
  );
  await page.setViewportSize({ width: 360, height: 780 });
  await page.goto("/#/tasks");
  await page.getByRole("button", { name: "Next", exact: true }).click();
  const first = page.getByRole("list", { name: "Tasks" }).getByRole("listitem").first();
  await expect(first).toContainText("Task 25");
  await expect(first).toBeInViewport();
  await expect(page.locator(".results")).toBeFocused();
});
