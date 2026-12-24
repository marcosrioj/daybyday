import { expect, test } from "@playwright/test";
import { createItem } from "../src/domains/planning/items";
import { fixtures, lists } from "./fixtures";

test("wide pages use the available workspace with either sidebar width", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await page.emulateMedia({ reducedMotion: "reduce" });
  await page.setViewportSize({ width: 1920, height: 1080 });
  await page.goto("/#/today");
  const checkEdges = async (selector: string) => {
    const content = page.locator(selector);
    await expect(content).toBeVisible();
    const bounds = await content.evaluate((element) => {
      const main = element.closest("main")!;
      const start = main.getBoundingClientRect().left;
      const trail = main.querySelector("nav[aria-label='Breadcrumb']")!.getBoundingClientRect();
      const panel = element.getBoundingClientRect();
      return {
        left: panel.left - start,
        right: start + main.clientWidth - panel.right,
        alignment: Math.abs(trail.left - panel.left),
        overflow: main.scrollWidth - main.clientWidth,
      };
    });
    expect(bounds.left).toBeGreaterThan(0);
    expect(bounds.left).toBeLessThanOrEqual(36);
    expect(Math.abs(bounds.left - bounds.right)).toBeLessThanOrEqual(1);
    expect(bounds.alignment).toBeLessThanOrEqual(1);
    expect(bounds.overflow).toBeLessThanOrEqual(1);
  };
  await checkEdges(".dashboard .overview");
  await page.getByRole("button", { name: "Collapse sidebar" }).click();
  await expect(page.getByRole("button", { name: "Expand sidebar" })).toBeVisible();
  await page.setViewportSize({ width: 2560, height: 1440 });
  await checkEdges(".dashboard .overview");
  await page.getByRole("button", { name: "Activity", exact: true }).click();
  await checkEdges(".list-results");
  await page.getByRole("button", { name: "Settings", exact: true }).click();
  await checkEdges(".settings-layout");
});

test("task dates and list name stay together on phones and tablets", async ({ page, context }) => {
  await fixtures(context);
  // On its own day a deadline says Today instead of its date.
  await page.clock.setFixedTime(new Date("2026-12-18T16:00:00Z"));
  const task = {
    ...createItem(lists[0], "2026-12-17", "Plan the workshop"),
    id: "workshop",
    deadline: "2026-12-24",
  };
  await page.route("**/api/planning/tasks", (route) =>
    route.fulfill({ json: { lists, tasks: [task] } }),
  );
  await page.setViewportSize({ width: 320, height: 740 });
  await page.goto("/#/calendar/tasks");
  const row = page.locator(".day-panel .item-row");
  await expect(row).toContainText("Plan the workshop");
  for (const width of [320, 390, 768, 1024]) {
    await page.setViewportSize({ width, height: 900 });
    const meta = row.locator(".meta");
    await expect(meta).toContainText(lists[0].title);
    await expect(meta).toContainText("Dec 17");
    await expect(meta).toContainText("Deadline · Dec 24");
    expect(await row.evaluate((el) => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
  }
});
