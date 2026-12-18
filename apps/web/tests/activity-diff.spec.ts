import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

test("Activity filters changes and shows only changed or removed lines in the interaction", async ({
  context,
  page,
}, info) => {
  await fixtures(context);
  const requests: URL[] = [];
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname === "/api/activity") requests.push(url);
  });
  await page.setViewportSize({ width: 1440, height: 960 });
  await page.goto("/#/activity");
  const log = page.getByRole("list", { name: "Interaction log" });
  await expect(log.getByText("Changes", { exact: true })).toHaveCount(3);
  await expect(page.getByText("Sketch in pencil")).toHaveCount(0);
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByRole("checkbox", { name: "Changes only" }).check();
  await expect(log.getByRole("listitem")).toHaveCount(3);
  expect(requests.some((url) => url.searchParams.get("changesOnly") === "true")).toBe(true);
  const update = log.getByRole("button", { name: /Update event/ });
  await update.press("Enter");
  const dialog = page.getByRole("dialog");
  const changes = dialog.getByRole("region", { name: "Changes" });
  await expect(changes.getByRole("heading", { name: "Description" })).toBeVisible();
  await expect(changes.locator("del code")).toHaveText([
    "Thursday at 2 p.m.",
    "Studio 2",
    "Sketch in pencil",
  ]);
  await expect(changes.locator("ins code")).toHaveText([
    "Friday at 10 a.m.",
    "Studio 4",
    "Sketch in charcoal",
  ]);
  await expect(changes).not.toContainText("Workshop agenda");
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("activity-diff.png") });
  await page.keyboard.press("Escape");
  await expect(update).toBeFocused();

  await page.setViewportSize({ width: 360, height: 820 });
  await page.emulateMedia({ colorScheme: "dark" });
  await page.getByLabel("Action", { exact: true }).selectOption("task_delete");
  await expect(log.getByRole("listitem")).toHaveCount(1);
  await log.getByRole("button", { name: /Delete task/ }).click();
  await expect(changes.locator("del code")).toHaveText(["Pick up the library books", "2026-12-17"]);
  await expect(changes.locator("ins")).toHaveCount(0);
  expect(await dialog.evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
  await page.screenshot({ path: info.outputPath("activity-deletion-mobile.png") });
  await page.keyboard.press("Escape");
  await page.getByRole("button", { name: "Clear (2)" }).click();
  await expect(log.getByRole("listitem")).toHaveCount(6);
  expect(requests.some((url) => url.searchParams.get("changesOnly") === "false")).toBe(false);
  expect(requests.some((url) => url.href.includes("charcoal"))).toBe(false);
  expect(await page.evaluate(() => JSON.stringify([localStorage, sessionStorage]))).not.toContain(
    "charcoal",
  );
});
