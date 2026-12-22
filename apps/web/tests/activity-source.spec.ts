import { expect, test, type Locator } from "@playwright/test";
import { demoCalendar } from "../dev/calendar";
import { fixtures, pageOf } from "./fixtures";

async function checkSources(list: Locator, labels: string[]) {
  const sources = list.locator(".activity-source");
  await expect(sources).toHaveText(labels.map((label) => "Source · " + label));
  for (const source of await sources.all()) await expect(source).toBeVisible();
  expect(await list.evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
}

test("each interaction and its notes keep their own source across activity and event views", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const calendar = demoCalendar("2026-12-17");
  await page.route("**/api/planning/calendar/brief", async (route) => {
    const response = await calendar(new Request(route.request().url()));
    await route.fulfill({ json: await response.json() });
  });
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto("/#/activity");
  const log = page.getByRole("list", { name: "Interaction log" });
  await log.getByRole("button", { name: /Update event/ }).click();
  const dialog = page.getByRole("dialog", { name: "Interaction details" });
  const history = dialog.getByRole("list", { name: "Interaction history" });
  await checkSources(history, ["MCP - Claude"]);
  await dialog.getByText("Add details", { exact: true }).click();
  await dialog.getByLabel("Details", { exact: true }).fill("Room confirmed.");
  await dialog.getByRole("button", { name: "Add to log" }).click();
  await checkSources(history, ["Web", "MCP - Claude"]);
  await page.setViewportSize({ width: 320, height: 720 });
  await checkSources(history, ["Web", "MCP - Claude"]);
  await dialog.getByRole("link", { name: "View event" }).click();
  await expect(page.getByRole("heading", { name: "Weekly studio review" })).toBeVisible();
  const panel = page.getByRole("region", { name: "Activity", exact: true });
  for (const width of [320, 768, 1440]) {
    await page.setViewportSize({ width, height: 900 });
    await checkSources(panel, ["Web", "MCP - Claude"]);
  }
  await panel.getByText("Room confirmed.", { exact: true }).click();
  await checkSources(history, ["Web", "MCP - Claude"]);
});

test("task activity names Mail, unknown and unrecognized sources without losing the entry", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await page.route("**/api/activity?*", (route) =>
    route.fulfill({
      json: pageOf(
        [
          { source: "mail" },
          { source: "" },
          { source: "Other import" },
          { source: "mcp" },
          { source: "mcp", agent: "m".repeat(80) },
        ].map((origin, i) => ({
          id: String(i),
          ...origin,
          action: "task_create",
          status: "succeeded",
          target: "list=demo task=supplies",
          startedUtc: "2026-12-17T15:00:00Z",
        })),
      ),
    }),
  );
  await page.setViewportSize({ width: 360, height: 820 });
  await page.emulateMedia({ colorScheme: "dark" });
  await page.goto("/#/today/task/view/demo/supplies");
  const panel = page.getByRole("region", { name: "Activity", exact: true });
  await checkSources(panel, ["Mail", "Unknown", "Other import", "MCP", "MCP - " + "m".repeat(80)]);
});
