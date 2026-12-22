import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

const labels = ["Failed", "Started", "Succeeded", "Cancelled", "Changes only"];

for (const width of [320, 360, 414, 520, 700, 1280]) {
  test(`Activity status buttons stay whole and visible at ${width} px`, async ({
    context,
    page,
  }) => {
    await fixtures(context);
    await page.setViewportSize({ width, height: 820 });
    await page.goto("/#/activity");
    const bar = page.locator(".activity-overview");
    await expect(bar).toBeVisible();

    // Every button sits fully inside the bar and the viewport: nothing hides behind a sideways scroll.
    const barBox = (await bar.boundingBox())!;
    for (const label of labels) {
      const button = bar.getByRole("button", { name: label, exact: true });
      await expect(button).toBeVisible();
      const box = (await button.boundingBox())!;
      expect(box.x, label + " starts inside the bar").toBeGreaterThanOrEqual(barBox.x - 0.5);
      expect(box.x + box.width, label + " ends inside the bar").toBeLessThanOrEqual(
        barBox.x + barBox.width + 0.5,
      );
      expect(box.x + box.width, label + " ends inside the screen").toBeLessThanOrEqual(width);
      // One line of text: a wrapped label would make the button taller than its row.
      expect(box.height, label + " keeps one line").toBeLessThanOrEqual(40);
    }
    expect(
      await bar.evaluate((el) =>
        [...el.querySelectorAll<HTMLElement>(".kind-groups, .kind-filters")].every(
          (part) => part.scrollWidth <= part.clientWidth,
        ),
      ),
    ).toBe(true);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(
      true,
    );

    // A button without a count has the same room on both sides of its content.
    const padding = await bar
      .getByRole("button", { name: "Succeeded", exact: true })
      .evaluate((el) => {
        const style = getComputedStyle(el);
        return [style.paddingLeft, style.paddingRight];
      });
    expect(padding[0]).toBe(padding[1]);
  });
}

test("Choosing a status shows its count and a second choice clears it", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.setViewportSize({ width: 360, height: 820 });
  await page.goto("/#/activity");
  // Once chosen, the count joins the accessible name, so find the button by its kind.
  const failed = page.locator('button.kind-chip[data-kind="failed"]');
  await expect(failed).toHaveAttribute("aria-pressed", "false");
  await failed.click();
  await expect(failed).toHaveAttribute("aria-pressed", "true");
  await expect(failed.locator("span")).toHaveText("1");
  const box = (await failed.boundingBox())!;
  expect(box.x + box.width).toBeLessThanOrEqual(360);
  await failed.click();
  await expect(failed).toHaveAttribute("aria-pressed", "false");
  await expect(failed.locator("span")).toHaveCount(0);
});
