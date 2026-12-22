import { expect, test, type Page, type Request as BrowserRequest } from "@playwright/test";
import { createDemo } from "../dev/demo";

const today = "2026-12-17";
async function prepare(page: Page) {
  const demo = createDemo(today);
  const writes: BrowserRequest[] = [];
  await page.clock.setFixedTime(new Date(today + "T18:00:00Z"));
  await page.route("**/api/**", async (route) => {
    const req = route.request();
    if (req.method() !== "GET") writes.push(req);
    const response = await demo(
      new Request(req.url(), {
        method: req.method(),
        headers: req.headers(),
        body: req.postData(),
      }),
    );
    await route.fulfill({ status: response.status, json: await response.json() });
  });
  return writes;
}

test("task actions stay independent of selection, row navigation and deletion", async ({
  page,
}, info) => {
  const writes = await prepare(page);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto("/#/calendar/tasks");
  const row = page
    .locator(".item-row")
    .filter({ has: page.getByRole("link", { name: /^Plan the weekend/ }) });
  await page.getByRole("button", { name: "Select", exact: true }).click();
  const select = row.getByRole("checkbox");
  await select.check();
  await expect(select).toBeChecked();
  await expect(page).toHaveURL(/#\/calendar\/tasks$/);
  const defer = row.getByRole("button", { name: /Defer one day/ });
  await defer.hover();
  await expect(page.getByRole("tooltip")).toContainText("Dec 18");
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("task-actions.png") });
  await page.keyboard.press("Escape");
  await expect(page.getByRole("tooltip")).toHaveCount(0);
  await row.getByRole("button", { name: /Delete task/ }).click();
  const dialog = page.getByRole("dialog", { name: "Delete task" });
  await expect(dialog).toContainText("Plan the weekend");
  await expect(dialog).toContainText("subtasks");
  await expect(dialog.getByRole("button", { name: "Cancel" })).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(dialog).toHaveCount(0);
  expect(writes).toHaveLength(0);
  await expect(select).toBeChecked();
  await defer.click();
  await expect(row).toContainText("Dec 18");
  await expect(page).toHaveURL(/#\/calendar\/tasks$/);
  expect(writes).toHaveLength(1);
  expect(writes[0].postDataJSON()).toMatchObject({
    dueDate: "2026-12-18",
    listId: "demo",
    clearDeadline: false,
  });
  // The title link covers the date and list line, outside the action icons.
  await row.locator(".meta").click();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/task\/view\/demo\/weekend$/);
  const details = page.getByRole("article");
  await expect(details.getByRole("link", { name: "Edit task" })).toBeVisible();
  await expect(details.getByRole("button", { name: "Defer one day" })).toBeEnabled();
  await details.getByRole("button", { name: "Delete task" }).click();
  await dialog.getByRole("button", { name: "Confirm deletion" }).click();
  await expect(details).toContainText("Task unavailable");
  expect(writes.map((r) => r.method())).toEqual(["PUT", "DELETE"]);
  expect(writes[1].headers()["if-match"]).not.toBe('"first"');
  expect(writes[1].url()).toContain("/tasks/weekend?listId=demo");
});

test("a recurring event moves and completes only one date, with confirmation on the list", async ({
  page,
}, info) => {
  const writes = await prepare(page);
  await page.setViewportSize({ width: 390, height: 844 });
  await page.emulateMedia({ colorScheme: "dark", reducedMotion: "reduce" });
  await page.goto("/#/calendar/day/" + today);
  const title = page.getByRole("link", { name: /^Weekly studio review/ });
  await title.click();
  const record = page.getByRole("article");
  await record.getByRole("button", { name: "Defer one day" }).click();
  await expect(record).toContainText("Dec 18");
  expect(writes[0].postDataJSON()).toMatchObject({ id: "brief", recurrence: "none" });
  await record.getByRole("button", { name: "Mark this occurrence done" }).click();
  await expect(record.getByRole("button", { name: "Reopen this occurrence" })).toBeEnabled();
  await page.goto("/#/calendar/day/2026-12-18");
  await page.getByRole("button", { name: /Delete this occurrence · Weekly studio review/ }).click();
  const dialog = page.getByRole("dialog", { name: "Delete this occurrence" });
  await expect(dialog).toContainText("All other dates");
  await expect(dialog).toContainText("Weekly studio review");
  await page.screenshot({ path: info.outputPath("event-delete-mobile.png") });
  await page.keyboard.press("Escape");
  await expect(dialog).toHaveCount(0);
  expect(writes).toHaveLength(2);
  await page.getByRole("button", { name: /Delete this occurrence · Weekly studio review/ }).click();
  await dialog.getByRole("button", { name: "Confirm deletion" }).click();
  await expect(title).toHaveCount(0);
  expect(writes.map((r) => new URL(r.url()).pathname)).toEqual([
    "/api/planning/calendar/brief",
    "/api/planning/calendar/brief/completion",
    "/api/planning/calendar/brief",
  ]);
  expect(writes[2].method()).toBe("DELETE");
  await page.goto("/#/calendar/day/2026-12-24");
  await expect(title).toBeVisible();
  await expect(page.getByRole("button", { name: /Mark this occurrence done/ })).toBeEnabled();
});

test("a repeating task is completed from its details on a narrow screen and opens again", async ({
  page,
}, info) => {
  const writes = await prepare(page);
  await page.setViewportSize({ width: 320, height: 740 });
  await page.goto("/#/calendar/tasks/next");
  const controls = page.getByRole("group", { name: "Actions · Read the last chapter" });
  await expect(controls).toHaveCount(1);
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("task-actions-mobile.png"), fullPage: true });
  await controls.getByRole("link", { name: /View details/ }).click();
  await expect(page.getByRole("article")).toContainText("Repeats every week");
  await controls.getByRole("button", { name: "Mark task done" }).press("Enter");
  await expect(controls.getByRole("button", { name: "Reopen task" })).toBeVisible();
  expect(writes).toHaveLength(1);
  expect(writes[0].url()).toContain("/chapter/completion");
  expect(writes[0].postDataJSON()).toMatchObject({ dueDate: "2026-12-18", completed: true });
  await page.goto("/#/calendar/tasks/future");
  // The new task sits on December 25, and its own coming dates follow as previews.
  await expect(controls).toHaveCount(1);
  await expect(controls.getByRole("button", { name: "Complete or reopen" })).toBeEnabled();
});

test("edit has its own responsive page and restores the list filter on cancel", async ({
  page,
}, info) => {
  const writes = await prepare(page);
  await page.setViewportSize({ width: 768, height: 1024 });
  await page.goto("/#/calendar/tasks");
  const filter = page.getByLabel("Find events and tasks");
  await filter.fill("drawing");
  const edit = page.getByRole("link", { name: "Edit task · Pick up drawing supplies" });
  await edit.press("Enter");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Edit task");
  await expect(page.getByRole("dialog")).toHaveCount(0);
  const form = page.getByRole("form", { name: "Task" });
  await expect(form.getByLabel("Title", { exact: true })).toHaveValue("Pick up drawing supplies");
  await expect(
    page
      .getByRole("navigation", { name: "Breadcrumb" })
      .getByRole("link", { name: "Task details" }),
  ).toBeVisible();
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("task-edit-tablet.png"), fullPage: true });
  for (const width of [320, 390, 768, 1440]) {
    await page.setViewportSize({ width, height: 900 });
    expect(
      await page.getByRole("main").evaluate((el) => el.scrollWidth - el.clientWidth),
    ).toBeLessThanOrEqual(1);
  }
  await form.getByRole("button", { name: "Cancel", exact: true }).click();
  await expect(edit).toBeFocused();
  await expect(filter).toHaveValue("drawing");
  expect(writes).toHaveLength(0);
});

test("a bookmarked editor can cancel after declining to discard a draft", async ({ page }) => {
  const writes = await prepare(page);
  await page.setViewportSize({ width: 1440, height: 900 });
  // Equivalent links may use different percent encoding for a record identifier.
  await page.goto("/#/calendar/task/view/demo/%77eekend/edit");
  const title = page.getByRole("form", { name: "Task" }).getByLabel("Title", { exact: true });
  await title.fill("Draft for the weekend");
  const prompts: string[] = [];
  page.on("dialog", async (dialog) => {
    prompts.push(dialog.message());
    await dialog.dismiss();
  });
  await page
    .getByRole("navigation", { name: "Main" })
    .getByRole("button", { name: "Calendar" })
    .click();
  await expect(title).toHaveValue("Draft for the weekend");
  await page.getByRole("link", { name: "Task details", exact: true }).click();
  await expect(title).toHaveValue("Draft for the weekend");
  expect(prompts).toHaveLength(2);
  await page.getByRole("button", { name: "Cancel", exact: true }).click();
  await expect(page).toHaveURL(/#\/calendar$/);
  expect(writes).toHaveLength(0);
});
