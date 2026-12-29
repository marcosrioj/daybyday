import { expect, test, type Page } from "@playwright/test";
import { demoCalendar } from "../dev/calendar";
import { newEvent } from "../src/domains/planning/calendar";
import { createItem } from "../src/domains/planning/items";
import { demoServer } from "./demo-server";
import { fixtures, lists, pageOf } from "./fixtures";

const today = "2026-12-17";
const trail = (page: Page) => page.getByRole("navigation", { name: "Breadcrumb" });
const activity = (page: Page) => page.getByRole("region", { name: "Activity", exact: true });

async function calendarFixture(page: Page) {
  const calendar = demoCalendar(today);
  await page.route("**/api/planning/calendar**", async (route) => {
    const request = route.request();
    const response = await calendar(new Request(request.url(), { method: request.method() }));
    return route.fulfill({ status: response.status, json: await response.json() });
  });
}

async function checkWidth(page: Page) {
  await page.evaluate(() => document.fonts.ready);
  for (const area of [page.locator("html"), page.getByRole("main"), activity(page)]) {
    expect(await area.evaluate((el) => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
  }
}

test("task details open from a filtered page and return to it", async ({ context, page }, info) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date(today + "T20:00:00Z"));
  const task = {
    ...createItem(lists[0], "2026-12-19", "Workshop supplies"),
    id: "supplies",
    etag: '"v1"',
    description:
      "Collect the drawing paper, charcoal and sketchbooks before the studio opens. List: https://example.invalid/supplies.",
    deadline: "2026-12-21",
  };
  const tasks = [
    { ...task, id: "other", listId: "books", title: "Other list" },
    ...Array.from({ length: 25 }, (_, index) => ({
      ...task,
      id: "order-" + index,
      title: "Workshop order " + index,
      dueDate: "2026-12-18",
    })),
    task,
  ];
  await page.route("**/api/planning/tasks", (route) => route.fulfill({ json: { lists, tasks } }));
  const targets: string[] = [];
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname !== "/api/activity") return;
    expect(url.search).not.toContain("supplies");
    const target = request.headers()["daybyday-target"];
    if (target) targets.push(target);
  });
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto("/#/calendar/tasks/next");
  const filter = page.getByLabel("Find events and tasks");
  await filter.fill("Workshop");
  await page.getByRole("button", { name: "Next", exact: true }).click();
  const link = page.getByRole("link", { name: "View details · Workshop supplies" });
  await link.press("Enter");
  await expect(page).toHaveURL(/#\/calendar\/tasks\/next\/task\/view\/demo\/supplies$/);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Task details");
  await expect(page.getByRole("heading", { level: 2, name: task.title })).toBeVisible();
  await expect(page.getByText(task.description, { exact: true })).toBeVisible();
  const notes = page.getByRole("link", { name: "https://example.invalid/supplies" });
  await expect(notes).toHaveAttribute("href", "https://example.invalid/supplies");
  await expect(notes).toHaveAttribute("target", "_blank");
  await expect(activity(page)).toContainText("Create task");
  await expect(activity(page)).not.toContainText("Update event");
  expect(targets).toContain("list=demo task=supplies");
  await checkWidth(page);
  await page.screenshot({ path: info.outputPath("task-details.png") });
  await page.getByRole("link", { name: "Edit task", exact: true }).click();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/next\/task\/view\/demo\/supplies\/edit$/);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Edit task");
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await expect(
    page.getByRole("form", { name: "Task" }).getByLabel("Title", { exact: true }),
  ).toHaveValue(task.title);
  await page.keyboard.press("Escape");
  await expect(page).toHaveURL(/#\/calendar\/tasks\/next\/task\/view\/demo\/supplies$/);
  await page.goBack();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/next$/);
  await expect(link).toBeFocused();
  await page.goForward();
  await expect(activity(page)).toContainText("Create task");
  await trail(page).getByRole("link", { name: "Next 7 days" }).click();
  await expect(page).toHaveURL(/#\/calendar\/tasks\/next$/);
  await expect(filter).toHaveValue("Workshop");
  await expect(link).toBeVisible();
});

test("a formatted task keeps the original description for reading and editing", async ({
  context,
  page,
}, info) => {
  await fixtures(context);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.clock.setFixedTime(new Date(today + "T20:00:00Z"));
  const description = [
    "## Before the workshop",
    "",
    "Collect the **materials** by noon. See the [supply list](https://example.invalid/supplies).",
    "",
    "- [x] Reserve the studio",
    "- [ ] Pick up the sketchbooks",
    "",
    'Order details {"reference":9007199254740993,"items":["paper","charcoal"],"total":42.50}',
    "",
    "Questions? Email studio@example.invalid.",
  ].join("\n");
  const task = {
    ...createItem(lists[0], today, "Prepare the drawing kits"),
    id: "supplies",
    etag: '"v1"',
    description,
  };
  await page.route("**/api/planning/tasks", (route) =>
    route.fulfill({ json: { lists, tasks: [task] } }),
  );
  const writes: string[] = [];
  page.on("request", (request) => {
    if (request.method() !== "GET") writes.push(request.method());
  });
  await page.addInitScript(() => {
    let copied = "";
    Object.defineProperty(navigator, "clipboard", {
      value: {
        writeText: async (value: string) => {
          copied = value;
        },
        readText: async () => copied,
      },
    });
  });
  await page.goto("/#/calendar/task/view/demo/supplies");
  const record = page.getByRole("article");
  const heading = record.getByRole("heading", { name: "Before the workshop" });
  await expect(heading).toBeVisible();
  const link = record.getByRole("link", { name: "supply list" });
  await expect(link).toHaveAttribute("href", "https://example.invalid/supplies");
  await expect(link).toHaveAttribute("target", "_blank");
  await expect(link).toHaveAttribute("rel", "noopener noreferrer");
  await expect(record.getByRole("link", { name: "studio@example.invalid" })).toHaveAttribute(
    "href",
    "mailto:studio@example.invalid",
  );
  const done = record.getByRole("listitem").filter({ hasText: "Reserve the studio" });
  await expect(done.getByRole("checkbox")).toBeChecked();
  await expect(done.getByRole("checkbox")).toBeEnabled();
  const json = record.locator("pre");
  await expect(json).toContainText(/\{\n\s+"reference":\s*9007199254740993/);
  await expect(json).toContainText("42.50");
  await expect(activity(page)).toContainText("Create task");
  await checkWidth(page);
  await page.screenshot({ path: info.outputPath("formatted-task.png"), fullPage: true });

  const summary = record.locator("summary").filter({ hasText: "JSON" });
  await summary.press("Enter");
  await expect(json).toBeHidden();
  await summary.press("Enter");
  await expect(json).toBeVisible();
  await record.getByRole("button", { name: "Copy original" }).click();
  expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(description);
  await record.getByRole("button", { name: "Show original" }).press("Enter");
  await expect(heading).toHaveCount(0);
  const original = record.getByText(description, { exact: true });
  await expect(original).toBeVisible();
  expect(await original.textContent()).toBe(description);
  const formatted = record.getByRole("button", { name: "Show formatted" });
  await expect(formatted).toBeFocused();
  await formatted.press("Enter");
  await expect(heading).toBeVisible();
  await record.getByRole("link", { name: "Edit task", exact: true }).click();
  await expect(page.getByLabel("Description", { exact: true })).toHaveValue(description);
  expect(writes).toHaveLength(0);
});

test("every section of a record starts with an icon of its own over a line", async ({ page }) => {
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  await demoServer(page, today, { messages: true });
  const shared = ["Attachments", "Activity"];
  for (const [address, names] of [
    ["task/view/demo/weekend", ["Checklist", "Subtasks · 1", "Text messages · 1", ...shared]],
    ["task/view/demo/route", ["Description", "Parent task", "Text messages", ...shared]],
    ["view/sketch", ["Text messages · 1", ...shared]],
  ] as const) {
    await page.goto("/#/calendar/" + address);
    const looks = [];
    for (const name of names) {
      const title = page.locator(".record-layout .section-title", {
        has: page.getByRole("heading", { name, exact: true }),
      });
      await expect(title.locator("svg").first()).toBeVisible();
      looks.push(
        await title.evaluate((row) => ({
          icon: row.querySelector("svg")!.innerHTML,
          look: [
            getComputedStyle(row.querySelector("h2, h3")!).fontSize,
            getComputedStyle(row).borderBottomWidth,
            row.getBoundingClientRect().height,
          ].join(" "),
        })),
      );
    }
    expect(new Set(looks.map(({ icon }) => icon)).size).toBe(names.length);
    expect(new Set(looks.map(({ look }) => look)).size).toBe(1);
  }
});

test("an event with a table and long code fits a narrow screen", async ({
  context,
  page,
}, info) => {
  await fixtures(context);
  await page.setViewportSize({ width: 320, height: 720 });
  await page.emulateMedia({ colorScheme: "dark", reducedMotion: "reduce" });
  const reference = "studio-reservation-18d90a4a-1554-4f49-9df2-4842d243b7be";
  const description = [
    "## Agenda",
    "",
    "| Time | Activity | Room |",
    "| --- | --- | --- |",
    "| 10 am | Drawing | Studio 4 |",
    "| 11 am | Review | Gallery |",
    "",
    "> Please arrive ten minutes early.",
    "",
    "Booking reference",
    "",
    "```",
    reference,
    "```",
  ].join("\n");
  const event = { ...newEvent(today, "Open studio"), id: "brief", etag: '"v1"', description };
  await page.addInitScript(() => {
    Object.defineProperty(navigator, "clipboard", { value: undefined });
  });
  await page.route("**/api/planning/calendar/brief", (route) => route.fulfill({ json: event }));
  await page.goto("/#/calendar/day/" + today + "/view/brief");
  const record = page.getByRole("article");
  await expect(record.getByRole("table").getByRole("cell", { name: "Drawing" })).toBeVisible();
  await expect(record.locator("blockquote")).toContainText("Please arrive ten minutes early.");
  await expect(record.locator("pre")).toContainText(reference);
  await expect(activity(page)).toContainText("Update event");
  await checkWidth(page);
  await page.screenshot({ path: info.outputPath("formatted-event-mobile.png"), fullPage: true });
  await record.getByRole("button", { name: "Copy original" }).click();
  await expect(record.getByRole("alert")).toContainText("Clipboard unavailable");
  await expect(record.getByText(description, { exact: true })).toBeVisible();
  await checkWidth(page);
});

test("an event opens its own comparison and accepts a linked note without leaving the day", async ({
  context,
  page,
}, info) => {
  await fixtures(context);
  await calendarFixture(page);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.emulateMedia({ colorScheme: "dark", reducedMotion: "reduce" });
  await page.goto("/#/calendar/day/" + today);
  await page.getByRole("link", { name: "View details · Weekly studio review" }).click();
  await expect(page).toHaveURL(/#\/calendar\/day\/2026-12-17\/view\/brief$/);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Event details");
  await expect(page.getByRole("heading", { level: 2, name: "Weekly studio review" })).toBeVisible();
  const history = activity(page);
  await expect(history).toContainText("Update event");
  await expect(history).not.toContainText("Create task");
  await checkWidth(page);
  await page.screenshot({ path: info.outputPath("event-details-mobile.png"), fullPage: true });
  const details = page.url();
  await history.getByText("Update event", { exact: true }).click();
  const dialog = page.getByRole("dialog", { name: "Interaction details" });
  await expect(dialog.locator("ins").getByText("Studio 4", { exact: true })).toBeVisible();
  await dialog.getByText("Add details", { exact: true }).click();
  const note = "Confirmed the venue with the studio.";
  await dialog.getByLabel("Details", { exact: true }).fill(note);
  await dialog.getByRole("button", { name: "Add to log" }).click();
  await expect(dialog.getByText(note)).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(page).toHaveURL(details);
  await expect(history).toContainText(note);
  expect(page.url()).not.toContain("venue");
});

test("Activity opens an event outside the current month and preserves the interaction and search", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await calendarFixture(page);
  await page.clock.setFixedTime(new Date("2027-03-01T17:00:00Z"));
  await page.setViewportSize({ width: 768, height: 1024 });
  const writes: string[] = [];
  page.on("request", (request) => {
    if (request.method() !== "GET") writes.push(request.method());
  });
  await page.goto("/#/activity");
  const search = page.getByLabel("Search activity");
  await search.fill("Friday");
  await page
    .getByRole("list", { name: "Interaction log" })
    .getByText(/Move the workshop/)
    .click();
  const dialog = page.getByRole("dialog", { name: "Interaction details" });
  const open = dialog.getByRole("link", { name: "View event" });
  await expect(open).toBeVisible();
  const original = page.url();
  await open.click();
  const title = page.getByRole("heading", { name: "Weekly studio review" });
  await expect(title).toBeVisible();
  await checkWidth(page);
  await trail(page).getByRole("link", { name: "Interaction" }).click();
  await expect(page).toHaveURL(original);
  await expect(dialog).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(search).toHaveValue("Friday");
  await page.goto("/#/calendar/day/2026-12-17/view/brief");
  await page.reload();
  await expect(title).toBeVisible();
  expect(writes).toHaveLength(0);
});

test("a disconnected task link keeps local history accessible without edit actions", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.setViewportSize({ width: 320, height: 720 });
  await page.goto("/#/today/task/view/demo/supplies");
  await expect(activity(page)).toContainText("Create task");
  await expect(page.getByRole("link", { name: "Edit task" })).toHaveCount(0);
  await checkWidth(page);
  await trail(page).getByRole("link", { name: "Today" }).click();
  await expect(page).toHaveURL(/#\/today$/);
});

test("an unavailable event retains its comparison and cannot be edited", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.route("**/api/planning/calendar/brief", (route) =>
    route.fulfill({ status: 404, json: { errorCode: "calendar_event_missing" } }),
  );
  await page.goto("/#/calendar/day/2026-12-17/view/brief");
  await expect(page.getByRole("main")).toContainText(/unavailable|no longer|not found/i);
  await expect(page.getByRole("link", { name: "Edit event" })).toHaveCount(0);
  await activity(page).getByText("Update event", { exact: true }).click();
  await expect(page.getByRole("dialog").getByRole("region", { name: "Changes" })).toBeVisible();
});

test("Activity can open one task when the full list cannot be read", async ({ context, page }) => {
  await fixtures(context);
  await page.setViewportSize({ width: 320, height: 720 });
  await page.route("**/api/planning/tasks", (route) =>
    route.fulfill({ status: 422, json: { errorCode: "invalid_page" } }),
  );
  const task = {
    ...createItem(lists[0], today, "Order drawing supplies"),
    id: "supplies",
    etag: '"v1"',
    description: "Delivery reference " + "A".repeat(120),
  };
  await page.route("**/api/planning/tasks/find/supplies", (route) => route.fulfill({ json: task }));
  await page.goto("/#/activity");
  await page
    .getByRole("list", { name: "Interaction log" })
    .getByText(/Prepare the workshop/)
    .click();
  await page.getByRole("dialog").getByRole("link", { name: "View task" }).click();
  await expect(page.getByRole("heading", { name: task.title })).toBeVisible();
  await expect(activity(page)).toContainText("Create task");
  await checkWidth(page);
});

test("a task editor returns to fresh details, completion and deletion retain the right history", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const { createDemo } = await import("../dev/demo");
  const demo = createDemo(today);
  await page.route("**/api/**", async (route) => {
    const request = route.request();
    const response = await demo(
      new Request(request.url(), {
        method: request.method(),
        headers: request.headers(),
        body: request.postData(),
      }),
    );
    await route.fulfill({ status: response.status, json: await response.json() });
  });
  await page.setViewportSize({ width: 390, height: 840 });
  await page.goto("/#/calendar/tasks");
  await page.getByRole("link", { name: /^Pick up drawing supplies/ }).click();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Task details");
  const record = page.getByRole("article");
  const edit = page.getByRole("link", { name: "Edit task", exact: true });
  await edit.click();
  const editor = page.getByRole("form", { name: "Task" });
  await editor.getByLabel("Title", { exact: true }).fill("Order the sketchbooks");
  await editor.getByRole("button", { name: "Save", exact: true }).click();
  await expect(record.getByRole("heading", { name: "Order the sketchbooks" })).toBeVisible();
  await expect(activity(page).getByText("Update task", { exact: true })).toHaveCount(2);
  await record.getByRole("button", { name: "Mark task done" }).click();
  await expect(record.getByRole("button", { name: "Reopen task" })).toBeVisible();
  await expect(activity(page)).toContainText("Complete or reopen task");
  await edit.click();
  await editor.getByRole("button", { name: "Delete", exact: true }).click();
  const dialog = page.getByRole("dialog", { name: "Delete task" });
  await expect(dialog).toContainText("Order the sketchbooks");
  await dialog.getByRole("button", { name: "Confirm deletion" }).click();
  await expect(record).toContainText("Task unavailable");
  await expect(activity(page)).toContainText("Delete task");
  await expect(edit).toHaveCount(0);
  await page.goBack();
  await expect(page).toHaveURL(/#\/calendar\/tasks$/);
});

test("a read-only event offers its provider details and no local writes", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await calendarFixture(page);
  await page.goto("/#/calendar/view/club");
  const record = page.getByRole("article");
  await expect(record).toContainText("Read-only");
  await expect(record.getByRole("link", { name: /Edit/ })).toHaveCount(0);
  await expect(record.getByRole("button", { name: /Delete|Defer|Mark|Reopen/ })).toHaveCount(0);
  await expect(activity(page)).toContainText("No activity recorded");
});

test("the event and its activity load independently and a retry preserves the current page", async ({
  page,
  context,
}, info) => {
  await fixtures(context);
  await calendarFixture(page);
  await page.setViewportSize({ width: 768, height: 1024 });
  let failed = true;
  let release!: () => void;
  const pending = new Promise<void>((resolve) => {
    release = resolve;
  });
  await page.route("**/api/planning/calendar/brief", async (route) => {
    await pending;
    if (failed) return route.fulfill({ status: 502, json: { errorCode: "provider_unavailable" } });
    return route.fallback();
  });
  await page.route("**/api/activity?*", async (route) => {
    const request = route.request();
    if (request.headers()["daybyday-target"] !== "primary event=brief") return route.fallback();
    const params = new URL(request.url()).searchParams;
    const offset = Number(params.get("offset"));
    const rows = Array.from({ length: 7 }, (_, i) => ({
      id: "00000000-0000-4000-8000-00000000000" + i,
      interactionId: null,
      action: "event_update",
      status: "succeeded",
      source: "web",
      target: "primary event=brief",
      detail: "Workshop change " + (i + 1),
      outcome: "Event updated.",
      startedUtc: today + "T19:00:00Z",
      finishedUtc: today + "T19:00:01Z",
      hasChanges: false,
    }));
    return route.fulfill({ json: pageOf(rows, offset, Number(params.get("limit"))) });
  });
  await page.goto("/#/calendar/week/" + today + "/view/brief");
  const history = activity(page);
  await expect(history).toContainText("Workshop change 5");
  await expect(page.getByRole("article").getByRole("status")).toContainText("Loading event");
  release();
  await expect(page.getByRole("article")).toContainText("The connected account is not answering");
  await history.getByRole("button", { name: "Next", exact: true }).click();
  await expect(history).toContainText("Workshop change 7");
  failed = false;
  await page.getByRole("article").getByRole("button", { name: "Retry" }).click();
  await expect(page.getByRole("heading", { name: "Weekly studio review" })).toBeVisible();
  await expect(history).toContainText("Workshop change 7");
  await checkWidth(page);
  await page.screenshot({ path: info.outputPath("event-details-tablet.png"), fullPage: true });
});
