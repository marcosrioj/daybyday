import { expect, test, type Page, type Request, type Route } from "@playwright/test";
import { createItem } from "../src/domains/planning/items";
import { fixtures, lists } from "./fixtures";

const day = "2026-12-17";
const article = (page: Page) => page.getByRole("article");
const check = (page: Page, name: string) =>
  article(page).getByRole("checkbox", { name, exact: true });

test.use({ hasTouch: true, viewport: { width: 390, height: 844 } });

// A task on a server that accepts one revision only. A test can hold an answer or change the task meanwhile.
async function openTask(
  page: Page,
  description: string,
  before: (write: number) => Promise<void> | void = () => {},
) {
  const task = {
    ...createItem(lists[0], day, "Pack the van"),
    id: "van",
    etag: '"v1"',
    description,
  };
  const puts: string[] = [];
  const others: Request[] = [];
  let version = 1;
  const next = () => (task.etag = `"v${++version}"`);
  page.on("request", (request) => {
    if (!["GET", "PUT"].includes(request.method())) others.push(request);
  });
  await page.route("**/api/planning/tasks", (route) =>
    route.fulfill({ json: { lists, tasks: [task] } }),
  );
  await page.route("**/api/planning/tasks/van", async (route: Route) => {
    const body = route.request().postDataJSON();
    puts.push(body.description);
    await before(puts.length);
    if (body.etag !== task.etag)
      return route.fulfill({ status: 409, json: { errorCode: "revision_conflict" } });
    task.description = body.description;
    next();
    return route.fulfill({ json: task.id });
  });
  await page.goto("/#/calendar/task/view/demo/van");
  await expect(article(page).getByRole("checkbox").first()).toBeVisible();
  return { task, puts, others, next };
}

function hold() {
  let release!: () => void;
  const held = new Promise<void>((resolve) => (release = resolve));
  return { held, release };
}

for (const width of [320, 390]) {
  test(`quick taps around the boxes are all kept, in place, on a slow phone of ${width} px`, async ({
    context,
    page,
  }) => {
    await page.setViewportSize({ width, height: 844 });
    await fixtures(context);
    const source = "## Packing\n\n- [ ] Tent\n- [ ] Rope\n  - [ ] Hook\n\n\t- [ ] Peg\n- [x] Lamp";
    const { held, release } = hold();
    const { task, puts } = await openTask(page, source, () => held);
    const top = async (name: string) => (await check(page, name).boundingBox())!.y;
    await check(page, "Lamp").scrollIntoViewIfNeeded();
    const place = await top("Lamp");
    for (const [name, x, y] of [
      ["Tent", -8, 6],
      ["Rope", 14, -9],
      ["Hook", 10, 10],
      ["Peg", 0, 0],
      ["Lamp", -9, -9],
    ] as const) {
      const box = (await check(page, name).boundingBox())!;
      const checked = await check(page, name).isChecked();
      await page.touchscreen.tap(box.x + box.width / 2 + x, box.y + box.height / 2 + y);
      await expect(check(page, name)).toBeChecked({ checked: !checked });
      expect(await top("Lamp")).toBe(place);
    }
    // The server has not answered yet.
    await expect(article(page).getByText("Saving…")).toBeVisible();
    expect(puts).toHaveLength(1);
    release();
    await expect(article(page).getByRole("button", { name: "Undo text change" })).toBeVisible();
    expect(await top("Lamp")).toBe(place);
    const done = source.replaceAll("[ ]", "[x]").replace("[x] Lamp", "[ ] Lamp");
    expect(task.description).toBe(done);
    expect(puts).toEqual([source.replace("[ ]", "[x]"), done]);

    await article(page).getByRole("button", { name: "Undo text change" }).tap();
    await expect(check(page, "Lamp")).toBeChecked();
    await expect(check(page, "Peg")).toBeChecked();
    await expect.poll(() => task.description).toBe(done.replace("[ ] Lamp", "[x] Lamp"));
  });
}

test("a tap that waits is saved after the page is left, and never completes the task", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const { held, release } = hold();
  const { task, puts, others } = await openTask(page, "- [ ] Tent\n- [ ] Rope", () => held);
  await article(page)
    .getByRole("switch", { name: /Auto-complete/ })
    .check();
  await check(page, "Tent").tap();
  await check(page, "Rope").tap();
  await page.evaluate(() => (location.hash = "#/questions"));
  await expect(article(page)).toHaveCount(0);
  release();
  await expect.poll(() => task.description).toBe("- [x] Tent\n- [x] Rope");
  await page.evaluate(() => (location.hash = "#/calendar/task/view/demo/van"));
  await expect(check(page, "Rope")).toBeChecked();
  await expect(article(page).getByRole("button", { name: "Undo text change" })).toHaveCount(0);
  expect(puts).toHaveLength(2);
  expect(others).toHaveLength(0);
});

test("a check survives a change of another field and gives way to another text", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const { task, puts, next } = await openTask(page, "- [ ] Tent\n- [ ] Rope", (write) => {
    if (write === 1) task.title = "Pack the boat";
    if (write === 3) task.description = "- [ ] Tent\n- [ ] Rope\n- [ ] Lamp";
    if (write !== 2) next();
  });
  await check(page, "Tent").tap();
  await expect(article(page).getByRole("heading", { name: "Pack the boat" })).toBeVisible();
  await expect(check(page, "Tent")).toBeChecked();
  await expect.poll(() => task.description).toBe("- [x] Tent\n- [ ] Rope");
  await expect(article(page).getByRole("alert")).toHaveCount(0);
  expect(puts).toHaveLength(2);

  await expect(article(page).getByText("Saving…")).toHaveCount(0);
  await check(page, "Rope").tap();
  await expect(article(page).getByRole("alert")).toContainText("Concurrent change");
  await expect(check(page, "Lamp")).not.toBeChecked();
  await expect(check(page, "Tent")).not.toBeChecked();
  await expect(check(page, "Rope")).not.toBeChecked();
  expect(puts).toHaveLength(3);
});

test("a background refresh keeps the focus of an open editor and the checks available", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.clock.install();
  const { task } = await openTask(page, "- [ ] Tent\n- [ ] Rope");
  const { held, release } = hold();
  await article(page).getByRole("button", { name: "Edit list item 2" }).tap();
  const editor = article(page).getByRole("textbox", { name: "list item 2" });
  await editor.fill("Long rope");
  await page.route("**/api/planning/tasks", async (route) => {
    await held;
    return route.fallback();
  });
  const refresh = page.waitForRequest("**/api/planning/tasks");
  await page.clock.fastForward(61_000);
  await refresh;
  await expect(editor).toBeFocused();
  await expect(editor).toBeEditable();
  await expect(check(page, "Tent")).toBeEnabled();
  release();
  await expect(editor).toHaveValue("Long rope");
  await article(page).getByRole("button", { name: "Save changes" }).tap();
  await expect.poll(() => task.description).toBe("- [ ] Tent\n- [ ] Long rope");
});

test("a table column and a whole text are checked in one write", async ({ context, page }) => {
  await fixtures(context);
  const source =
    "- [ ] Van\n\n| Item | Packed |\n| --- | --- |\n| Tent | [ ] |\n| Rope | [x] |\n| Lamp | [ ] |";
  const { task, puts } = await openTask(page, source);
  const record = article(page);
  await record.getByRole("textbox", { name: "Filter rows" }).fill("tent");
  await check(page, "Check all in Packed").tap();
  await expect.poll(() => task.description).toBe(source.replace("Tent | [ ]", "Tent | [x]"));
  await record.getByRole("textbox", { name: "Filter rows" }).fill("");
  await expect(check(page, "Check all in Packed")).toBeChecked({ indeterminate: true });
  await check(page, "Check all in Packed").tap();
  const packed = source.replaceAll("| [ ] |", "| [x] |");
  await expect.poll(() => task.description).toBe(packed);
  await expect(record).toContainText("3 of 4 done");
  await record.getByRole("button", { name: "Check all" }).tap();
  await expect(record.getByRole("button", { name: "Complete this task" })).toBeVisible();
  expect(task.description).toBe(source.replaceAll("[ ]", "[x]"));
  await record.getByRole("button", { name: "Undo text change" }).tap();
  await expect.poll(() => task.description).toBe(packed);
  expect(puts).toHaveLength(4);
});

test("quick taps on the steps of a task are sent one after another", async ({ context, page }) => {
  await fixtures(context);
  await openTask(page, "- [ ] Van");
  const names = ["Tent", "Rope", "Lamp"];
  const items = names.map((text, position) => ({
    id: text,
    taskId: "van",
    key: null,
    text,
    checked: false,
    checkedUtc: null,
    position,
  }));
  const writes: string[] = [];
  const { held, release } = hold();
  let open = 0;
  await page.route("**/api/planning/tasks/van/items**", async (route) => {
    const request = route.request();
    if (request.method() === "GET")
      return route.fulfill({
        json: { taskId: "van", etag: '"v1"', itemsTotal: 3, itemsChecked: 0, items },
      });
    expect(++open).toBe(1);
    const id = new URL(request.url()).pathname.split("/").pop()!;
    const { checked } = request.postDataJSON();
    writes.push(id + " " + checked);
    await held;
    items.find((item) => item.id === id)!.checked = checked;
    open--;
    return route.fulfill({ json: true });
  });
  await page.reload();
  const record = article(page);
  await expect(record.getByRole("heading", { name: "Checklist · 0 of 3" })).toBeVisible();
  for (const name of names) {
    // The whole row is the target.
    const row = (await record.locator("li", { hasText: name }).locator("label").boundingBox())!;
    expect(row.height).toBeGreaterThanOrEqual(44);
    await page.touchscreen.tap(row.x + row.width - 4, row.y + 4);
    await expect(check(page, name)).toBeChecked();
  }
  await check(page, "Tent").tap();
  await expect(record.getByRole("heading", { name: "Checklist · 2 of 3" })).toBeVisible();
  expect(writes).toHaveLength(1);
  release();
  await expect.poll(() => writes).toEqual(["Tent true", "Rope true", "Lamp true", "Tent false"]);
  await expect(record.getByRole("button", { name: "Remove item · Tent" })).toBeEnabled();
  await expect(record.getByRole("heading", { name: "Checklist · 2 of 3" })).toBeVisible();
  await expect(check(page, "Tent")).not.toBeChecked();
});
