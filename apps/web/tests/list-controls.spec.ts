import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

test("the failures route survives Back and Forward while run records adapt to the viewport", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const rows = ["failed", "outcome_unknown", "completed"].map((status, index) => ({
    id: "run-" + index,
    routineId: "routine-test",
    scheduledUtc: "2026-12-18T00:00:00Z",
    finishedUtc: "2026-12-18T00:01:00Z",
    summary: "Sample " + "a".repeat(120),
    status,
  }));
  await page.route("**/api/automation/runs", (route) => route.fulfill({ json: rows }));
  await page.goto("/#/runs/failures");
  const entries = page.getByRole("list", { name: "Run history" }).getByRole("listitem");
  await expect(entries).toHaveCount(2);
  await expect(entries.first()).toContainText("run-0");
  await expect(entries.last()).toContainText("run-1");
  const filters = page.getByRole("button", { name: "Filters", exact: true });
  await expect(filters).toHaveAttribute("aria-expanded", "false");
  await filters.click();
  await expect(page.getByLabel("Run status", { exact: true })).toHaveValue("failures");
  for (const width of [320, 360, 375, 414, 768, 1024, 1279, 1280, 1440]) {
    await page.setViewportSize({ width, height: 800 });
    const header = page.locator(".run-table .list-head");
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
  await expect(page).toHaveURL(/#\/runs$/);
  await expect(entries).toHaveCount(3);
  await page.goBack();
  await expect(entries).toHaveCount(2);
  await page.goForward();
  await expect(entries).toHaveCount(3);
});

test("opening a new page of runs returns focus to its first results on a phone", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const runs = Array.from({ length: 51 }, (_, index) => ({
    id: "run-" + index,
    routineId: "routine-test",
    scheduledUtc: "2026-12-18T00:00:00Z",
    finishedUtc: "2026-12-18T00:01:00Z",
    summary: "Routine finished",
    status: "completed",
  }));
  await page.route("**/api/automation/runs", (route) => route.fulfill({ json: runs }));
  await page.setViewportSize({ width: 360, height: 780 });
  await page.goto("/#/runs");
  await page.getByRole("button", { name: "Next", exact: true }).click();
  const first = page.getByRole("list", { name: "Run history" }).getByRole("listitem").first();
  await expect(first).toContainText("run-25");
  await expect(first).toBeInViewport();
  await expect(page.locator(".list-results")).toBeFocused();
});
