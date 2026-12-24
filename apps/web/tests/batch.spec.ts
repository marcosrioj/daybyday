import { expect, test, type Page } from "@playwright/test";
import { demoServer } from "./demo-server";

const today = "2026-12-17";
const exact = (page: Page, name: string) => page.getByRole("button", { name, exact: true });
const pick = (page: Page, ...titles: string[]) =>
  titles.reduce(
    (before, title) =>
      before.then(() => page.getByLabel("Select task · " + title, { exact: true }).check()),
    Promise.resolve(),
  );

test.beforeEach(({ page }) => page.clock.install({ time: new Date(today + "T19:00:00Z") }));

test("several tasks take a priority or a list at once, and one undo puts them back", async ({
  page,
}) => {
  const server = await demoServer(page, today);
  const state = async () =>
    (await server.tasks()).map(({ id, listId, priority }) => [id, listId, priority]);
  const before = await state();
  // The menu opens this week without a date in the address, and the review keeps the selection there too.
  await page.goto("/#/calendar");
  await exact(page, "Select").click();
  await pick(page, "Plan the weekend", "Pick up drawing supplies");
  await exact(page, "Set priority").click();
  await expect(page).toHaveURL(/#\/calendar\/bulk\/tasks\/priority$/);
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByRole("button", { name: "Set priority (0)" })).toBeDisabled();
  await dialog.getByRole("button", { name: "High", exact: true }).click();
  await expect(dialog).toContainText("2 of 2 selected tasks will change.");
  await dialog.getByRole("button", { name: "Set priority (2)" }).click();
  await expect(page.getByText("2 tasks updated")).toBeVisible();
  await expect(page.getByText(/^0 of \d selected$/).last()).toBeVisible();
  // One request carries only the field that changes.
  expect(server.writes).toEqual([
    {
      method: "PATCH",
      path: "/api/planning/tasks/batch",
      body: ["supplies", "weekend"].map((id) => ({
        id,
        task: { priority: 3, etag: expect.any(String) },
      })),
    },
  ]);
  await exact(page, "Undo · 2 tasks updated").click();
  await expect(page.getByText("Undone", { exact: true })).toBeVisible();
  expect(new Set(await state())).toEqual(new Set(before));

  // A subtask follows its task to the other list and back.
  await pick(page, "Plan the weekend", "Map the waterfront walk");
  await exact(page, "Move to list").click();
  await dialog.getByRole("combobox", { name: "List" }).click();
  await dialog.getByRole("option", { name: "Reading" }).click();
  await expect(dialog).toContainText("1 of 2 selected tasks will change.");
  await expect(dialog).toContainText("A subtask moves with its task and never alone.");
  await dialog.getByRole("button", { name: "Move (1)" }).click();
  await expect(page.getByText("1 task moved")).toBeVisible();
  const listOf = async (id: string) =>
    (await server.tasks()).find((task) => task.id === id)?.listId;
  expect([await listOf("weekend"), await listOf("route")]).toEqual(["reading", "reading"]);
  await exact(page, "Undo · 1 task moved").click();
  await expect(page.getByText("1 task moved")).toHaveCount(0);
  expect(new Set(await state())).toEqual(new Set(before));
});

test("a moved task still opens from the links made before, and a new one stays new", async ({
  page,
}) => {
  const server = await demoServer(page, today);
  await page.goto("/#/calendar/tasks");
  const add = page.getByLabel("New task", { exact: true });
  await add.fill("Buy varnish");
  await add.press("Enter");
  const row = page.locator(".item-row").filter({ hasText: "Buy varnish" });
  await expect(row.getByText("New", { exact: true })).toBeVisible();
  const { id } = (await server.tasks()).find((task) => task.title === "Buy varnish")!;
  await exact(page, "Select").click();
  await pick(page, "Buy varnish");
  await exact(page, "Move to list").click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("combobox", { name: "List" }).click();
  await dialog.getByRole("option", { name: "Reading" }).click();
  await dialog.getByRole("button", { name: "Move (1)" }).click();
  await expect(row).toContainText("Reading");
  await expect(row.getByText("New", { exact: true })).toBeVisible();

  // Its creation was recorded in the first list. The entry keeps that address, and the task opens all the same.
  await page.goto("/#/activity");
  await page
    .getByRole("list", { name: "Interaction log" })
    .getByText("Create task")
    .first()
    .click();
  await page.getByRole("dialog").getByRole("link", { name: "View task" }).click();
  await expect(page).toHaveURL(new RegExp("/task/view/demo/" + id + "$"));
  await expect(page.getByRole("article")).toContainText("Buy varnish");
  await expect(page.getByRole("article").locator("dl")).toContainText("ListReading");
});

test("removing dates leaves a repeating task on its date", async ({ page }) => {
  const server = await demoServer(page, today);
  await page.goto("/#/calendar/tasks");
  await exact(page, "Select").click();
  await pick(page, "Plan the weekend", "Read the last chapter");
  await exact(page, "Reschedule").click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("button", { name: "Remove date" }).click();
  await expect(dialog).toContainText("1 of 2 selected tasks will change.");
  await expect(dialog).toContainText("A repeating task keeps its date");
  await dialog.getByRole("button", { name: "Reschedule (1)" }).click();
  await expect(page.getByText("1 task rescheduled")).toBeVisible();
  const dates = Object.fromEntries((await server.tasks()).map((task) => [task.id, task.dueDate]));
  expect([dates.weekend, dates.chapter]).toEqual([null, "2026-12-18"]);
});

test("deleting tasks names what goes, waits for a confirmation and can be undone later", async ({
  page,
}) => {
  const server = await demoServer(page, today);
  const titles = async () => (await server.tasks()).map((task) => task.title).sort();
  const before = await titles();
  await page.goto("/#/calendar/tasks");
  await exact(page, "Select").click();
  await pick(page, "Plan the weekend", "Look up museum hours");
  const remove = exact(page, "Delete tasks");
  await remove.click();
  const dialog = page.getByRole("dialog", { name: "Delete tasks" });
  await expect(dialog.getByRole("alert")).toHaveText("Delete these 2 tasks and 1 more subtask?");
  await expect(dialog.getByRole("listitem")).toHaveText([
    "Plan the weekend · Demo · 2026-12-17",
    "Look up museum hours · Demo",
  ]);
  // Enter must never confirm by accident, and leaving the review changes nothing.
  await expect(dialog.getByRole("button", { name: "Cancel" })).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(dialog).toHaveCount(0);
  await expect(remove).toBeFocused();
  await remove.press("Enter");
  await page.goBack();
  await expect(dialog).toHaveCount(0);
  expect(server.writes).toEqual([]);

  await remove.click();
  await dialog.getByRole("button", { name: "Delete (2)" }).click();
  await expect(page.getByText("Plan the weekend")).toHaveCount(0);
  await expect(page.getByText("Map the waterfront walk")).toHaveCount(0);
  const left = ["Plan the weekend", "Map the waterfront walk", "Look up museum hours"];
  expect(await titles()).toEqual(before.filter((title) => !left.includes(title)));

  // The undo waits on every page until it is used or closed.
  await exact(page, "Knowledge").click();
  await page.clock.fastForward(120_000);
  await exact(page, "Undo · 2 tasks deleted").click();
  await expect(page.getByText("2 tasks deleted")).toHaveCount(0);
  expect(await titles()).toEqual(before);
  await exact(page, "Calendar").click();
  await expect(page.getByText("Plan the weekend")).toBeVisible();
});

test("a task that changed meanwhile stays as it is and is named with the reason", async ({
  page,
}) => {
  const server = await demoServer(page, today);
  await page.goto("/#/calendar/tasks");
  await exact(page, "Select").click();
  await pick(page, "Plan the weekend", "Pick up drawing supplies", "Look up museum hours");
  await exact(page, "Complete").click();
  const dialog = page.getByRole("dialog");
  await server.rename("supplies", "Pick up brushes");
  await dialog.getByRole("button", { name: "Complete (3)" }).click();
  await expect(dialog).toContainText("2 saved · 1 not saved");
  await expect(dialog.getByRole("listitem")).toHaveText(
    /^Pick up drawing supplies · Demo · 2026-12-16Changed since you selected it\.$/,
  );
  await dialog.getByRole("button", { name: "Back to list" }).click();
  await expect(page.getByText("0 of 3 selected")).toBeVisible();
  const done = async () =>
    (await server.tasks()).filter((task) => task.completed).map((task) => task.id);
  expect((await done()).sort()).toEqual(["museum", "tickets", "weekend"]);

  // One of them changed since, so the undo leaves both as they are and says so.
  await server.rename("museum", "Check museum hours");
  await exact(page, "Undo · 2 tasks completed").click();
  await expect(page.getByText(/Nothing was undone/)).toBeVisible();
  expect((await done()).sort()).toEqual(["museum", "tickets", "weekend"]);
  await expect(page.getByText("2 tasks completed")).toBeVisible();
  await page.locator(".undo").getByRole("button", { name: "Close" }).click();
  await expect(page.getByText("2 tasks completed")).toHaveCount(0);
});

test("the undo of one task does not take the place of the undo of several", async ({ page }) => {
  await demoServer(page, today);
  await page.goto("/#/calendar/tasks");
  await exact(page, "Select").click();
  await pick(page, "Plan the weekend", "Look up museum hours");
  await exact(page, "Delete tasks").click();
  await page.getByRole("dialog").getByRole("button", { name: "Delete (2)" }).click();
  await exact(page, "Complete or reopen · Pick up drawing supplies").click();
  await expect(page.locator(".undo")).toHaveText([/^2 tasks deleted/, /^Saved/]);
  await exact(page, "Undo").click();
  await expect(page.locator(".undo")).toHaveText([/^2 tasks deleted/]);
  await exact(page, "Complete or reopen · Pick up drawing supplies").click();
  await expect(page.locator(".undo")).toHaveCount(2);
  await page.clock.fastForward(10_001);
  await expect(page.locator(".undo")).toHaveText([/^2 tasks deleted/]);
});

test("the undo of one task takes back everything that its change did", async ({ page }) => {
  const server = await demoServer(page, today);
  const chapters = async () =>
    (await server.tasks())
      .filter((task) => task.title === "Read the last chapter")
      .map(({ dueDate, completed }) => [dueDate, completed]);
  const undone = page.getByText("Undone", { exact: true });
  await page.goto("/#/calendar/tasks");
  // Completing a repeating task opens it again on its next date.
  await exact(page, "Complete or reopen · Read the last chapter").click();
  await expect(page.locator(".undo")).toHaveText(/^Saved/);
  expect(await chapters()).toEqual([
    ["2026-12-18", true],
    ["2026-12-25", false],
  ]);
  await exact(page, "Undo").click();
  await expect.poll(chapters).toEqual([["2026-12-18", false]]);
  await expect(undone).toBeVisible();
  await expect(page.locator(".undo")).toHaveCount(0);

  // A notice stays while the pointer is on it, and it appeared where the button was.
  await page.mouse.move(0, 0);
  await page.clock.fastForward(10_000);
  await expect(undone).toHaveCount(0);
  await exact(page, "Defer one day · Read the last chapter").click();
  await expect(page.locator(".undo")).toHaveText(/^Saved/);
  expect(await chapters()).toEqual([["2026-12-19", false]]);
  await exact(page, "Undo").click();
  await expect.poll(chapters).toEqual([["2026-12-18", false]]);

  // The task changed since, so the undo leaves it as it is and says so.
  await exact(page, "Complete or reopen · Pick up drawing supplies").click();
  await server.rename("supplies", "Pick up brushes");
  await exact(page, "Undo").click();
  await expect(page.getByText(/Nothing was undone/)).toBeVisible();
  expect((await server.tasks()).find((task) => task.id === "supplies")).toMatchObject({
    title: "Pick up brushes",
    completed: true,
  });
});

test("deleting events keeps read-only ones and other dates, and an undo brings all back", async ({
  page,
}) => {
  const server = await demoServer(page, today);
  const names = async () => (await server.events(today, "2027-01-10")).map((event) => event.id);
  const before = await names();
  await page.goto("/#/calendar");
  await exact(page, "Select").click();
  await page.getByLabel("Select matching events").check();
  await exact(page, "Delete events").click();
  await expect(page).toHaveURL(/#\/calendar\/bulk\/events\/delete$/);
  const dialog = page.getByRole("dialog", { name: "Delete events" });
  await expect(dialog.getByRole("alert")).toHaveText("Delete these 3 events?");
  await expect(dialog.getByRole("listitem")).toHaveText([
    /Weekly studio review$/,
    /Waterfront walk$/,
    /^2026-12-18 · All day · Art supply delivery$/,
  ]);
  await expect(dialog).toContainText("1 read-only event stays.");
  await expect(dialog).toContainText("Other dates of a repeating event stay.");
  await expect(dialog).toContainText("DayByDay does not email guests");
  await dialog.getByRole("button", { name: "Delete (3)" }).click();
  await expect(page.getByText("3 events deleted")).toBeVisible();
  await expect(page.getByText("Waterfront walk", { exact: true })).toHaveCount(0);
  await expect(page.getByText("Book club")).toBeVisible();
  expect(server.writes.map(({ method, path }) => [method, path])).toEqual([
    ["POST", "/api/planning/calendar/batch/delete"],
  ]);
  const gone = ["brief", "walk", "delivery"];
  expect(await names()).toEqual(before.filter((id) => !gone.includes(id)));
  await exact(page, "Undo · 3 events deleted").click();
  await expect(page.getByText("Waterfront walk", { exact: true })).toBeVisible();
  expect((await names()).sort()).toEqual([...before].sort());
});

test("bulk actions fit the smallest phone and work from the keyboard", async ({ page }, info) => {
  await page.setViewportSize({ width: 320, height: 640 });
  const server = await demoServer(page, today);
  await page.goto("/#/calendar/tasks");
  await exact(page, "Select").press("Enter");
  await page.getByLabel("Select matching tasks").press("Space");
  const width = () => page.evaluate(() => document.documentElement.scrollWidth);
  expect(await width()).toBeLessThanOrEqual(320);
  const actions = page.locator(".selection-actions button");
  await expect(actions).toHaveCount(6);
  for (const box of await actions.evaluateAll((nodes) =>
    nodes.map((node) => node.getBoundingClientRect().toJSON()),
  ))
    expect([box.width >= 40, box.height >= 40, box.right <= 320]).toEqual([true, true, true]);
  await page.screenshot({ path: info.outputPath("selection.png") });
  await exact(page, "Delete tasks").press("Enter");
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByRole("button", { name: "Delete (5)" })).toBeInViewport();
  await page.screenshot({ path: info.outputPath("delete.png") });
  await page.keyboard.press("Tab");
  await expect(dialog.getByRole("button", { name: "Delete (5)" })).toBeFocused();
  await page.keyboard.press("Enter");
  const undo = exact(page, "Undo · 5 tasks deleted");
  await expect(undo).toBeInViewport();
  expect(await width()).toBeLessThanOrEqual(320);
  await undo.press("Enter");
  await expect(page.getByText("5 tasks deleted")).toHaveCount(0);
  expect(server.writes).toHaveLength(2);
  expect(await server.tasks()).toHaveLength(7);
});
