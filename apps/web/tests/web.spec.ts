import { readFile } from "node:fs/promises";
import { backupFixture, sampleArchive, sampleFileName } from "./backup-fixture";
import { demoQuestions } from "../dev/questions";
import { demoActivity } from "../dev/activity";
import { test, expect, type BrowserContext, type Page } from "@playwright/test";
import type { TaskRecord } from "../src/shared/types/contracts";

const lists = [
  { id: "demo", title: "Workshop" },
  { id: "books", title: "Reading" },
];
const sentinel = "Prepare review <script>oops()</script>";
const signIn = (page: Page) => page.getByRole("button", { name: "Sign in with Google" });
async function fixtures(context: BrowserContext, connected = true, configured = true) {
  const questions = demoQuestions("2026-12-17");
  const activity = demoActivity("2026-12-17");
  const items: TaskRecord[] = [];
  const csrf = "unit-test";
  // Respond entirely in the test context. No Google API or sign-in request leaves the browser.
  await context.route("https://accounts.google.com/**", (route) => {
    const url = new URL(route.request().url());
    const callback = url.searchParams.get("redirect_uri");
    if (!callback || !callback.endsWith("/api/session/google/callback")) return route.abort();
    return route.fulfill({
      contentType: "text/html",
      body: '<a href="' + callback + '?code=demo&state=fixture">Continue as demo owner</a>',
    });
  });
  await context.route("**/api/**", async (route) => {
    const req = route.request();
    const { pathname: path, origin } = new URL(req.url());
    const ok = (json: unknown) => route.fulfill({ json });
    if (req.method() !== "GET" && req.headers()["x-csrf"] !== csrf)
      return route.fulfill({ status: 403 });
    if (path === "/api/session")
      return ok({
        connected,
        configured,
        email: connected ? "owner@example.invalid" : null,
        csrf,
      });
    if (path === "/api/session/google") {
      if (req.method() === "DELETE") {
        connected = false;
        return ok(true);
      }
      expect(req.method()).toBe("POST");
      expect(req.postDataJSON()).toEqual(
        configured ? {} : { clientId: "synthetic", clientSecret: "fixture-only" },
      );
      const query = new URLSearchParams({
        redirect_uri: origin + "/api/session/google/callback",
        state: "fixture",
      });
      return ok("https://accounts.google.com/o/oauth2/v2/auth?" + query);
    }
    if (path === "/api/session/google/callback") {
      connected = true;
      configured = true;
      // WebKit cannot fulfil an intercepted request with a 302.
      return route.fulfill({
        contentType: "text/html",
        body: '<meta http-equiv="refresh" content="0; url=/?google=connected">',
      });
    }
    if (path === "/api/mcp-access" && req.method() === "GET")
      return ok({
        enabled: false,
        keyId: null,
        remoteEndpoint: "https://example.invalid",
        scopes: [],
      });
    if (path === "/api/activity" || path.startsWith("/api/questions")) {
      const handler = path === "/api/activity" ? activity : questions;
      const response = await handler(
        new Request(req.url(), { method: req.method(), body: req.postData() }),
      );
      return route.fulfill({ status: response.status, json: await response.json() });
    }
    if (path === "/api/planning/calendar") return ok({ connected, events: [] });
    if (path.startsWith("/api/planning/google-tasks")) {
      if (req.method() === "GET")
        return ok({ connected, lists: connected ? lists : [], tasks: connected ? items : [] });
      if (req.method() === "POST") {
        const id = "task-" + items.length;
        items.push({ ...req.postDataJSON(), id, etag: '"1"', readOnly: false });
        return ok(id);
      }
      const index = items.findIndex((task) => task.id === path.split("/").at(-1));
      const item = items[index];
      if (req.method() === "DELETE") {
        expect(req.headers()["if-match"]).toBe(item.etag);
        expect(new URL(req.url()).searchParams.get("listId")).toBe(item.listId);
        items.splice(index, 1);
        return ok(true);
      }
      const body = req.postDataJSON();
      expect(body.etag).toBe(item.etag);
      items[index] = {
        ...item,
        ...body,
        etag: JSON.stringify(String(Number(JSON.parse(item.etag)) + 1)),
      };
      return ok(item.id);
    }
    if (path === "/api/automation/routines")
      return ok([
        {
          id: "routine-test",
          name: "Plan my day",
          kind: "plan",
          zone: "America/Vancouver",
          cron: "0 8 * * *",
          paused: true,
          version: 1,
          nextUtc: [],
        },
      ]);
    return ok([]);
  });
}
for (const width of [360, 768, 1440]) {
  test("local workspace and Google settings " + width, async ({ context, page }, info) => {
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
      await page.screenshot({
        path: info.outputPath(name + ".png"),
        fullPage: true,
      });
    };
    await page.goto("/");
    await expect(page.getByRole("heading", { name: "Plan your day with Google" })).toBeVisible();
    await expect(signIn(page)).toHaveCount(0);
    await expect(page.getByRole("textbox")).toHaveCount(0);
    await expect(page.locator("html")).toHaveAttribute("lang", "en-CA");
    await shot("start");
    await page.getByRole("button", { name: "Open Google settings" }).click();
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
    await shot("welcome");
    await input.fill(sentinel);
    await input.press("Enter");
    const title = page.getByText(sentinel, { exact: true });
    await expect(title).toBeVisible();
    await expect(input).toBeFocused();
    await shot("today");
    await page.locator(".title").focus();
    await page.keyboard.press("Enter");
    await expect(page.getByRole("dialog")).toBeVisible();
    await shot("editor");
    await page.keyboard.press("Escape");
    await expect(page.getByRole("dialog")).toHaveCount(0);
    await expect(page.locator(".title")).toBeFocused();
    await page.keyboard.press("Control+k");
    await expect(page.getByRole("dialog").getByRole("combobox")).toBeFocused();
    await page.keyboard.press("Escape");
    expect(
      await page.evaluate(() => JSON.stringify(localStorage) + JSON.stringify(sessionStorage)),
    ).not.toContain("Prepare review");
    async function go(name: string) {
      if (width <= 860) await page.getByRole("button", { name: "Menu", exact: true }).click();
      await page
        .getByRole("navigation", { name: "Workspace" })
        .getByRole("button", { name, exact: true })
        .click();
    }
    await go("Calendar");
    await shot("calendar");
    await go("Routines");
    await expect(page.getByText("Plan my day")).toBeVisible();
    await shot("routine");
    await go("Activity");
    await expect(page.getByText("Move the workshop to Friday morning.")).toBeVisible();
    await shot("activity");
    await go("Questions");
    await expect(page.getByText("Updated via MCP", { exact: true })).toBeVisible();
    await expect(page.getByText("Saved", { exact: true })).toHaveCount(0, { timeout: 7500 });
    await shot("questions");
    if (width === 360) {
      await page.getByRole("button", { name: "Browse tags" }).click();
      await page
        .getByRole("region", { name: "Browse by tag" })
        .getByRole("option", { name: /^work/ })
        .click();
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
    await shot("mcp");
    await backupFixture(context, 3);
    await page.getByRole("button", { name: "Backups", exact: true }).click();
    await expect(page.getByText("Safety copy", { exact: true })).toBeVisible();
    await shot("backups");
    await go("Today");
    await expect(title).toBeVisible();
    expect(errors).toEqual([]);
  });
}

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
  await settings.click();
  const light = await background();
  await dark.check();
  const night = await background();
  expect(night).not.toBe(light);
  await page.reload();
  await settings.click();
  await expect(dark).toBeChecked();
  await page.getByRole("button", { name: "Preferences" }).click();
  await expect(page.getByRole("heading", { name: "Dates and times" })).toBeVisible();
  expect(await background()).toBe(night);
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("settings-dark.png"), fullPage: true });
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
  await expect(menu).toHaveAttribute("aria-expanded", "true");
  await page.keyboard.press("Tab");
  await page.keyboard.press("Escape");
  await expect(menu).toBeFocused();
  await expect(menu).toHaveAttribute("aria-expanded", "false");
  await menu.press("Enter");
  await page.getByRole("button", { name: "Calendar", exact: true }).press("Enter");
  await expect(page.getByRole("main")).toBeFocused();
  const view = page.getByRole("navigation", { name: "Calendar view" });
  await view.getByRole("button", { name: "Week" }).press("Enter");
  await expect(page.getByRole("button", { name: "New event", exact: true })).toHaveCount(7);
  await page.setViewportSize({ width: 812, height: 375 });
  await view.getByRole("button", { name: "Day", exact: true }).press("Enter");
  await page.getByRole("button", { name: "New event", exact: true }).press("Enter");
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
  await page.getByRole("button", { name: /Complete or reopen/ }).click();
  await expect(page.getByText("Appointment", { exact: true })).toHaveCount(0);
  await page.getByRole("button", { name: "Undo", exact: true }).click();
  await page.getByText("Appointment", { exact: true }).click();
  await page.getByLabel("Description").fill("DBD-SYNTHETIC journal");
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(page.getByRole("dialog")).toHaveCount(0);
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
  await page.getByRole("button", { name: "Tasks", exact: true }).click();
  await page.getByLabel("List", { exact: true }).selectOption("books");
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
  });
  await page.getByText("Select a chapter").click();
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByRole("combobox", { name: "List", exact: true })).toBeDisabled();
  await dialog.getByLabel("Title").fill("Read chapter one");
  await dialog.getByRole("button", { name: "Save", exact: true }).click();
  await page.getByText("Read chapter one").click();
  await dialog.getByRole("button", { name: "Delete", exact: true }).click();
  await expect(dialog.getByRole("alert")).toContainText("Google Tasks");
  await dialog.getByRole("button", { name: "Confirm deletion" }).click();
  await expect(page.getByText("Read chapter one")).toHaveCount(0);
  await expect(page.getByText("Change filters to see other results.")).toBeVisible();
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
  await page.goto("/");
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

test("a routine preview follows the edited schedule and resets on changes", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await page.route("**/api/automation/preview", (route) =>
    route.fulfill({
      json: [21, 22, 23, 24, 25].map((day) => `2026-12-${day}T17:30:00Z`),
    }),
  );
  await page.goto("/");
  await page.getByRole("button", { name: "Routines", exact: true }).click();
  const edit = page.getByRole("button", { name: "Edit", exact: true });
  await edit.press("Enter");
  const dialog = page.getByRole("dialog", { name: "Schedule routine" });
  await expect(dialog.getByRole("textbox", { name: "Name", exact: true })).toBeFocused();
  await dialog.getByRole("combobox", { name: "Repeat" }).selectOption("1-5");
  const time = dialog.getByLabel("Time", { exact: true });
  await time.fill("09:30");
  const preview = page.waitForRequest("**/api/automation/preview");
  await dialog.getByRole("button", { name: "Preview next five times" }).click();
  expect((await preview).postDataJSON()).toEqual({
    cron: "30 9 * * 1-5",
    zone: "America/Vancouver",
  });
  await expect(dialog.getByRole("listitem")).toHaveCount(5);
  await time.fill("10:00");
  await expect(dialog.getByRole("listitem")).toHaveCount(0);
  await page.keyboard.press("Escape");
  await expect(edit).toBeFocused();
});

test("run history combines private search with failure filtering", async ({ context, page }) => {
  await fixtures(context);
  const base = {
    routineId: "routine-test",
    scheduledUtc: "2026-12-17T16:00:00Z",
    finishedUtc: null,
  };
  await page.route("**/api/automation/runs", (route) =>
    route.fulfill({
      json: [
        {
          ...base,
          id: "review-001",
          status: "failed",
          summary: "Move the workshop to Friday",
        },
        {
          ...base,
          id: "simulation-002",
          status: "completed",
          summary: "Simulation · No conflicts",
        },
      ],
    }),
  );
  await page.goto("/");
  await page.getByRole("button", { name: "Runs", exact: true }).click();
  const rows = page.getByRole("list", { name: "Run history" }).getByRole("listitem");
  await expect(rows).toHaveCount(2);
  const filter = page.getByRole("textbox", { name: "Filter runs" });
  await filter.fill("Workshop");
  await expect(rows).toHaveCount(1);
  await expect(rows).toContainText("review-001");
  await page.getByRole("button", { name: "Failures" }).click();
  await filter.fill("simulation-002");
  await expect(page.getByText("No runs match these filters.")).toBeVisible();
  await page.getByRole("button", { name: "Failures" }).click();
  await expect(rows).toContainText("No conflicts");
  expect(page.url()).not.toContain("simulation-002");
  await page.getByRole("button", { name: "Clear (1)" }).click();
  await expect(rows).toHaveCount(2);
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
  await page.getByRole("button", { name: "Tasks", exact: true }).click();
  const pager = page.getByRole("navigation", { name: "Pagination" });
  await expect(pager).toContainText("Page 1 of 2");
  await pager.getByRole("button", { name: "Next" }).click();
  await expect(page.getByText("Reading log 26", { exact: true })).toBeVisible();
  await expect(pager).toContainText("Page 2 of 2");
  await page.getByRole("textbox", { name: "Filter" }).fill("Reading log 15");
  await expect(pager).toHaveCount(0);
  await expect(page.getByText("Reading log 15", { exact: true })).toBeVisible();
  await page.getByRole("button", { name: "Clear (1)" }).click();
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
  const editor = page.getByRole("dialog");
  await editor.getByLabel("Title").fill("Concert");
  await editor.getByRole("button", { name: "Save to Google Calendar" }).click();
  await expect(page.getByText("Concert", { exact: true })).toBeVisible();
  await page.keyboard.press("Control+k");
  await editor.getByRole("combobox").fill("concert");
  await editor.getByText("Concert", { exact: true }).click();
  await editor.getByLabel("Title").fill("Concert rehearsal");
  await editor.getByRole("button", { name: "Save to Google Calendar" }).click();
  await expect(page.getByText("Concert rehearsal", { exact: true })).toBeVisible();
  await page.getByRole("button", { name: "Calendar", exact: true }).click();
  await page.getByText("Concert rehearsal", { exact: true }).click();
  await editor.getByRole("button", { name: "Delete", exact: true }).click();
  expect(writes).toEqual(["POST", "PUT"]);
  await editor.getByRole("button", { name: "Confirm deletion" }).click();
  await expect(page.getByText("No events in this period")).toBeVisible();
  expect(writes).toEqual(["POST", "PUT", "DELETE"]);
  expect(taskWrites).toBe(0);
  expect(ranges).toContain("2026-12-17/2026-12-18");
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
  await page.getByLabel("Action", { exact: true }).selectOption("event_create");
  await page.getByLabel("Source", { exact: true }).selectOption("mcp");
  await page.getByLabel("Status", { exact: true }).selectOption("failed");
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
    return route.fulfill({ json: rows.slice(first, first + count) });
  });
  await page.goto("/");
  await page.getByRole("button", { name: "Activity", exact: true }).click();
  const pages = page.getByRole("navigation", { name: "Activity pages" });
  await pages.getByRole("button", { name: "Next" }).click();
  await expect(page.getByText("Workshop 26")).toBeVisible();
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
  await page.getByRole("button", { name: "Open Google settings" }).click();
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
  await expect(page.getByRole("heading", { name: "Plan your day with Google" })).toBeVisible();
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
  const input = (name: string) => page.getByLabel(name, { exact: true });
  await button("Questions").click();
  const title = "Which days are good for a workshop?";
  const answer = "Allow <b>Tuesday</b> afternoons only.";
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
  await expect(button(title)).toBeVisible();
  const directory = page.getByRole("region", { name: "Browse by tag" });
  await expect(directory.getByRole("option", { name: /^work\s*4$/ })).toBeVisible();
  await input("Find a tag").fill("STUD");
  await expect(directory.getByRole("option")).toHaveCount(1);
  await directory.getByRole("option").click();
  await button("Unanswered").click();
  await expect(page.locator(".question-list li")).toHaveCount(1);
  await button(title).press("Enter");
  await button("Add answer").click();
  await expect(input("Answer (optional)")).toBeFocused();
  await input("Answer (optional)").fill(answer);
  await button("Save changes").click();
  await expect(page.getByText("No matching questions")).toBeVisible();
  await button("Clear filters").click();
  await input("Search questions and answers").fill("Tuesday");
  await expect(page.locator(".question-list li")).toHaveCount(1);
  await expect(page.getByText(answer, { exact: true })).toBeVisible();
  await button("Filter by studio").click();
  await expect(button("Remove filter studio")).toBeVisible();
  await button(title).press("Enter");
  await expect(page.getByRole("dialog").getByText(answer, { exact: true })).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(button(title)).toBeFocused();
  await button(title).click();
  await button("Delete").click();
  await button("Cancel").click();
  await expect(page.getByRole("dialog")).toContainText(answer);
  await button("Delete").click();
  await button("Delete question").click();
  await expect(button(title)).toHaveCount(0);
  await expect(directory.getByText("No tags found.")).toBeVisible();
  expect(
    await page.evaluate(() => JSON.stringify(localStorage) + JSON.stringify(sessionStorage)),
  ).not.toContain("Tuesday");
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
  const directory = lookup("Find a tag");
  await directory.fill("#PlAn");
  const planning = page.getByRole("option", { name: /^planning\s*2$/ });
  await expect(planning).toBeVisible();
  await directory.press("ArrowDown");
  await expect(directory).toHaveAttribute(
    "aria-activedescendant",
    (await planning.getAttribute("id")) as string,
  );
  await directory.press("Enter");
  await expect(button("Remove filter planning")).toBeVisible();
  await expect(planning).toHaveAttribute("aria-selected", "true");
  await expect(page.locator(".question-list li")).toHaveCount(2);
  await directory.press("Escape");
  await expect(directory).toHaveValue("");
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
  await button(title).click();
  await button("Add answer").click();
  await tags.fill("focus");
  await dialog.getByRole("option", { name: /^focus/ }).click();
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
    await page.getByRole("combobox", { name: "Find a tag" }).fill("work");
    await page.getByRole("option", { name: /^work/ }).tap();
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
    id: "local",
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
  await page.route("**/api/questions?*", (route) =>
    route.fulfill({ json: { items: [sample], hasMore: false } }),
  );
  await page.route("**/api/questions/local", (route) => {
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
  await button(sample.question).click();
  await button("Edit question").click();
  const editor = page.getByRole("textbox", { name: "Answer (optional)" });
  await editor.fill(draft);
  await button("Save changes").click();
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByText(current)).toBeVisible();
  await expect(dialog.getByText("Updated via MCP")).toBeVisible();
  await expect(editor).toHaveValue(draft);
  await expect(button("Save changes")).toBeDisabled();
  await button("Keep my draft for this version").click();
  await button("Save changes").click();
  await expect(dialog).toHaveCount(0);
  await expect(button(sample.question)).toContainText(draft);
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

test("workspace search opens questions by tag from any page", async ({ page, context }) => {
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
  await expect(dialog).toContainText("pauses routines and cancels queued runs");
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
  await button("Open Google settings").click();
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
