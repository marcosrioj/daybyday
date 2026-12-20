import { expect, test } from "@playwright/test";
import { createItem } from "../src/domains/planning/items";
import { fixtures, lists } from "./fixtures";
import { backupFixture } from "./backup-fixture";

test("desktop navigation opens settings directly and search preserves the page trail", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await backupFixture(context);
  await page.setViewportSize({ width: 1280, height: 820 });
  await page.emulateMedia({ colorScheme: "light", reducedMotion: "reduce" });
  await page.goto("/");
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  const nav = page.getByRole("navigation", { name: "Main" });
  const trail = page.getByRole("navigation", { name: "Breadcrumb" });
  await expect(button("Google connected")).toBeVisible();
  await expect(page.getByRole("button", { name: /workspace/i })).toHaveCount(0);
  await expect(nav.getByRole("group")).toHaveCount(3);
  await expect(nav.getByRole("button", { name: "Today" })).toHaveAttribute("aria-current", "page");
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
  await nav.getByRole("button", { name: "Settings" }).click();
  const settings = page.getByRole("navigation", { name: "Settings" });
  await expect(settings.getByRole("button", { name: "Google" })).toHaveAttribute(
    "aria-current",
    "page",
  );
  await settings.getByRole("button", { name: "MCP access" }).click();
  await expect(page).toHaveURL(/#\/settings\/mcp$/);
  await settings.getByRole("button", { name: "Backups" }).click();
  await expect(page).toHaveURL(/#\/settings\/backups$/);
  await expect(trail).toContainText("Account");
  await expect(page).toHaveTitle("Settings | DayByDay");
  await button("Search DayByDay").click();
  const search = page.getByRole("dialog", { name: "Search" });
  await search.getByRole("combobox").fill("acti");
  await search.getByRole("button", { name: "Activity" }).click();
  await expect(page).toHaveURL(/#\/activity$/);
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
  await expect(page.getByText("Owner", { exact: true }).filter({ visible: true })).toBeVisible();
  await expect(page.getByText(/workspace/i)).toHaveCount(0);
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
  const drawer = page.getByRole("dialog", { name: "Navigation" });
  await expect(drawer.getByRole("button", { name: "Google settings" })).toBeVisible();
  await expect(drawer.getByRole("button", { name: /workspace/i })).toHaveCount(0);
  await page.setViewportSize({ width: 1280, height: 640 });
  await expect(drawer).toHaveCount(0);
  await expect(button("Menu")).toHaveCount(0);
  await expect(button("Collapse sidebar")).toBeVisible();
  await button("Google settings").click();
  await expect(page).toHaveURL(/#\/settings\/google$/);
});

test("notifications open overdue tasks with earlier deadlines and skip completed items", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T19:00:00Z"));
  const tasks = [
    { ...createItem(lists[0], "2026-12-18", "Return books"), id: "books", deadline: "2026-12-16" },
    { ...createItem(lists[1], "2026-12-16", "Finish reading"), id: "read", completed: true },
    { ...createItem(lists[0], "2026-12-17", "Print pictures"), id: "prints" },
  ];
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks } }),
  );
  await page.goto("/");
  await page.getByRole("button", { name: "Notifications" }).click();
  const notice = page.getByRole("dialog", { name: "Notifications" });
  await notice.getByRole("button", { name: "Review 1 overdue task" }).click();
  await expect(page).toHaveURL(/#\/tasks\/overdue$/);
  const entries = page.getByRole("list", { name: "Tasks" }).getByRole("listitem");
  await expect(entries).toHaveCount(1);
  await expect(entries.first()).toContainText("Return books");
  await page.getByRole("textbox", { name: "Filter" }).fill("Print pictures");
  await expect(entries).toHaveCount(0);
  await page.getByRole("button", { name: "Notifications" }).click();
  await notice.getByRole("button", { name: "Review 1 overdue task" }).click();
  await expect(entries).toHaveCount(1);
  await expect(page.getByRole("textbox", { name: "Filter" })).toHaveValue("");
  await page.goBack();
  await page.goBack();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Today");
});
