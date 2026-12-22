import { readFile } from "node:fs/promises";
import { backupFixture, sampleArchive, sampleFileName } from "./backup-fixture";
import { test, expect, type Page } from "@playwright/test";
import { fixtures, lists, pageOf } from "./fixtures";

const sentinel = "Prepare review <script>oops()</script>";
const signIn = (page: Page) => page.getByRole("button", { name: "Sign in with Google" });
for (const width of [360, 768, 1440]) {
  test("navigation and Google settings " + width, async ({ context, page }, info) => {
    const errors: string[] = [];
    page.on("pageerror", (error) => errors.push(error.name));
    await fixtures(context, false);
    await page.setViewportSize({ width, height: 900 });
    await page.emulateMedia({
      colorScheme: width === 768 ? "dark" : "light",
      reducedMotion: "reduce",
    });
    const shot = async (name: string) => {
      await page.evaluate(() => document.fonts.ready);
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
        width,
      );
      const workspace = page.getByRole("main");
      expect(
        await workspace.evaluate((main) => main.scrollWidth - main.clientWidth),
        name,
      ).toBeLessThanOrEqual(1);
      await page.screenshot({
        path: info.outputPath(name + ".png"),
        fullPage: true,
      });
    };
    await page.goto("/");
    await expect(page.getByRole("heading", { name: "Plan your first day" })).toBeVisible();
    await expect(signIn(page)).toHaveCount(0);
    await expect(page.getByRole("textbox")).toHaveCount(1);
    await expect(page.locator("html")).toHaveAttribute("lang", "en-CA");
    await shot("start");
    await expect(page.getByRole("progressbar", { name: "Setup progress" })).toBeVisible();
    await page.goto("/#/settings/google");
    await expect(signIn(page)).toBeEnabled();
    await shot("google");
    await signIn(page).press("Enter");
    await page.getByRole("link", { name: "Continue as demo owner" }).click();
    await expect(
      page.getByText("Google Tasks and Calendar connected.", { exact: true }),
    ).toBeVisible();
    expect(new URL(page.url()).search).toBe("");
    await go("Today");
    const input = page.getByLabel("New task", { exact: true });
    await expect(input).toBeVisible();
    expect(new URL(page.url()).pathname).toBe("/");
    await expect(page.getByRole("heading", { name: "Quick add for today" })).toBeVisible();
    await shot("welcome");
    await page.getByRole("button", { name: "Add first task" }).click();
    await expect(input).toBeFocused();
    await input.fill(sentinel);
    await input.press("Enter");
    const week = page.getByRole("region", { name: "This week" });
    await expect(page.locator(".day-queue")).toHaveCount(0);
    const title = week.getByRole("link", { name: sentinel });
    await expect(title).toBeVisible();
    await expect(page.getByRole("progressbar", { name: "Setup progress" })).toHaveCount(0);
    await expect(input).toBeFocused();
    await shot("today");
    const task = week.getByRole("link", { name: /^Prepare review/ });
    await task.press("Enter");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Task details");
    await expect(page.getByRole("heading", { name: sentinel })).toBeVisible();
    await page.getByRole("link", { name: "Edit task", exact: true }).press("Enter");
    const form = page.getByRole("form", { name: "Task" });
    await expect(form.getByLabel("Title", { exact: true })).toHaveValue(sentinel);
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Edit task");
    await expect(page.getByRole("dialog")).toHaveCount(0);
    await shot("editor");
    await page.keyboard.press("Escape");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Task details");
    await page.goBack();
    await expect(task).toBeFocused();
    await page.keyboard.press("Control+k");
    await expect(page.getByRole("dialog").getByRole("combobox")).toBeFocused();
    await page.keyboard.press("Escape");
    expect(
      await page.evaluate(() => JSON.stringify(localStorage) + JSON.stringify(sessionStorage)),
    ).not.toContain("Prepare review");
    async function go(name: string) {
      if (width < 1280) await page.getByRole("button", { name: "Menu", exact: true }).click();
      await page
        .getByRole("navigation", { name: "Main" })
        .getByRole("button", { name, exact: true })
        .click();
    }
    await go("Calendar");
    await shot("calendar");
    await go("Activity");
    await expect(page.getByText("Move the workshop to Friday morning.")).toBeVisible();
    await shot("activity");
    await go("Questions");
    await expect(page.getByText("Updated via MCP", { exact: true })).toBeVisible();
    await expect(page.getByText("Saved", { exact: true })).toHaveCount(0, { timeout: 7500 });
    await shot("questions");
    // Tags live beside the questions and open from one button on a narrow screen.
    if (width < 960) await page.getByRole("button", { name: "Browse tags" }).click();
    const tags = page.getByRole("region", { name: "Browse and manage tags" });
    await page.mouse.move(0, 0);
    await expect(tags.getByRole("link", { name: "View tag · work" })).toBeVisible();
    await expect(page.getByRole("tooltip")).toHaveCount(0);
    await shot("tags");
    if (width === 360) {
      await tags.getByRole("button", { name: /^#work · / }).click();
      await expect(page.getByRole("button", { name: "Remove filter work" })).toBeVisible();
      await expect(page.getByText("Updated via API", { exact: true })).toHaveCount(0);
      await shot("questions-work");
    }
    await go("Settings");
    await page.getByRole("button", { name: "MCP access" }).click();
    await expect(page.getByText("No active key")).toBeVisible();
    await expect(page.getByText("Saved", { exact: true })).toHaveCount(0, { timeout: 7500 });
    await expect(page.getByText("https://example.invalid", { exact: true })).toBeVisible();
    await expect(page.getByText("https://localhost:7443/api/mcp", { exact: true })).toBeVisible();
    await expect(
      page.getByText(/The tunnel accepts MCP requests and Gmail notifications/),
    ).toBeVisible();
    if (width === 1440) await page.setViewportSize({ width, height: 1400 });
    await shot("mcp");
    if (width === 1440) await page.setViewportSize({ width, height: 900 });
    await backupFixture(context, 3);
    await page.getByRole("button", { name: "Backups", exact: true }).click();
    await expect(page.getByText("Safety copy", { exact: true })).toBeVisible();
    await shot("backups");
    await go("Today");
    await expect(title).toBeVisible();
    expect(errors).toEqual([]);
  });
}

test("Inbox quick add uses the first list returned by Google Tasks", async ({ page, context }) => {
  await fixtures(context);
  const ordered = [...lists].reverse();
  await page.route("**/api/planning/google-tasks", (route) =>
    route.request().method() === "GET"
      ? route.fulfill({ json: { connected: true, lists: ordered, tasks: [] } })
      : route.fallback(),
  );
  await page.goto("/#/calendar/tasks");
  const input = page.getByLabel("New task", { exact: true });
  await expect(input).toHaveAttribute("placeholder", "Add a task to " + ordered[0].title + "…");
  await input.fill("Review the next chapter");
  const submitted = page.waitForRequest(
    (request) =>
      request.method() === "POST" && request.url().endsWith("/api/planning/google-tasks"),
  );
  await input.press("Enter");
  expect((await submitted).postDataJSON()).toMatchObject({ listId: ordered[0].id, dueDate: null });
});

test("theme overrides persist across reloads and System follows the browser", async ({
  page,
  context,
}, info) => {
  await fixtures(context);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.emulateMedia({ colorScheme: "light", reducedMotion: "reduce" });
  await page.goto("/");
  const settings = page.getByRole("button", { name: "Settings", exact: true });
  const dark = page.getByRole("radio", { name: "Dark" });
  const background = () =>
    page.locator("body").evaluate((el) => getComputedStyle(el).backgroundColor);
  const preferences = page.getByRole("button", { name: "Preferences" });
  await settings.click();
  await expect(page.getByRole("radio", { name: "Dark" })).toHaveCount(0);
  await preferences.click();
  const light = await background();
  await dark.check();
  const night = await background();
  expect(night).not.toBe(light);
  await page.reload();
  await settings.click();
  await preferences.click();
  await expect(dark).toBeChecked();
  await expect(page.getByRole("heading", { name: "Dates and times" })).toBeVisible();
  expect(await background()).toBe(night);
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("settings-dark.png"), fullPage: true });
  const zone = page.getByRole("combobox", { name: "Time zone" });
  await zone.fill("Toronto");
  await zone.press("Enter");
  await page.reload();
  await expect(zone).toHaveValue("America/Toronto");
  await page.getByRole("radio", { name: "System" }).check();
  expect(await background()).toBe(light);
  await page.emulateMedia({ colorScheme: "dark" });
  await expect.poll(background).toBe(night);
  expect(await page.evaluate(() => localStorage.getItem("dbd.theme"))).toBeNull();
  await page.getByRole("radio", { name: "Light" }).check();
  expect(await background()).toBe(light);
});

test("mobile navigation and calendar views work by keyboard", async ({ page, context }) => {
  await fixtures(context);
  await page.setViewportSize({ width: 375, height: 760 });
  await page.goto("/");
  const menu = page.getByRole("button", { name: "Menu", exact: true });
  await menu.press("Enter");
  await expect(page.getByRole("dialog", { name: "Navigation" })).toBeVisible();
  await expect(page.locator('[aria-controls="drawer"]')).toHaveAttribute("aria-expanded", "true");
  await page.keyboard.press("Tab");
  await page.keyboard.press("Escape");
  await expect(menu).toBeFocused();
  await expect(menu).toHaveAttribute("aria-expanded", "false");
  await menu.press("Enter");
  await page.getByRole("button", { name: "Calendar", exact: true }).press("Enter");
  await expect(page.getByRole("main")).toBeFocused();
  await expect(page.getByRole("navigation", { name: "Calendar view" })).toHaveCount(0);
  const addEvent = page.getByRole("button", { name: /^New event ·/ });
  await expect(addEvent).toHaveCount(7);
  await page.setViewportSize({ width: 812, height: 375 });
  const day = page.getByRole("group", { name: "Days of this week" }).getByRole("button").nth(2);
  await day.press("Enter");
  await expect(day).toHaveAttribute("aria-pressed", "true");
  await expect(day).toBeFocused();
  await expect(addEvent).toHaveCount(1);
  await addEvent.press("Enter");
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByLabel("Title")).toBeFocused();
  await expect(dialog.getByRole("button", { name: "Close", exact: true })).toBeInViewport();
  await page.keyboard.press("Escape");
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(812);
});

test("task completion, undo, details and private local search", async ({ context, page }) => {
  await fixtures(context);
  await page.goto("/");
  const input = page.getByRole("textbox", { name: "New task", exact: true });
  await input.fill("Appointment");
  await input.press("Enter");
  const week = page.getByRole("region", { name: "This week" });
  await week.getByRole("button", { name: "Mark task done · Appointment" }).click();
  await expect(page.getByText("Appointment", { exact: true })).toHaveCount(0);
  await page.getByRole("button", { name: "Undo", exact: true }).click();
  await week.getByRole("link", { name: "Appointment" }).click();
  await page.getByRole("link", { name: "Edit task", exact: true }).click();
  const editor = page.getByRole("form", { name: "Task" });
  await editor.getByLabel("Description").fill("DBD-SYNTHETIC journal");
  await editor.getByRole("button", { name: "Save", exact: true }).click();
  await expect(editor).toHaveCount(0);
  await page.keyboard.press("Control+k");
  await page.getByRole("dialog").getByRole("combobox").fill("journal");
  await expect(page.getByRole("dialog").getByText("Appointment", { exact: true })).toBeVisible();
  expect(page.url()).not.toContain("journal");
});
test("Google Tasks preserves the selected list and deletes with the latest revision", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.goto("/");
  await page.getByRole("button", { name: "Calendar", exact: true }).click();
  await page.getByRole("button", { name: /^No date/ }).click();
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByRole("combobox", { name: "List", exact: true }).click();
  await page.getByRole("option", { name: "Reading", exact: true }).click();
  const capture = page.getByLabel("New task", { exact: true });
  await capture.fill("Select a chapter");
  const created = page.waitForRequest(
    (r) => r.url().endsWith("/api/planning/google-tasks") && r.method() === "POST",
  );
  await capture.press("Enter");
  expect((await created).postDataJSON()).toEqual({
    listId: "books",
    title: "Select a chapter",
    description: "",
    dueDate: null,
    completed: false,
    priority: 0,
  });
  await page.getByRole("link", { name: "Edit task · Select a chapter" }).click();
  const editor = page.getByRole("form", { name: "Task" });
  await expect(editor.getByRole("combobox", { name: "List", exact: true })).toBeDisabled();
  await editor.getByLabel("Title").fill("Read chapter one");
  await editor.getByRole("button", { name: "Save", exact: true }).click();
  await page.getByRole("link", { name: "Edit task · Read chapter one" }).click();
  await editor.getByRole("button", { name: "Delete", exact: true }).click();
  const dialog = page.getByRole("dialog", { name: "Delete task" });
  await expect(dialog.getByRole("alert")).toContainText("Delete this task");
  await dialog.getByRole("button", { name: "Confirm deletion" }).click();
  await expect(page.getByText("Read chapter one")).toHaveCount(0);
  await expect(page.getByRole("heading", { name: "No matching entries" })).toBeVisible();
});

test("synthetic day with conflicts and 200% text size", async ({ context, page }, info) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T16:00:00Z"));
  await page.setViewportSize({ width: 1440, height: 900 });
  const tasks = [
    { id: "a", title: "Choose books for the book club", listId: "books", dueDate: "2026-12-16" },
    { id: "b", title: "Draft the workshop agenda", listId: "demo", dueDate: "2026-12-17" },
    { id: "c", title: "Gather drawing supplies", listId: "demo", dueDate: "2026-12-17" },
    { id: "d", title: "Return library books", listId: "books", dueDate: "2026-12-17" },
  ].map((task) => ({ ...task, description: "", completed: false, readOnly: false, etag: '"v1"' }));
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks } }),
  );
  const events = [
    { id: "e", title: "Workshop planning", startUtc: "2026-12-17T18:00:00Z" },
    { id: "f", title: "Agenda review", startUtc: "2026-12-17T18:30:00Z" },
  ].map((event) => ({
    ...event,
    endUtc: "2026-12-17T19:00:00Z",
    description: "",
    dueDate: null,
    endDate: null,
    etag: '"1"',
    recurring: false,
    readOnly: false,
  }));
  await page.route("**/api/planning/calendar?*", (route) =>
    route.fulfill({ json: { connected: true, events } }),
  );
  await page.goto("/#/calendar/day/2026-12-17");
  await expect(page.getByText("Conflict", { exact: true })).toHaveCount(2);
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({
    path: info.outputPath("schedule.png"),
    fullPage: true,
  });
  await page.setViewportSize({ width: 720, height: 450 });
  await page.evaluate(() => {
    document.documentElement.style.fontSize = "200%";
  });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(720);
  await page.screenshot({
    path: info.outputPath("large-text.png"),
    fullPage: true,
  });
});

test("tasks paginate locally and filtering returns to the first page", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const tasks = Array.from({ length: 27 }, (_, index) => ({
    id: String(index).padStart(2, "0"),
    title: "Reading log " + String(index).padStart(2, "0"),
    description: "",
    etag: '"1"',
    listId: "books",
    readOnly: false,
    completed: false,
    dueDate: null,
  }));
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks } }),
  );
  await page.goto("/");
  await page.getByRole("button", { name: "Calendar", exact: true }).click();
  await page.getByRole("button", { name: /^No date/ }).click();
  const pager = page.getByRole("navigation", { name: "Calendar pages" });
  await expect(pager).toContainText("Page 1 of 2");
  await pager.getByRole("button", { name: "Next" }).click();
  await expect(page.getByText("Reading log 26", { exact: true })).toBeVisible();
  await expect(pager).toContainText("Page 2 of 2");
  await page.getByRole("textbox", { name: "Find events and tasks" }).fill("Reading log 15");
  await expect(pager).toHaveCount(0);
  await expect(page.getByText("Reading log 15", { exact: true })).toBeVisible();
  await page.getByRole("button", { name: "Clear filters" }).click();
  await expect(pager).toContainText("Page 1 of 2");
  expect(page.url()).not.toContain("Reading");
});

test("Google Calendar owns event creation, search, edits and confirmed deletion", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T16:00:00Z"));
  const writes: string[] = [];
  const ranges: string[] = [];
  let event: { id: string; etag: string; title: string } | null = null;
  let taskWrites = 0;
  page.on("request", (request) => {
    if (request.url().includes("/api/planning/google-tasks") && request.method() !== "GET")
      taskWrites++;
  });
  await page.route("**/api/planning/calendar**", async (route) => {
    const req = route.request();
    const url = new URL(req.url());
    if (req.method() === "GET") {
      if (url.pathname.startsWith("/api/planning/calendar/")) {
        if (!event)
          return route.fulfill({ status: 404, json: { errorCode: "calendar_event_missing" } });
        expect(url.pathname).toBe("/api/planning/calendar/" + event.id);
        return route.fulfill({ json: event });
      }
      expect(url.searchParams.get("zone")).toBe("America/Vancouver");
      ranges.push(url.searchParams.get("from") + "/" + url.searchParams.get("to"));
      return route.fulfill({ json: { connected: true, events: event ? [event] : [] } });
    }
    writes.push(req.method());
    expect(req.headers()["x-csrf"]).toBe("unit-test");
    if (req.method() === "DELETE") {
      expect(req.headers()["if-match"]).toBe('"v2"');
      expect(url.pathname).toBe("/api/planning/calendar/" + event?.id);
      event = null;
      return route.fulfill({ json: true });
    }
    const draft = req.postDataJSON();
    expect(draft.id).toMatch(/^[a-f0-9]{32}$/);
    if (req.method() === "POST") {
      expect(draft).toMatchObject({
        title: "Concert",
        dueDate: "2026-12-17",
        endDate: "2026-12-18",
        zone: "America/Vancouver",
        recurrence: "none",
      });
      expect(draft.etag).toBeUndefined();
    } else {
      expect(url.pathname).toBe("/api/planning/calendar/" + event?.id);
      expect(draft).toMatchObject({ title: "Concert rehearsal", etag: '"v1"' });
    }
    event = { ...draft, etag: event ? '"v2"' : '"v1"', recurring: false, readOnly: false };
    return route.fulfill({ json: draft.id });
  });
  await page.goto("/");
  await page.getByRole("button", { name: "New event", exact: true }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel("Title").fill("Concert");
  await dialog.getByRole("button", { name: "Save" }).click();
  await expect(
    page.getByRole("region", { name: "This week" }).getByText("Concert", { exact: true }),
  ).toBeVisible();
  await page.keyboard.press("Control+k");
  await dialog.getByRole("combobox").fill("concert");
  await dialog.getByRole("link", { name: /^Concert/ }).click();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Event details");
  await page.getByRole("link", { name: "Edit event", exact: true }).click();
  const editor = page.getByRole("form", { name: "Event" });
  await editor.getByLabel("Title").fill("Concert rehearsal");
  await editor.getByRole("button", { name: "Save" }).click();
  await expect(page.getByRole("heading", { name: "Concert rehearsal" })).toBeVisible();
  await page.getByRole("button", { name: "Calendar", exact: true }).click();
  await page.getByRole("button", { name: /^Thursday, December 17/ }).click();
  await page.getByRole("link", { name: "Edit event · Concert rehearsal" }).click();
  await editor.getByRole("button", { name: "Delete", exact: true }).click();
  await expect(dialog).toContainText("Concert rehearsal");
  expect(writes).toEqual(["POST", "PUT"]);
  await dialog.getByRole("button", { name: "Confirm deletion" }).click();
  await expect(page.getByText(/Nothing scheduled/)).toBeVisible();
  await page.getByRole("button", { name: "Show the whole week" }).click();
  await expect(page.getByText(/Nothing scheduled/)).toHaveCount(7);
  expect(writes).toEqual(["POST", "PUT", "DELETE"]);
  expect(taskWrites).toBe(0);
  expect(ranges).toContain("2026-12-14/2026-12-21");
  expect(ranges).toContain("2026-12-17/2027-01-16");
  expect(
    await page.evaluate(() => JSON.stringify(localStorage) + JSON.stringify(sessionStorage)),
  ).not.toContain("Concert");
});

test("activity filters, linked details and keyboard focus work together", async ({
  context,
  page,
}, info) => {
  await fixtures(context);
  await page.goto("/");
  await page.getByRole("button", { name: "Activity", exact: true }).click();
  await page.setViewportSize({ width: 1440, height: 900 });
  const list = page.getByRole("list", { name: "Interaction log" });
  const rows = list.getByRole("listitem");
  await expect(rows).toHaveCount(6);
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("activity-log.png"), fullPage: true });
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByLabel("Action", { exact: true }).selectOption("event_create");
  await page.getByLabel("Source", { exact: true }).selectOption("mcp");
  await page.getByRole("button", { name: /^Failed/ }).click();
  await expect(rows).toHaveCount(1);
  const row = list.getByRole("button", { name: /Create event/ });
  await row.press("Enter");
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByText("The calendar was unavailable.")).toBeVisible();
  await dialog.locator("summary").click();
  const add = dialog.getByRole("button", { name: "Add to log" });
  await expect(add).toBeDisabled();
  const text = "Follow up <script>privateText()</script>";
  await dialog.getByLabel("Details").fill(text);
  await add.click();
  const history = dialog.getByRole("list", { name: "Interaction history" });
  await expect(history.getByRole("listitem")).toHaveCount(2);
  await expect(history.getByText(text)).toBeVisible();
  expect(
    await page.evaluate(() => JSON.stringify(localStorage) + JSON.stringify(sessionStorage)),
  ).not.toContain("privateText");
  expect(new URL(page.url()).search).toBe("");
  await page.keyboard.press("Escape");
  await expect(row).toBeFocused();
  await page.getByRole("button", { name: "Clear (3)" }).click();
  await page.getByLabel("Source", { exact: true }).selectOption("web");
  await expect(rows).toHaveCount(1);
  await list.getByText(text).click();
  await expect(history.getByRole("listitem")).toHaveCount(2);
  await page.setViewportSize({ width: 360, height: 820 });
  await expect(dialog.getByText("The calendar was unavailable.")).toBeVisible();
  expect(await dialog.evaluate((node) => node.scrollWidth)).toBeLessThanOrEqual(360);
  await page.screenshot({ path: info.outputPath("interaction-mobile.png") });
});

test("activity pagination keeps the filters and resets to the first page on changes", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.route("**/api/activity?*", (route) => {
    const query = new URL(route.request().url()).searchParams;
    const first = Number(query.get("offset"));
    const count = Number(query.get("limit"));
    const source = query.get("source");
    const rows = Array.from({ length: source === "api" ? 1 : 26 }, (_, index) => ({
      id: String(index),
      interactionId: null,
      source: source ?? "mcp",
      action: "task_update",
      status: "succeeded",
      target: "",
      outcome: "Task updated.",
      detail: "Workshop " + (index + 1),
      startedUtc: "2026-12-17T19:00:00Z",
      finishedUtc: "2026-12-17T19:00:01Z",
    }));
    return route.fulfill({ json: pageOf(rows, first, count) });
  });
  await page.goto("/");
  await page.getByRole("button", { name: "Activity", exact: true }).click();
  const pages = page.getByRole("navigation", { name: "Activity pages" });
  await pages.getByRole("button", { name: "Next" }).click();
  await expect(page.getByText("Workshop 26")).toBeVisible();
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByLabel("Source", { exact: true }).selectOption("api");
  await expect(page.getByText("Workshop 1", { exact: true })).toBeVisible();
  await expect(page.getByRole("listitem").getByText("API", { exact: true })).toBeVisible();
  await expect(pages).toHaveCount(0);
});

test("a rejected log addition keeps its draft and leaves the interaction unchanged", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await page.route("**/api/activity", (route) =>
    route.fulfill({
      status: 422,
      json: { errorCode: "invalid_detail", messageError: "private sentinel" },
    }),
  );
  await page.goto("/");
  await page.getByRole("button", { name: "Activity", exact: true }).click();
  await page.getByText("Prepare the workshop materials.").click();
  const dialog = page.getByRole("dialog");
  await dialog.locator("summary").click();
  const input = dialog.getByLabel("Details");
  await input.fill("Review the task before Friday.");
  await dialog.getByRole("button", { name: "Add to log" }).click();
  await expect(dialog.getByRole("alert")).toContainText("2,000 characters");
  await expect(input).toHaveValue("Review the task before Friday.");
  await expect(dialog.getByRole("listitem")).toHaveCount(1);
  expect(await page.content()).not.toContain("private sentinel");
});
test("Google web application client file setup and disconnection both stay in Settings", async ({
  context,
  page,
}) => {
  await fixtures(context, false, false);
  await page.goto("/");
  await page.goto("/#/settings/google");
  await expect(
    page.getByText(/For optional email features, also enable the Gmail API/),
  ).toBeVisible();
  await expect(page.getByText("https://localhost:7443/api/session/google/callback")).toBeVisible();
  const input = page.getByLabel("Web application client JSON");
  const choose = async (client: unknown) =>
    input.setInputFiles({
      name: "client.json",
      mimeType: "application/json",
      buffer: Buffer.from(JSON.stringify(client)),
    });
  await choose({ installed: {} });
  await signIn(page).click();
  await expect(page.getByRole("alert")).toContainText("OAuth web application client");
  await choose({
    web: { client_id: "synthetic", client_secret: "fixture-only", redirect_uris: ["unused"] },
    ignored: "value",
  });
  await signIn(page).click();
  await page.getByRole("link", { name: "Continue as demo owner" }).click();
  await expect(page.getByText("Google Tasks and Calendar connected.")).toBeVisible();
  await expect(input).toHaveCount(0);
  expect(
    await page.evaluate(() => JSON.stringify(localStorage) + JSON.stringify(sessionStorage)),
  ).not.toContain("fixture-only");
  const disconnect = page.getByRole("button", { name: "Disconnect Google" });
  await disconnect.click();
  await page.getByRole("button", { name: "Cancel" }).click();
  await disconnect.click();
  await page.getByRole("button", { name: "Confirm disconnection" }).click();
  await expect(page.getByText("Disconnected", { exact: true })).toBeVisible();
  await expect(signIn(page)).toBeEnabled();
  await page.getByRole("button", { name: "Today", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Plan your first day" })).toBeVisible();
});

test("Google consent failures return to Settings with safe feedback", async ({ context, page }) => {
  await fixtures(context, false);
  await page.goto("/?google=failed&detail=private-sentinel");
  await expect(page.getByRole("alert")).toContainText("Google could not connect.");
  await expect(page.locator("body")).not.toContainText("private-sentinel");
  expect(new URL(page.url()).search).toBe("");
  await expect(signIn(page)).toBeEnabled();
});

test("questions, answers and tags work with Google disconnected", async ({ page, context }) => {
  await fixtures(context, false, false);
  await page.goto("/");
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  const input = (name: string) => page.locator("main").getByLabel(name, { exact: true });
  await button("Questions").click();
  const title = "Which days are good for a workshop?";
  const question = page.getByRole("link", { name: title, exact: true });
  const details = page.getByRole("article");
  const back = page
    .getByRole("navigation", { name: "Breadcrumb" })
    .getByRole("link", { name: "Questions" });
  const answer = "Allow <b>Tuesday</b> afternoons only. Rooms: https://example.invalid/rooms.";
  await button("New question").press("Enter");
  await expect(input("Question")).toBeFocused();
  await input("Question").fill(title);
  await input("Tags").fill("invalid!");
  await input("Tags").press("Enter");
  await expect(page.getByRole("dialog").getByRole("alert")).toContainText("Use letters");
  await input("Tags").fill("Studio, STUDIO, Meetings");
  await input("Tags").press("Enter");
  await button("Remove tag meetings").click();
  await expect(button("Remove tag studio")).toHaveCount(1);
  await input("Tags").fill("Work");
  await button("Save question").click();
  await expect(question).toBeVisible();
  const directory = page.getByRole("region", { name: "Browse and manage tags" });
  await expect(directory.getByRole("button", { name: "#work · 4 questions" })).toBeVisible();
  await input("Find a tag").fill("STUD");
  await expect(directory.getByRole("listitem")).toHaveCount(1);
  await directory.getByRole("button", { name: /^#studio · / }).click();
  await page.getByRole("button", { name: /^Unanswered/ }).click();
  await expect(page.locator(".question-list li")).toHaveCount(1);
  await question.press("Enter");
  await page.getByRole("link", { name: "Add answer" }).click();
  await expect(input("Answer (optional)")).toBeFocused();
  await input("Answer (optional)").fill(answer);
  await button("Save changes").click();
  await expect(details).toContainText(answer);
  await back.click();
  await expect(page.getByText("No matching questions")).toBeVisible();
  await button("Clear filters").click();
  await input("Search questions and answers").fill("Tuesday");
  await expect(page.locator(".question-list li")).toHaveCount(1);
  await expect(page.getByText(answer, { exact: true })).toBeVisible();
  await button("Filter by studio").click();
  await expect(button("Remove filter studio")).toBeVisible();
  await expect(question.locator("a")).toHaveCount(0);
  await question.press("Enter");
  await expect(details.getByText(answer, { exact: true })).toBeVisible();
  const rooms = details.getByRole("link", { name: "https://example.invalid/rooms" });
  await expect(rooms).toHaveAttribute("href", "https://example.invalid/rooms");
  await back.click();
  await expect(question).toBeFocused();
  await expect(input("Search questions and answers")).toHaveValue("Tuesday");
  await expect(button("Remove filter studio")).toBeVisible();
  await question.click();
  await button("Delete question").click();
  await button("Cancel").click();
  await expect(details).toContainText(answer);
  await button("Delete question").click();
  await button("Confirm deletion").click();
  await expect(details).toContainText("Question unavailable");
  await expect(page.getByRole("region", { name: "Activity" })).toContainText("Delete question");
  await back.click();
  await expect(question).toHaveCount(0);
  await expect(directory.getByText("No tags found.")).toBeVisible();
  expect(
    await page.evaluate(() => JSON.stringify(localStorage) + JSON.stringify(sessionStorage)),
  ).not.toContain("Tuesday");
});

test("only the full answer renders Markdown and it never loads embedded images", async ({
  page,
  context,
}) => {
  await fixtures(context, false);
  const requests: string[] = [];
  await page.route("https://images.example.invalid/**", (route) => {
    requests.push(route.request().url());
    return route.abort();
  });
  const title = "What should I check before sharing a map?";
  const answer = [
    "## Check the source",
    "",
    "1. Ask for permission.",
    "2. Check the address.",
    "",
    "![Map](https://images.example.invalid/map.png)",
    '<img src="https://images.example.invalid/probe.png">',
    "[Unsafe](javascript:alert(1))",
    "[Disguised](https://example.invalid@images.example.invalid/)",
  ].join("\n");
  await page.goto("/#/questions/new");
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel("Question", { exact: true }).fill(title);
  await dialog.getByLabel("Answer (optional)").fill(answer);
  await dialog.getByRole("button", { name: "Save question" }).click();
  const preview = page.getByRole("link", { name: title, exact: true });
  await expect(preview).toContainText(answer);
  await expect(preview.locator("a, img, ol")).toHaveCount(0);
  await preview.click();
  const details = page.getByRole("article");
  await expect(details.getByRole("heading", { name: "Check the source" })).toBeVisible();
  await expect(details.locator("ol").getByRole("listitem")).toHaveCount(2);
  await expect(details.locator("img")).toHaveCount(0);
  await expect(details.getByRole("link", { name: /Unsafe|Disguised/ })).toHaveCount(0);
  await expect(
    details.locator('a[href^="javascript:"], a[href*="@images.example.invalid"]'),
  ).toHaveCount(0);
  await details.getByRole("link", { name: "Edit question" }).click();
  await expect(page.getByLabel("Answer (optional)")).toHaveValue(answer);
  expect(requests).toHaveLength(0);
});

test("tag suggestions support creation, reuse, filtering and keyboard navigation", async ({
  page,
  context,
}, info) => {
  await fixtures(context, false);
  await page.goto("/");
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  const lookup = (name: string) => page.getByRole("combobox", { name, exact: true });
  await button("Questions").click();
  const directory = page.getByRole("region", { name: "Browse and manage tags" });
  await page.getByRole("textbox", { name: "Find a tag" }).fill("#PlAn");
  const planning = directory.getByRole("button", { name: "#planning · 2 questions" });
  await expect(planning).toBeVisible();
  await expect(directory.getByRole("listitem")).toHaveCount(1);
  await planning.click();
  await expect(button("Remove filter planning")).toBeVisible();
  await expect(planning).toHaveAttribute("aria-pressed", "true");
  await expect(page.locator(".question-list li")).toHaveCount(2);
  await button("Clear filters").click();

  const search = lookup("Search questions and answers");
  await search.fill("focus #wor");
  await expect(page.locator(".question-list li")).toHaveCount(1);
  await page
    .locator(".tag-popup")
    .getByRole("option", { name: /^work\s*3$/ })
    .click();
  await expect(search).toHaveValue("focus");
  await expect(button("Remove filter work")).toBeVisible();
  await expect(page.locator(".question-list li")).toHaveCount(1);
  await button("New question").click();
  const dialog = page.getByRole("dialog");
  const title = "How do I plan project reviews?";
  await dialog.getByLabel("Question", { exact: true }).fill(title);
  const tags = lookup("Tags");
  await tags.click();
  await expect(dialog.getByRole("option", { name: /^work/ })).toHaveCount(0);
  await expect(dialog.getByRole("option", { name: /^meetings/ })).toBeVisible();
  await tags.fill("e");
  await expect(dialog.getByRole("option")).toHaveCount(2);
  await tags.press("ArrowUp");
  await expect(dialog.getByRole("option").last()).toHaveClass("highlighted");
  await page.screenshot({ path: info.outputPath("tag-suggestions.png"), animations: "disabled" });
  await tags.press("Escape");
  await expect(tags).toBeFocused();
  await expect(tags).toHaveAttribute("aria-expanded", "false");
  await tags.fill("personal,".repeat(100) + "#mee");
  await expect(dialog.getByRole("option", { name: /^meetings/ })).toBeVisible();
  await tags.fill("Studio, #mee");
  await expect(dialog.getByRole("option", { name: /^meetings/ })).toBeVisible();
  await tags.press("ArrowUp");
  await tags.press("Enter");
  await expect(tags).toHaveValue("");
  await expect(button("Remove tag studio")).toBeVisible();
  await expect(button("Remove tag meetings")).toBeVisible();
  await button("Save question").click();
  await page.getByRole("link", { name: "Add answer · " + title }).click();
  await tags.fill("focus");
  await page.getByRole("option", { name: /^focus/ }).click();
  await button("Save changes").click();
  await expect(
    page
      .locator(".question-list li")
      .filter({ hasText: title })
      .getByRole("button", { name: "Filter by focus" }),
  ).toBeVisible();
});

test.describe("Mobile tag suggestions", () => {
  test.use({ hasTouch: true, viewport: { width: 360, height: 700 }, colorScheme: "dark" });
  test("support taps and tolerate an unavailable directory", async ({ page, context }) => {
    await fixtures(context, false);
    await page.goto("/");
    const button = (name: string) => page.getByRole("button", { name, exact: true });
    await button("Menu").tap();
    await button("Questions").tap();
    await button("Browse tags").tap();
    await page.getByRole("textbox", { name: "Find a tag" }).fill("work");
    await page.getByRole("button", { name: /^#work · / }).tap();
    await expect(button("Remove filter work")).toBeVisible();
    await button("New question").tap();
    const tags = page.getByRole("combobox", { name: "Tags", exact: true });
    await tags.fill("err");
    await page.getByRole("option", { name: /^errands/ }).tap();
    await expect(button("Remove tag errands")).toBeVisible();
    await page.route("**/api/questions/tags?*", (route) => route.fulfill({ status: 503 }));
    await tags.fill("new-tag");
    await expect(page.getByRole("dialog").getByRole("alert")).toContainText("Tags unavailable");
    await tags.press("Enter");
    await expect(button("Remove tag new-tag")).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
      360,
    );
  });
});

test("question editor keeps the draft while a concurrent MCP change is reviewed", async ({
  page,
  context,
}) => {
  await fixtures(context, false);
  const sample = {
    id: "00000000-0000-4000-8000-000000000101",
    source: "web",
    question: "How do I plan my day?",
    answer: "Review tasks.",
    version: 1,
    tags: ["daily"],
    createdUtc: "2026-12-17T13:15:00Z",
    updatedUtc: "2026-12-17T13:15:00Z",
  };
  const draft = "Review tasks before scheduling meetings.";
  const current = "Review events as well.";
  await page.route("**/api/questions?*", (route) => route.fulfill({ json: pageOf([sample]) }));
  await page.route("**/api/questions/" + sample.id, (route) => {
    if (route.request().method() === "GET") return route.fulfill({ json: sample });
    expect(route.request().postDataJSON()).toEqual({
      question: sample.question,
      answer: draft,
      tags: sample.tags,
      version: sample.version,
    });
    if (sample.version === 1) {
      Object.assign(sample, { source: "mcp", answer: current, version: 2 });
      return route.fulfill({ status: 409, json: { errorCode: "revision_conflict" } });
    }
    Object.assign(sample, { source: "web", answer: draft, version: 3 });
    return route.fulfill({ json: true });
  });
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await page.goto("/");
  await button("Questions").click();
  await page.getByRole("link", { name: sample.question, exact: true }).click();
  await page.getByRole("link", { name: "Edit question" }).click();
  const editor = page.getByRole("textbox", { name: "Answer (optional)" });
  await editor.fill(draft);
  await button("Save changes").click();
  await expect(page.getByRole("article").getByText(current)).toBeVisible();
  await expect(page.getByRole("article").getByText("Updated via MCP")).toBeVisible();
  await expect(editor).toHaveValue(draft);
  await expect(button("Save changes")).toBeDisabled();
  await button("Keep my draft for this version").click();
  await button("Save changes").click();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Question details");
  await expect(page.getByRole("article")).toContainText(draft);
  expect(sample.version).toBe(3);
});

test("MCP permissions, key rotation and revocation work without Google", async ({
  context,
  page,
}) => {
  await fixtures(context, false);
  let keyId: string | null = null;
  let scopes: string[] = [];
  const defaults = ["planning:read", "activity:read"];
  const replacement = [...defaults, "activity:write", "knowledge:read", "knowledge:write"];
  const sample = "a".repeat(64);
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await page.route("**/api/mcp-access**", async (route) => {
    const req = route.request();
    if (req.method() === "GET")
      return route.fulfill({
        json: { enabled: keyId !== null, scopes, keyId, remoteEndpoint: null },
      });
    expect(req.headers()["x-csrf"]).toBe("unit-test");
    if (req.method() === "POST") {
      const draft = req.postDataJSON();
      expect(draft).toEqual({ expectedKeyId: keyId, scopes: keyId ? replacement : defaults });
      keyId = keyId ? "second" : "first";
      scopes = draft.scopes;
      return route.fulfill({ json: sample });
    }
    expect(req.method()).toBe("DELETE");
    expect(new URL(req.url()).searchParams.get("expectedKeyId")).toBe("second");
    keyId = null;
    scopes = [];
    return route.fulfill({ json: true });
  });
  await page.addInitScript(() => {
    let allowed = false;
    Object.defineProperty(navigator, "clipboard", {
      value: {
        writeText: async (value: string) => {
          if (!allowed) {
            allowed = true;
            throw new Error("blocked");
          }
          if (value !== "a".repeat(64)) throw new Error("unexpected clipboard content");
        },
      },
    });
  });
  await page.goto("/");
  await button("Settings").click();
  await button("MCP access").click();
  await expect(page.getByText("https://localhost:7443/api/mcp")).toBeVisible();
  await expect(page.getByText(/No tunnel configured/)).toBeVisible();
  const confirm = button("Confirm");
  await button("Generate key").click();
  await button("Cancel").click();
  expect(keyId).toBeNull();
  await button("Generate key").click();
  await confirm.click();
  const dialog = page.getByRole("dialog", { name: "Save your MCP key" });
  await expect(dialog).toBeVisible();
  const key = page.getByRole("textbox", { name: "MCP key" });
  await expect(key).toHaveCount(0);
  await button("Show key").click();
  await expect(key).toHaveValue(sample);
  await button("Hide key").click();
  await expect(key).toHaveCount(0);
  await button("Copy key").click();
  await expect(dialog).toContainText("Clipboard unavailable");
  await expect(key).toHaveValue(sample);
  await button("Done").click();
  await expect(dialog).toHaveCount(0);
  await expect(page.getByText("Active key · first")).toBeVisible();
  expect(
    await page.evaluate(() => JSON.stringify(localStorage) + JSON.stringify(sessionStorage)),
  ).not.toContain(sample);
  await page.getByRole("checkbox", { name: /Add details/ }).check();
  await page.getByRole("checkbox", { name: /Read questions/ }).check();
  await page.getByRole("checkbox", { name: /Create, edit and delete questions/ }).check();
  await button("Rotate key").click();
  await confirm.click();
  await expect(dialog).toBeVisible();
  await button("Copy key").click();
  await expect(dialog).toContainText("Copied to clipboard.");
  await expect(key).toHaveCount(0);
  await page.evaluate(() => window.dispatchEvent(new Event("pagehide")));
  await expect(dialog).toHaveCount(0);
  await expect(page.getByText("Active key · second")).toBeVisible();
  await button("Revoke key").click();
  await page.route(
    "**/api/mcp-access?expectedKeyId=second",
    (route) => route.fulfill({ status: 409 }),
    { times: 1 },
  );
  await confirm.click();
  await expect(page.getByRole("alert")).toContainText("Concurrent change");
  await expect(page.getByText("Active key · second")).toBeVisible();
  await button("Revoke key").click();
  await confirm.click();
  await expect(page.getByText("No active key")).toBeVisible();
});

test("global search opens questions by tag from any page", async ({ page, context }) => {
  await fixtures(context, false);
  await page.goto("/");
  await expect(page.getByRole("button", { name: "Questions", exact: true })).toBeVisible();
  for (const term of ["focus #wor", "#pla"]) {
    await page.keyboard.press("Control+k");
    const dialog = page.getByRole("dialog", { name: "Search" });
    const search = dialog.getByRole("combobox");
    await expect(search).toBeFocused();
    await search.fill(term);
    await expect(dialog.getByRole("option")).toHaveCount(1);
    await search.press("Enter");
    await expect(dialog).toHaveCount(0);
    const focus = term.startsWith("focus");
    await expect(
      page.getByRole("button", { name: "Remove filter " + (focus ? "work" : "planning") }),
    ).toBeVisible();
    await expect(page.locator(".question-list li")).toHaveCount(focus ? 1 : 2);
    expect(page.url()).not.toContain(term);
  }
});

test("Settings saves, downloads and uploads backups without changing data until confirmed", async ({
  page,
  context,
}, info) => {
  await fixtures(context, false);
  const { actions, backups } = await backupFixture(context);
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await page.goto("/");
  await button("Settings").click();
  await button("Backups").click();
  await expect(page.getByText(/No backups yet/)).toBeVisible();
  await button("Create backup").click();
  await expect(page.getByText("Manual")).toBeVisible();
  const downloading = page.waitForEvent("download");
  await button("Download").click();
  const saved = await downloading;
  expect(saved.suggestedFilename()).toBe(sampleFileName);
  const copy = info.outputPath(saved.suggestedFilename());
  await saved.saveAs(copy);
  expect(await readFile(copy)).toEqual(sampleArchive);
  const choosing = page.waitForEvent("filechooser");
  await button("Upload backup").click();
  await (await choosing).setFiles(copy);
  await expect(page.getByText(/Backup checked and uploaded/)).toBeVisible();
  expect(actions).toEqual(["/api/backups", "/api/backups/upload"]);
  const row = page.getByRole("listitem").filter({ hasText: /Uploaded/ });
  const start = row.getByRole("button", { name: "Restore" });
  await start.press("Enter");
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText("replaces your questions, answers, tags and activity");
  await expect(dialog).toContainText("Tags");
  const field = dialog.getByLabel("Type RESTORE to confirm");
  await expect(field).toBeFocused();
  const confirm = button("Restore database");
  await expect(confirm).toBeDisabled();
  await field.fill("restore");
  await expect(confirm).toBeDisabled();
  await field.press("Escape");
  await expect(start).toBeFocused();
  expect(actions).toHaveLength(2);
  await start.click();
  const id = backups[0].id;
  await field.fill("RESTORE");
  await confirm.click();
  await expect(dialog).toHaveCount(0);
  await expect(page.getByText(/Database restored/)).toBeVisible();
  await expect(page.getByText("Safety copy", { exact: true })).toBeVisible();
  expect(actions.slice(2)).toEqual(["/api/backups/" + id + "/restore"]);
  expect(
    await page.evaluate(() => JSON.stringify(localStorage) + JSON.stringify(sessionStorage)),
  ).not.toContain(id);
});

test("restore explains whether a copy includes settings regardless of its source", async ({
  page,
  context,
}, info) => {
  await fixtures(context, false);
  const { backups, actions } = await backupFixture(context, 3);
  const safety = backups.find((copy) => copy.source === "safety")!;
  safety.hasSettings = false;
  await page.setViewportSize({ width: 360, height: 800 });
  await page.emulateMedia({ colorScheme: "dark", reducedMotion: "reduce" });
  await page.goto("/#/settings/backups");
  for (const source of ["Manual", "Safety copy"]) {
    const row = page.getByRole("listitem").filter({ hasText: source });
    await row.getByRole("button", { name: "Restore" }).click();
    const dialog = page.getByRole("dialog", { name: "Restore database?" });
    const included = source === "Manual";
    await expect(
      dialog.getByText(included ? "Mail and OpenAI" : "Not included", { exact: true }),
    ).toBeVisible();
    await expect(dialog).toContainText(
      included
        ? "replaces your questions, answers, tags, activity, and mail and OpenAI settings"
        : "Your current mail and OpenAI settings stay unchanged.",
    );
    await expect(dialog.getByRole("button", { name: "Restore database" })).toBeDisabled();
    await page.evaluate(() => document.fonts.ready);
    await page.screenshot({
      path: info.outputPath(included ? "restore-mobile.png" : "restore-records-mobile.png"),
      animations: "disabled",
    });
    await dialog.getByRole("button", { name: "Cancel" }).click();
  }
  expect(actions).toEqual([]);
});

test("a member at the backup limit is warned before a restore and told which backup was deleted", async ({
  page,
  context,
}, info) => {
  await fixtures(context, false);
  const { backups, actions } = await backupFixture(context, 3, false, { limit: 3 });
  // The manual copy is the oldest, so it is the one being restored. The next oldest, the upload, is deleted instead.
  const restoring = backups.find((copy) => copy.source === "manual")!;
  const oldest = backups.find((copy) => copy.source === "upload")!;
  await page.goto("/#/settings/backups");
  const row = page.getByRole("listitem").filter({ hasText: "Manual" }).first();
  await row.getByRole("button", { name: "Restore" }).click();
  const dialog = page.getByRole("dialog", { name: "Restore database?" });
  await expect(dialog).toContainText("You have reached your backup limit");
  await expect(dialog).toContainText("deletes your oldest other backup");
  await expect(dialog).toContainText("The backup you are restoring is kept");
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("restore-limit.png"), animations: "disabled" });
  await dialog.getByLabel("Type RESTORE to confirm").fill("RESTORE");
  await dialog.getByRole("button", { name: "Restore database" }).click();
  await expect(dialog).toHaveCount(0);
  await expect(page.getByText(/Database restored/)).toBeVisible();
  await expect(
    page.getByText(/Your oldest backup, from .*, was deleted to make room\./),
  ).toBeVisible();
  expect(actions).toEqual(["/api/backups/" + restoring.id + "/restore"]);
  // The deleted copy is gone from the list and the one that was restored is still there.
  expect(backups.map((copy) => copy.id)).not.toContain(oldest.id);
  expect(backups.map((copy) => copy.id)).toContain(restoring.id);
});

for (const [name, member] of [
  ["a member below the limit", { limit: 3 }],
  ["the owner", undefined],
] as const) {
  test(`${name} gets no deletion warning before a restore`, async ({ page, context }) => {
    await fixtures(context, false);
    await backupFixture(context, 2, false, member);
    await page.goto("/#/settings/backups");
    await page
      .getByRole("listitem")
      .filter({ hasText: "Manual" })
      .first()
      .getByRole("button", { name: "Restore" })
      .click();
    const dialog = page.getByRole("dialog", { name: "Restore database?" });
    await expect(dialog).toBeVisible();
    await expect(dialog).not.toContainText("backup limit");
  });
}

test("Settings rejects invalid backup files and keeps restoration separate on narrow screens", async ({
  page,
  context,
}, info) => {
  await fixtures(context, false);
  const { actions } = await backupFixture(context, 11, true);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.emulateMedia({ colorScheme: "dark", reducedMotion: "reduce" });
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await page.goto("/");
  await page.goto("/#/settings/google");
  await button("Backups").click();
  await button("Next").click();
  await expect(page.getByText("Page 2")).toBeVisible();
  await expect(button("Next")).toBeDisabled();
  const file = page.getByLabel("Backup file");
  await file.setInputFiles({
    name: "other.json",
    mimeType: "application/json",
    buffer: sampleArchive,
  });
  await expect(page.getByRole("alert")).toContainText("Choose a non-empty");
  expect(actions).toHaveLength(0);
  await file.setInputFiles({
    name: sampleFileName,
    mimeType: "application/json",
    buffer: Buffer.from("{}"),
  });
  await expect(page.getByRole("alert")).toContainText("invalid or incompatible");
  await expect(page.getByText("private diagnostic")).toHaveCount(0);
  await button("Restore").click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toBeVisible();
  await page.evaluate(() => document.fonts.ready);
  expect(await dialog.evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
  await page.screenshot({ path: info.outputPath("restore.png") });
  await page.setViewportSize({ width: 720, height: 400 });
  await page.addStyleTag({ content: "html { font-size: 200% }" });
  await dialog.getByLabel("Type RESTORE to confirm").fill("RESTORE");
  await button("Restore database").scrollIntoViewIfNeeded();
  await expect(button("Restore database")).toBeInViewport();
  await button("Cancel").click();
  await expect(dialog).toHaveCount(0);
  expect(actions).toEqual(["/api/backups/upload"]);
});
