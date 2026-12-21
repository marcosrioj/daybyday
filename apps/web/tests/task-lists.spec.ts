import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

test.beforeEach(async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T16:00:00Z"));
});

type Task = Record<string, unknown>;

test("lists can be added, renamed and deleted, and a list with tasks asks where they go", async ({
  page,
}) => {
  let lists = [
    { id: "demo", title: "Workshop" },
    { id: "books", title: "Reading" },
  ];
  const task = (id: string, title: string, listId: string): Task => ({
    id,
    etag: '"1"',
    listId,
    title,
    description: "",
    dueDate: "2026-12-17",
    completed: false,
    readOnly: false,
    links: [],
  });
  let tasks = [task("a", "Order pencils", "demo"), task("b", "Book the room", "demo")];
  const writes: string[] = [];
  await page.route("**/api/planning/google-tasks", (route) =>
    route.request().method() === "GET"
      ? route.fulfill({ json: { connected: true, lists, tasks } })
      : route.fallback(),
  );
  await page.route("**/api/planning/task-lists**", async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const id = decodeURIComponent(url.pathname.split("/").at(-1)!);
    writes.push(request.method() + " " + url.pathname + url.search);
    if (request.method() === "POST") {
      const created = { id: "new-" + lists.length, title: request.postDataJSON().title };
      lists = [...lists, created];
      return route.fulfill({ json: created.id });
    }
    if (request.method() === "PUT") {
      lists = lists.map((list) =>
        list.id === id ? { ...list, title: request.postDataJSON().title } : list,
      );
      return route.fulfill({ json: id });
    }
    const move = url.searchParams.get("moveTo");
    const count = tasks.filter((item) => item.listId === id).length;
    if (count && !move && url.searchParams.get("deleteTasks") !== "true")
      return route.fulfill({
        status: 409,
        json: { errorCode: "task_list_not_empty", details: { taskCount: count } },
      });
    tasks = move
      ? tasks.map((item) => (item.listId === id ? { ...item, listId: move } : item))
      : tasks.filter((item) => item.listId !== id);
    lists = lists.filter((list) => list.id !== id);
    return route.fulfill({ json: true });
  });

  await page.goto("/#/calendar/tasks");
  await page.getByRole("button", { name: "Manage lists" }).click();
  const dialog = page.getByRole("dialog", { name: "Task lists" });
  await expect(dialog.getByRole("form", { name: "List Workshop" })).toContainText(
    "2 tasks in this list.",
  );
  await expect(dialog.getByRole("form", { name: "List Reading" })).toContainText(
    "0 tasks in this list.",
  );

  await dialog.getByRole("textbox", { name: "New list" }).fill("  Errands ");
  await dialog.getByRole("button", { name: "Add list" }).click();
  await expect(dialog.getByRole("form", { name: "List Errands" })).toBeVisible();
  expect(writes.at(-1)).toBe("POST /api/planning/task-lists");

  const reading = dialog.getByRole("form", { name: "List Reading" });
  await expect(reading.getByRole("button", { name: "Rename" })).toBeDisabled();
  await reading.getByRole("textbox", { name: "List name" }).fill("Books");
  await reading.getByRole("button", { name: "Rename" }).click();
  await expect(dialog.getByRole("form", { name: "List Books" })).toBeVisible();
  expect(writes.at(-1)).toBe("PUT /api/planning/task-lists/books");

  // An empty list is deleted after one confirmation and needs no destination.
  await dialog
    .getByRole("form", { name: "List Books" })
    .getByRole("button", { name: "Delete" })
    .click();
  const confirm = dialog.getByRole("group", { name: "Delete Books" });
  await expect(confirm).toContainText("This list is empty.");
  await confirm.getByRole("button", { name: "Delete list" }).click();
  await expect(dialog.getByRole("form", { name: "List Books" })).toHaveCount(0);
  expect(writes.at(-1)).toBe("DELETE /api/planning/task-lists/books");

  // A list with tasks offers to move them to another list.
  await dialog
    .getByRole("form", { name: "List Workshop" })
    .getByRole("button", { name: "Delete" })
    .click();
  const full = dialog.getByRole("group", { name: "Delete Workshop" });
  await expect(full).toContainText("2 tasks in Workshop");
  await expect(full.getByLabel("Move to")).toHaveValue("new-2");
  await page.screenshot({ path: test.info().outputPath("lists.png") });
  await full.getByRole("button", { name: "Delete list" }).click();
  await expect(dialog.getByRole("form", { name: "List Workshop" })).toHaveCount(0);
  expect(writes.at(-1)).toBe("DELETE /api/planning/task-lists/demo?moveTo=new-2");
  await expect(dialog.getByRole("form", { name: "List Errands" })).toContainText(
    "2 tasks in this list.",
  );

  // The last list can only be deleted together with its tasks.
  await dialog
    .getByRole("form", { name: "List Errands" })
    .getByRole("button", { name: "Delete" })
    .click();
  const last = dialog.getByRole("group", { name: "Delete Errands" });
  await expect(last.getByLabel("Move to")).toHaveCount(0);
  await last.getByRole("button", { name: "Delete list" }).click();
  await expect(dialog.getByRole("status")).toContainText("There are no lists yet.");
  expect(writes.at(-1)).toBe("DELETE /api/planning/task-lists/new-2?deleteTasks=true");
});

test("a refused deletion keeps the list and shows the reason", async ({ page }) => {
  await page.route("**/api/planning/google-tasks", (route) =>
    route.request().method() === "GET"
      ? route.fulfill({
          json: {
            connected: true,
            lists: [{ id: "demo", title: "Workshop" }],
            tasks: [],
          },
        })
      : route.fallback(),
  );
  await page.route("**/api/planning/task-lists**", (route) =>
    route.fulfill({
      status: 409,
      json: { errorCode: "task_list_not_empty", details: { taskCount: 3 } },
    }),
  );
  await page.goto("/#/calendar/tasks");
  await page.getByRole("button", { name: "Manage lists" }).click();
  const dialog = page.getByRole("dialog", { name: "Task lists" });
  await dialog
    .getByRole("form", { name: "List Workshop" })
    .getByRole("button", { name: "Delete" })
    .click();
  await dialog.getByRole("button", { name: "Delete list" }).click();
  await expect(dialog.getByRole("alert")).toContainText("This list still holds tasks.");
  await expect(dialog.getByRole("form", { name: "List Workshop" })).toBeVisible();
});
