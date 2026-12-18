import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";
import { backupFixture } from "./backup-fixture";

test("desktop navigation, the page trail and commands share one workspace", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await backupFixture(context);
  await page.setViewportSize({ width: 1280, height: 820 });
  await page.emulateMedia({ colorScheme: "light", reducedMotion: "reduce" });
  await page.goto("/");
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  const nav = page.getByRole("navigation", { name: "Workspace" });
  const trail = page.getByRole("navigation", { name: "Breadcrumb" });
  await expect(nav.getByRole("group")).toHaveCount(3);
  await expect(nav.getByRole("button", { name: "Today" })).toHaveAttribute("aria-current", "page");
  await expect(button("Google connected")).toBeVisible();
  await button("Collapse sidebar").click();
  await page.reload();
  await expect(button("Expand sidebar")).toBeVisible();
  await button("Questions").click();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Questions");
  await expect(trail).toContainText("Modules");
  await button("About Page").focus();
  await expect(page.getByRole("tooltip")).toContainText("MCP");
  await page.keyboard.press("Escape");
  await button("Expand sidebar").click();
  await button("Workspace menu").click();
  await button("Workspace backups").click();
  await expect(page).toHaveURL(/#\/settings\/backups$/);
  await expect(trail).toContainText("Account");
  await expect(page).toHaveTitle("Settings | DayByDay");
  await button("Search workspace").click();
  const search = page.getByRole("dialog", { name: "Search" });
  await search.getByRole("combobox").fill("rout");
  await search.getByRole("button", { name: "Routines" }).click();
  await expect(page).toHaveURL(/#\/routines$/);
  await expect(trail).toContainText("Administration");
  await page.goBack();
  await expect(page).toHaveURL(/#\/settings\/backups$/);
  await expect(search).toHaveCount(0);
});

test("the drawer yields to desktop navigation and account actions remain available", async ({
  page,
  context,
}) => {
  await fixtures(context, false);
  await page.emulateMedia({ colorScheme: "light", reducedMotion: "reduce" });
  await page.setViewportSize({ width: 320, height: 640 });
  await page.goto("/");
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await button("Open user menu").click();
  const toggle = page.getByRole("switch", { name: "Toggle dark mode" });
  await toggle.click();
  await expect(page.locator("html")).toHaveAttribute("data-theme", "dark");
  await expect(toggle).toHaveAttribute("aria-checked", "true");
  await button("Preferences").click();
  await expect(page).toHaveURL(/#\/settings\/preferences$/);
  await button("Notifications").click();
  await expect(page.getByRole("dialog", { name: "Notifications" })).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(page.getByRole("dialog")).toHaveCount(0);
  for (const width of [320, 414, 768, 1024, 1279]) {
    await page.setViewportSize({ width, height: 640 });
    await expect(button("Menu")).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
      width,
    );
  }
  await button("Menu").click();
  const drawer = page.getByRole("dialog", { name: "Workspace navigation" });
  await expect(drawer.getByRole("button", { name: "Google settings" })).toBeVisible();
  await page.setViewportSize({ width: 1280, height: 640 });
  await expect(drawer).toHaveCount(0);
  await expect(button("Menu")).toHaveCount(0);
  await expect(button("Collapse sidebar")).toBeVisible();
  await button("Google settings").click();
  await expect(page).toHaveURL(/#\/settings\/google$/);
});

test("the run notice opens just the failed and uncertain results", async ({ context, page }) => {
  await fixtures(context);
  await page.route("**/api/automation/runs", (route) =>
    route.fulfill({
      json: ["failed", "outcome_unknown", "failed", "completed"].map((status, index) => ({
        routineId: "routine-test",
        id: "record-" + index,
        status,
        scheduledUtc: "2026-12-17T16:00:00Z",
        finishedUtc: null,
        summary: "Result " + index,
      })),
    }),
  );
  await page.goto("/");
  const notice = page.getByRole("region", { name: "Runs requiring attention" });
  await expect(notice).toContainText("Failed · 2");
  await expect(notice).toContainText("Uncertain · 1");
  await notice.getByRole("button", { name: "Review runs" }).click();
  await expect(page).toHaveURL(/#\/runs\/failures$/);
  await expect(page.getByRole("list", { name: "Run history" }).getByRole("listitem")).toHaveCount(
    3,
  );
  await expect(page.getByText("Result 3")).toHaveCount(0);
  await page.goBack();
  await expect(notice).toBeVisible();
});
