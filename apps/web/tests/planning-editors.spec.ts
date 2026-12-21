import { test, expect } from "@playwright/test";
import { fixtures } from "./fixtures";

test.beforeEach(async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T16:00:00Z"));
});

test("a weekly series keeps advanced fields and protects series-wide visibility", async ({
  page,
}) => {
  await page.setViewportSize({ width: 375, height: 760 });
  let events: unknown[] = [];
  await page.route("**/api/planning/calendar**", async (route) => {
    if (route.request().method() === "GET") {
      const path = new URL(route.request().url()).pathname;
      if (path.startsWith("/api/planning/calendar/")) return route.fulfill({ json: events[0] });
      return route.fulfill({ json: { connected: true, events } });
    }
    const draft = route.request().postDataJSON();
    events = [
      {
        ...draft,
        etag: '"first"',
        recurring: true,
        readOnly: false,
        seriesId: "studio",
        webLink: "https://calendar.google.com/calendar/event",
      },
    ];
    return route.fulfill({ json: draft.id });
  });
  await page.goto("/");
  await page.getByRole("button", { name: "New event", exact: true }).click();
  const editor = page.getByRole("dialog");
  const progress = editor.getByRole("progressbar", { name: "Required fields" });
  await expect(progress).toHaveAttribute("value", "1");
  await editor.getByLabel("Title").fill("Studio class");
  await expect(progress).toHaveCount(0);
  await editor.getByRole("combobox", { name: "Repeat", exact: true }).selectOption("weekly");
  await expect(editor.getByRole("button", { name: "Thursday" })).toBeDisabled();
  await editor.getByRole("button", { name: "Tuesday" }).click();
  await editor.getByLabel("Interval (weeks)").fill("2");
  await editor.getByLabel("Series ends").selectOption("count");
  await page.screenshot({ path: test.info().outputPath("weekly.png") });
  await editor.getByRole("spinbutton", { name: "Number of events" }).fill("5");
  await editor.getByRole("button", { name: "Detailed" }).click();
  await editor.getByLabel("Location").fill("Studio 3");
  const zone = editor.getByRole("combobox", { name: "Time zone" });
  await zone.fill("new york");
  const choices = editor.getByRole("listbox", { name: "Time zone options" });
  await expect(choices).toBeVisible();
  expect(
    await choices.evaluate((element) => {
      const bounds = element.getBoundingClientRect();
      return bounds.left >= 0 && bounds.right <= window.innerWidth;
    }),
  ).toBe(true);
  await zone.press("Enter");
  await expect(zone).toHaveValue("America/New_York");
  await editor.getByLabel("Show as").selectOption("transparent");
  await editor.getByLabel("Visibility").selectOption("private");
  await editor.getByLabel("Reminders").selectOption("custom");
  await editor.getByLabel("Minutes before").fill("40321");
  await expect(progress).toBeVisible();
  await editor.getByRole("button", { name: "Simple" }).click();
  await expect(editor.getByLabel("Minutes before")).toBeVisible();
  await editor.getByLabel("Minutes before").fill("20");
  await expect(progress).toHaveCount(0);
  expect(await editor.evaluate((dialog) => dialog.scrollWidth <= dialog.clientWidth)).toBe(true);
  await editor.getByRole("button", { name: "Simple" }).click();
  const write = page.waitForRequest(
    (request) => request.method() === "POST" && request.url().endsWith("/api/planning/calendar"),
  );
  await editor.getByRole("button", { name: "Save to Google Calendar" }).click();
  expect((await write).postDataJSON()).toMatchObject({
    title: "Studio class",
    recurrence: "weekly",
    recurrenceDays: ["TU", "TH"],
    recurrenceCount: 5,
    recurrenceInterval: 2,
    location: "Studio 3",
    zone: "America/New_York",
    transparency: "transparent",
    visibility: "private",
    reminderMode: "custom",
    reminders: [{ method: "popup", minutes: 20 }],
  });
  await page
    .getByRole("region", { name: "This week" })
    .getByRole("link", { name: /Studio class/ })
    .first()
    .click();
  await page.getByRole("link", { name: "Edit event", exact: true }).click();
  const form = page.getByRole("form", { name: "Google Calendar event" });
  await expect(form.getByText(/only this occurrence/)).toBeVisible();
  await form.getByRole("button", { name: "Detailed" }).click();
  await expect(form.getByLabel("Visibility")).toBeDisabled();
  await expect(form.getByRole("combobox", { name: "Repeat" })).toHaveCount(0);
  await form.getByLabel("Title").fill("Studio class draft");
  await form.getByRole("button", { name: "Delete", exact: true }).click();
  const confirm = page.getByRole("dialog", { name: "Delete this occurrence" });
  await expect(confirm.getByText("Studio class", { exact: true })).toBeVisible();
  await expect(confirm.getByRole("alert")).toContainText("only this occurrence");
  await expect(confirm.getByRole("button", { name: "Cancel" })).toBeFocused();
  await expect(page).toHaveURL(/\/delete$/);
  await page.goBack();
  await expect(form.getByRole("button", { name: "Delete", exact: true })).toBeVisible();
  await expect(form.getByLabel("Title")).toHaveValue("Studio class draft");
});

test("subtasks use an eligible parent in the same list and a separate deadline", async ({
  page,
}) => {
  await page.goto("/");
  await page.getByLabel("New task", { exact: true }).fill("Plan a workshop");
  await page.getByLabel("New task", { exact: true }).press("Enter");
  await expect(page.getByText("Plan a workshop", { exact: true }).first()).toBeVisible();
  await page.getByRole("button", { name: "New task", exact: true }).click();
  const editor = page.getByRole("dialog");
  await editor.getByLabel("Title").fill("Order pencils");
  await editor.getByRole("button", { name: "Detailed" }).click();
  const parent = editor.getByRole("combobox", { name: "Parent task" });
  const list = editor.getByRole("combobox", { name: "List", exact: true });
  await parent.fill("workshop");
  await parent.press("ArrowDown");
  await expect(parent).toHaveAttribute("aria-activedescendant", /-0$/);
  await parent.press("Enter");
  await expect(parent).toHaveValue("Plan a workshop");
  await list.fill("read");
  await editor.getByRole("option", { name: "Reading" }).click();
  await expect(parent).toHaveValue("");
  await parent.fill("workshop");
  await expect(editor.getByRole("status")).toHaveText("No matches found.");
  await parent.press("Escape");
  await expect(editor).toBeVisible();
  await expect(parent).toBeFocused();
  await expect(parent).toHaveAttribute("aria-expanded", "false");
  await expect(editor.getByLabel("Title")).toHaveValue("Order pencils");
  await list.fill("work");
  await list.press("Enter");
  await parent.fill("workshop");
  await editor.getByRole("option", { name: /Plan a workshop/ }).click();
  await editor.getByLabel("Deadline", { exact: true }).fill("2026-12-21");
  await page.screenshot({ path: test.info().outputPath("subtask.png") });
  await editor.getByRole("button", { name: "Simple" }).click();
  const write = page.waitForRequest(
    (request) =>
      request.method() === "POST" && request.url().endsWith("/api/planning/google-tasks"),
  );
  await editor.getByRole("button", { name: "Save", exact: true }).click();
  expect((await write).postDataJSON()).toMatchObject({
    parentId: "task-0",
    dueDate: "2026-12-17",
    deadline: "2026-12-21",
  });
  await page
    .getByRole("region", { name: "This week" })
    .getByRole("link", { name: /Order pencils/ })
    .first()
    .click();
  await page.getByRole("link", { name: "Edit task", exact: true }).click();
  const form = page.getByRole("form", { name: "Google task" });
  await form.getByRole("button", { name: "Detailed" }).click();
  await form.getByLabel("Deadline", { exact: true }).fill("");
  const change = page.waitForRequest(
    (request) =>
      request.method() === "PUT" && request.url().includes("/api/planning/google-tasks/"),
  );
  await form.getByRole("button", { name: "Save", exact: true }).click();
  const body = (await change).postDataJSON();
  expect(body).toMatchObject({ clearDeadline: true });
  expect(body).not.toHaveProperty("parentId");
  expect(body).not.toHaveProperty("deadline");
});

test("direct routes show assigned tasks and locked events without write controls", async ({
  page,
}) => {
  await page.emulateMedia({ colorScheme: "dark", reducedMotion: "reduce" });
  await page.setViewportSize({ width: 720, height: 450 });
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({
      json: {
        connected: true,
        lists: [{ id: "demo", title: "Workshop" }],
        tasks: [
          {
            id: "assigned",
            etag: '"v1"',
            title: "Space assignment",
            description: "",
            completed: false,
            listId: "demo",
            readOnly: true,
            dueDate: "2026-12-17",
            webLink: "https://tasks.google.com/task/assigned",
          },
        ],
      },
    }),
  );
  const locked = {
    id: "locked",
    title: "Training",
    description: "",
    etag: '"v2"',
    recurring: true,
    readOnly: true,
    dueDate: "2026-12-17",
    endDate: "2026-12-18",
    startUtc: null,
    endUtc: null,
    location: "Studio 3",
  };
  await page.route("**/api/planning/calendar?*", (route) =>
    route.fulfill({ json: { connected: true, events: [locked] } }),
  );
  await page.route("**/api/planning/calendar/locked", (route) => route.fulfill({ json: locked }));
  const record = page.getByRole("article");
  const noEditor = async () => {
    await expect(record).toContainText("Read-only");
    await expect(page.getByRole("form")).toHaveCount(0);
    await expect(record.getByRole("link", { name: /Edit/ })).toHaveCount(0);
    await expect(
      record.getByRole("button", { name: /Save|Delete|Block time|Mark|Defer/ }),
    ).toHaveCount(0);
  };
  await page.goto("/#/calendar/task/edit/demo/assigned");
  await expect(record.getByRole("heading", { name: "Space assignment" })).toBeVisible();
  await expect(record.getByRole("link", { name: "Open Google Tasks" })).toBeVisible();
  await expect(record.getByText("Deadline", { exact: true })).toBeVisible();
  await noEditor();
  await page.goto("/#/calendar/edit/2026-12-17/locked");
  await expect(record.getByRole("heading", { name: "Training" })).toBeVisible();
  await expect(record.getByText("Studio 3")).toBeVisible();
  await noEditor();
});
