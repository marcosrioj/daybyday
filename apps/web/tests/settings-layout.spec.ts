import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

test("Settings sections form one scrolling row of tabs on a phone and keep the open one in view", async ({
  context,
  page,
}, info) => {
  await fixtures(context);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/#/settings/integrations");
  const tabs = page.getByRole("navigation", { name: "Settings" });
  const buttons = tabs.getByRole("button");
  await expect(buttons).toHaveCount(7);
  const tops = await buttons.evaluateAll((nodes) =>
    nodes.map((node) => Math.round(node.getBoundingClientRect().top)),
  );
  expect(new Set(tops).size).toBe(1);
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);

  // Choosing a section at the far end scrolls the row so that the open tab stays visible.
  await buttons.filter({ hasText: "Preferences" }).click();
  await expect(page.getByRole("heading", { name: "Appearance" })).toBeVisible();
  const inView = () =>
    tabs.evaluate((strip) => {
      const area = strip.getBoundingClientRect();
      const open = strip.querySelector("[aria-current]")!.getBoundingClientRect();
      return open.left >= area.left - 1 && open.right <= area.right + 1;
    });
  await expect.poll(inView).toBe(true);
  expect(await tabs.getAttribute("data-start")).toBe("true");
  await page.emulateMedia({ colorScheme: "dark", reducedMotion: "reduce" });
  await page.screenshot({ path: info.outputPath("settings-mobile.png") });
});

test("Appearance lives in Preferences and Settings lists its sections down the side on desktop", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto("/#/settings/integrations");
  await expect(page.getByRole("group", { name: "Theme" })).toHaveCount(0);
  const tabs = page.getByRole("navigation", { name: "Settings" });
  await expect(tabs.getByRole("button")).toHaveCount(7);
  const lefts = await tabs
    .getByRole("button")
    .evaluateAll((nodes) => nodes.map((node) => Math.round(node.getBoundingClientRect().left)));
  expect(new Set(lefts).size).toBe(1);
  await tabs.getByRole("button", { name: "Preferences" }).click();
  await expect(page.getByRole("heading", { name: "Appearance" })).toBeVisible();
  await expect(page.getByRole("radio", { name: "System" })).toBeChecked();
});
