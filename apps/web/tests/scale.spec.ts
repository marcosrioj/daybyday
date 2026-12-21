import { expect, test } from "@playwright/test";
import { fixtures, lists } from "./fixtures";
import { createItem } from "../src/domains/planning/items";

// Measures the web app with a large task list. Skipped unless DAY_MEASURE_SCALE=1.
// Run: DAY_MEASURE_SCALE=1 DAY_SCALE_TASKS=20000 npx playwright test tests/scale.spec.ts --project chromium
const measure = process.env.DAY_MEASURE_SCALE === "1";
const count = Number(process.env.DAY_SCALE_TASKS ?? 20000);

test.skip(!measure, "Set DAY_MEASURE_SCALE=1 to measure a large collection.");

test(`calendar list with ${count} tasks`, async ({ page, context }) => {
  test.setTimeout(180_000);
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-18T19:00:00Z"));
  const tasks = Array.from({ length: count }, (_, i) => ({
    ...createItem(lists[i % 2], null, "Entry " + String(i).padStart(5, "0")),
    id: String(i),
    dueDate: new Date(Date.UTC(2026, 11, 1 + (i % 120))).toISOString().slice(0, 10),
    completed: i % 3 === 0,
    description: "Synthetic notes for entry " + i + ". ".repeat(8),
  }));
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks } }),
  );
  const lines: string[] = [];
  const started = Date.now();
  await page.goto("/#/calendar/tasks");
  const pager = page.getByRole("navigation", { name: "Calendar pages" });
  await expect(pager).toBeVisible({ timeout: 120_000 });
  lines.push(`first list rendered after ${Date.now() - started} ms`);
  lines.push(`pager: ${(await pager.innerText()).replace(/\s+/g, " ")}`);
  let mark = Date.now();
  await page.getByLabel("Find events and tasks").fill("Entry 1999");
  await expect(pager).toContainText(/1–\d of \d+Rows/, { timeout: 60_000 });
  lines.push(`search narrowed after ${Date.now() - mark} ms`);
  mark = Date.now();
  await page.getByLabel("Find events and tasks").fill("");
  await expect(pager).toContainText("1–25 of", { timeout: 60_000 });
  lines.push(`search cleared after ${Date.now() - mark} ms`);
  mark = Date.now();
  await pager.getByRole("button", { name: "Last page" }).click();
  await expect(pager).toContainText("Page");
  lines.push(`last page after ${Date.now() - mark} ms`);
  const heap = await page.evaluate(
    () =>
      (performance as unknown as { memory?: { usedJSHeapSize: number } }).memory?.usedJSHeapSize ??
      0,
  );
  lines.push(`JS heap ${(heap / 1048576).toFixed(0)} MiB`);
  console.log(lines.join("\n"));
});
