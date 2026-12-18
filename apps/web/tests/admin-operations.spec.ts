import { test, expect } from "@playwright/test";
import { fixtures } from "./fixtures";
import { demoAutomation } from "../dev/automation";

test("question selection edits only the reviewed tags and clears on filters", async ({
  context,
  page,
}) => {
  await fixtures(context, false);
  await page.goto("/");
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await button("Questions").click();
  const select = page.getByRole("checkbox", { name: "Select this page" });
  await select.check();
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await button("Unanswered").click();
  await expect(select).not.toBeChecked();
  await expect(button("Edit tags")).toHaveCount(0);
  await button("Unanswered").click();
  await page.getByRole("checkbox", { name: /Select How should I group/ }).check();
  await page.getByRole("checkbox", { name: /Select Which projects/ }).check();
  await button("Edit tags").click();
  const dialog = page.getByRole("dialog");
  const input = dialog.getByRole("combobox", { name: "Tags" });
  await input.fill("wor");
  await dialog.getByRole("option", { name: /^work/ }).click();
  await input.fill("studio");
  await button("Add tags (2)").click();
  await expect(button("Filter by studio")).toHaveCount(2);
  await expect(button("Filter by work")).toHaveCount(4);
  await expect(select).not.toBeChecked();
  await select.check();
  await button("Edit tags").click();
  await button("Remove tags").click();
  await input.fill("studio");
  await button("Remove tags (2)").click();
  await expect(dialog).toHaveCount(0);
  await expect(button("Filter by studio")).toHaveCount(0);
  await expect(button("Filter by work")).toHaveCount(4);
  await page.setViewportSize({ width: 360, height: 700 });
  await select.check();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);
});

test("schedule changes require confirmation and disclose a partial failure", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const automation = demoAutomation("2026-12-18");
  const writes: string[] = [];
  await page.route("**/api/automation/**", async (route) => {
    const req = route.request();
    if (req.method() === "PUT") {
      const row = req.postDataJSON();
      writes.push(row.id);
      expect(row.version).toBe(1);
      expect(row.paused).toBe(false);
      if (row.id === "weekly") return route.fulfill({ status: 409 });
    }
    const result = await automation(
      new Request(req.url(), { method: req.method(), body: req.postData() }),
    );
    return route.fulfill({ status: result.status, json: await result.json() });
  });
  await page.goto("/");
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await button("Routines").click();
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByRole("combobox", { name: "Routine status" }).selectOption("paused");
  await page.getByRole("checkbox", { name: "Select visible routines" }).check();
  await button("Enable (2)").click();
  await button("Cancel").click();
  expect(writes).toEqual([]);
  await button("Enable (2)").click();
  await page.getByRole("dialog").getByRole("button", { name: "Enable (2)" }).click();
  const report = page.getByRole("dialog", { name: "Review changes" });
  await expect(report.getByRole("alert")).toContainText("1 saved · 1 unconfirmed");
  await expect(report).toContainText("Weekly summary");
  expect(writes.sort()).toEqual(["review", "weekly"]);
  await button("Back to list").click();
  await expect(page.getByRole("checkbox", { name: "Select visible routines" })).not.toBeChecked();
});

test("the runs list limits bulk cancellation to visible queued requests", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const base = {
    routineId: "routine-test",
    scheduledUtc: "2026-12-18T00:00:00Z",
    finishedUtc: null,
    summary: "Sample",
    status: "queued",
  };
  const rows = [
    { ...base, id: "show-1" },
    { ...base, id: "show-2", status: "completed" },
    { ...base, id: "hidden" },
  ];
  const cancelled: string[] = [];
  await page.route("**/api/automation/runs", (route) => route.fulfill({ json: rows }));
  await page.route("**/api/automation/runs/*/cancel", (route) => {
    const id = route.request().url().split("/").at(-2)!;
    cancelled.push(id);
    rows.find((row) => row.id === id)!.status = "cancelled";
    return route.fulfill({ json: true });
  });
  await page.goto("/");
  await page.getByRole("button", { name: "Runs", exact: true }).click();
  await page.getByRole("textbox", { name: "Filter runs" }).fill("show");
  await page.getByRole("checkbox", { name: "Select queued runs" }).check();
  await page.getByRole("button", { name: "Cancel selected" }).click();
  expect(cancelled).toEqual([]);
  await page.getByRole("button", { name: "Cancel runs (1)" }).click();
  await expect(page.getByText("Cancelled", { exact: true }).filter({ visible: true })).toHaveCount(
    1,
  );
  expect(cancelled).toEqual(["show-1"]);
});

test("question routes restore the current record without exposing drafts or replaying edits", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.goto("/#/questions");
  await page.getByRole("button", { name: /How should I group/ }).click();
  await expect(page).toHaveURL(/#\/questions\/view\/[\w-]+$/);
  const view = page.url();
  await page.getByRole("button", { name: "Edit question" }).click();
  await expect(page).toHaveURL(view.replace("/view/", "/edit/"));
  await page.getByLabel("Answer (optional)").fill("Draft stays private");
  expect(page.url()).not.toContain("Draft");
  await page.goBack();
  await expect(page.getByRole("dialog", { name: "Question and answer" })).toBeVisible();
  await page.goForward();
  await expect(page.getByLabel("Answer (optional)")).toHaveValue(/Group stops/);
  await page.goto(view.replace("/view/", "/delete/"));
  await page.reload();
  await expect(page.getByRole("dialog", { name: "Delete question?" })).toContainText(
    "How should I group",
  );
  await page.getByRole("button", { name: "Cancel" }).click();
  await expect(page).toHaveURL(view);
  await page.goto("/#/questions/bulk/tags");
  await page.reload();
  await expect(page).toHaveURL(/#\/questions$/);
  await expect(page.getByRole("dialog")).toHaveCount(0);
});

test("activity search stays local and the append route restores the interaction", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const requests: string[] = [];
  page.on("request", (request) => requests.push(request.url()));
  await page.goto("/#/activity");
  await page.getByRole("textbox", { name: "Search this activity page" }).fill("materials");
  const log = page.getByRole("list", { name: "Interaction log" });
  await expect(log.getByRole("listitem")).toHaveCount(1);
  await log.getByRole("button").click();
  await expect(page).toHaveURL(/#\/activity\/view\/[\w-]+$/);
  await page.locator("summary").click();
  await expect(page).toHaveURL(/#\/activity\/append\/[\w-]+$/);
  await page.reload();
  await expect(page.getByRole("textbox", { name: "Details", exact: true })).toBeVisible();
  await expect(page.getByRole("dialog")).toContainText("Prepare the workshop materials.");
  expect(requests.some((url) => url.includes("materials"))).toBe(false);
});

test("routine links are safe to open and only confirm performs a write", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const writes: string[] = [];
  page.on("request", (req) => {
    if (req.method() !== "GET") writes.push(req.url());
  });
  await page.goto("/#/routines/duplicate/routine-test");
  await expect(page.getByRole("textbox", { name: "Name" })).toHaveValue("Plan my day (2)");
  await page.goto("/#/routines/enable/routine-test");
  await page.reload();
  await expect(page.getByRole("dialog", { name: "Enable schedule" })).toContainText("Plan my day");
  await page.getByRole("button", { name: "Back", exact: true }).click();
  await expect(page).toHaveURL(/#\/routines$/);
  expect(writes).toEqual([]);
});
