import { test, expect } from "@playwright/test";
import { fixtures, lists } from "./fixtures";

test.beforeEach(async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T16:00:00Z"));
});

test("a task can repeat weekly with reminders, and stopping the repeat clears the rule", async ({
  page,
}) => {
  await page.addInitScript(() => localStorage.setItem("dbd.zone", "UTC"));
  await page.setViewportSize({ width: 375, height: 760 });
  await page.goto("/");
  await page.getByRole("button", { name: "New task", exact: true }).click();
  const editor = page.getByRole("dialog");
  await editor.getByLabel("Title").fill("Water the plants");
  await editor.getByRole("button", { name: "Detailed" }).click();

  await editor.getByRole("combobox", { name: "Repeat", exact: true }).selectOption("weekly");
  await editor.getByRole("button", { name: "Tuesday" }).click();
  await editor.getByRole("button", { name: "Thursday" }).click();
  await editor.getByLabel("Interval (weeks)").fill("2");
  await editor.getByLabel("Repeat ends").selectOption("count");
  await editor.getByRole("spinbutton", { name: "Number of tasks" }).fill("6");
  await editor.getByRole("button", { name: "Add reminder" }).click();
  await expect(editor.getByLabel("Reminder 1", { exact: true })).toHaveValue("2026-12-17T09:00");
  await editor.getByLabel("Reminder 1", { exact: true }).fill("2026-12-18T08:30");
  await editor.getByRole("button", { name: "Add reminder" }).click();
  await editor.getByLabel("Reminder 2", { exact: true }).fill("2026-12-17T20:00");
  await page.screenshot({ path: test.info().outputPath("repeat.png") });
  expect(await editor.evaluate((dialog) => dialog.scrollWidth <= dialog.clientWidth)).toBe(true);

  const created = page.waitForRequest(
    (request) =>
      request.method() === "POST" && request.url().endsWith("/api/planning/google-tasks"),
  );
  await editor.getByRole("button", { name: "Save", exact: true }).click();
  const body = (await created).postDataJSON();
  expect(body).toMatchObject({
    title: "Water the plants",
    recurrence: "RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=TU,TH;COUNT=6",
  });
  // The display zone is UTC here, so the local times are the instants.
  expect(body.reminders).toEqual([
    { atUtc: "2026-12-17T20:00:00Z" },
    { atUtc: "2026-12-18T08:30:00Z" },
  ]);

  await page.goto("/#/calendar/tasks");
  await page
    .getByRole("link", { name: /Water the plants/ })
    .first()
    .click();
  await expect(page.getByText("Repeats every 2 weeks on Tue, Thu, 6 times in all")).toBeVisible();
  await page.getByRole("link", { name: "Edit task", exact: true }).click();
  const form = page.getByRole("form", { name: "Task" });
  await form.getByRole("button", { name: "Detailed" }).click();
  await expect(form.getByRole("combobox", { name: "Repeat", exact: true })).toHaveValue("weekly");
  await expect(form.getByRole("button", { name: "Tuesday" })).toHaveAttribute(
    "aria-pressed",
    "true",
  );
  await expect(form.getByLabel("Reminder 2", { exact: true })).toHaveValue("2026-12-18T08:30");

  // Saving without a change to either leaves both out of the request.
  await form.getByLabel("Title").fill("Water the plants on the porch");
  const rename = page.waitForRequest(
    (request) =>
      request.method() === "PUT" && request.url().includes("/api/planning/google-tasks/"),
  );
  await form.getByRole("button", { name: "Save", exact: true }).click();
  const renamed = (await rename).postDataJSON();
  expect(renamed).not.toHaveProperty("recurrence");
  expect(renamed).not.toHaveProperty("reminders");

  await page.getByRole("link", { name: "Edit task", exact: true }).click();
  await form.getByRole("button", { name: "Detailed" }).click();
  await form.getByRole("combobox", { name: "Repeat", exact: true }).selectOption("none");
  await form.getByRole("button", { name: "Remove reminder 1" }).click();
  await form.getByRole("button", { name: "Remove reminder 1" }).click();
  const stop = page.waitForRequest(
    (request) =>
      request.method() === "PUT" && request.url().includes("/api/planning/google-tasks/"),
  );
  await form.getByRole("button", { name: "Save", exact: true }).click();
  const stopped = (await stop).postDataJSON();
  expect(stopped).toMatchObject({ recurrence: "none", reminders: [] });
});

test("a repeating task needs a date, no deadline and stays saveable only when valid", async ({
  page,
}) => {
  await page.goto("/");
  await page.getByRole("button", { name: "New task", exact: true }).click();
  const editor = page.getByRole("dialog");
  await editor.getByLabel("Title").fill("Pay rent");
  await editor.getByRole("button", { name: "Detailed" }).click();
  await editor.getByRole("combobox", { name: "Repeat", exact: true }).selectOption("monthly");
  const save = editor.getByRole("button", { name: "Save", exact: true });
  await expect(save).toBeEnabled();

  await editor.getByLabel("Scheduled date").fill("");
  await expect(editor.getByRole("alert")).toHaveText("A repeating task needs a scheduled date.");
  await expect(save).toBeDisabled();
  await editor.getByLabel("Scheduled date").fill("2026-12-20");
  await editor.getByLabel("Deadline", { exact: true }).fill("2026-12-30");
  await expect(editor.getByRole("alert")).toHaveText("A repeating task cannot have a deadline.");
  await expect(save).toBeDisabled();
  await editor.getByLabel("Deadline", { exact: true }).fill("");
  await expect(save).toBeEnabled();

  await editor.getByLabel("Repeat ends").selectOption("until");
  await editor.getByLabel("Last date (inclusive)").fill("2026-12-01");
  await expect(editor.getByRole("alert")).toHaveText(
    "The last date comes before the scheduled date.",
  );
  await expect(save).toBeDisabled();
  await editor.getByLabel("Last date (inclusive)").fill("2027-06-20");
  await expect(save).toBeEnabled();
  await editor.getByRole("button", { name: "Simple" }).click();
  await expect(editor.getByText(/Repeats every month until 2027-06-20/)).toBeVisible();
});

test("a repeat rule the form cannot show is kept until another schedule is chosen", async ({
  page,
}) => {
  await page.goto("/");
  await page.getByRole("button", { name: "New task", exact: true }).click();
  await page.getByRole("dialog").getByLabel("Title").fill("Team meeting");
  await page.getByRole("dialog").getByRole("button", { name: "Save", exact: true }).click();
  await page.route("**/api/planning/google-tasks", async (route) => {
    if (route.request().method() !== "GET") return route.fallback();
    const tasks = [
      {
        id: "task-0",
        etag: '"1"',
        listId: "demo",
        title: "Team meeting",
        description: "",
        dueDate: "2026-12-17",
        completed: false,
        readOnly: false,
        links: [],
        recurrence: "RRULE:FREQ=MONTHLY;BYDAY=2TU",
      },
    ];
    return route.fulfill({ json: { connected: true, lists, tasks } });
  });
  await page.goto("/#/calendar/tasks");
  await page
    .getByRole("link", { name: /Team meeting/ })
    .first()
    .click();
  await expect(page.getByText("Repeats on a custom schedule")).toBeVisible();
  await page.getByRole("link", { name: "Edit task", exact: true }).click();
  const form = page.getByRole("form", { name: "Task" });
  await form.getByRole("button", { name: "Detailed" }).click();
  const repeat = form.getByRole("combobox", { name: "Repeat", exact: true });
  await expect(repeat).toHaveValue("custom");
  await expect(form.getByText(/RRULE:FREQ=MONTHLY;BYDAY=2TU/)).toBeVisible();
  const keep = page.waitForRequest(
    (request) =>
      request.method() === "PUT" && request.url().includes("/api/planning/google-tasks/"),
  );
  await form.getByLabel("Title").fill("Team meeting, room 4");
  await form.getByRole("button", { name: "Save", exact: true }).click();
  expect((await keep).postDataJSON()).not.toHaveProperty("recurrence");
});

test("a task reminder that falls due is announced once and never for a completed task", async ({
  page,
}) => {
  const task = (id: string, title: string, atUtc: string, completed = false) => ({
    id,
    etag: '"1"',
    listId: "demo",
    title,
    description: "",
    dueDate: "2026-12-17",
    completed,
    readOnly: false,
    links: [],
    reminders: [{ atUtc }],
  });
  await page.route("**/api/planning/google-tasks", (route) =>
    route.request().method() === "GET"
      ? route.fulfill({
          json: {
            connected: true,
            lists,
            tasks: [
              task("a", "Call the dentist", "2026-12-17T15:00:00Z"),
              task("b", "Already done", "2026-12-17T15:30:00Z", true),
              task("c", "Later today", "2026-12-17T20:00:00Z"),
              task("d", "Long ago", "2026-12-15T15:00:00Z"),
            ],
          },
        })
      : route.fallback(),
  );
  await page.goto("/");
  const toast = page.locator("[data-sonner-toast]", { hasText: "Reminder: Call the dentist" });
  await expect(toast).toBeVisible();
  await expect(page.getByText("Reminder: Already done")).toHaveCount(0);
  await expect(page.getByText("Reminder: Later today")).toHaveCount(0);
  await expect(page.getByText("Reminder: Long ago")).toHaveCount(0);
  await toast.getByRole("button", { name: "Open" }).click();
  await expect(page).toHaveURL(/#\/calendar\/.*a/);
  await page.reload();
  await page.waitForTimeout(500);
  await expect(page.getByText("Reminder: Call the dentist")).toHaveCount(0);
});
