import { expect, test, type Request as BrowserRequest } from "@playwright/test";
import { demoCalendar } from "../dev/calendar";
import { fixtures } from "./fixtures";

test.beforeEach(async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T16:00:00Z"));
  const calendar = demoCalendar("2026-12-17");
  await page.route("**/api/planning/calendar**", async (route) => {
    const request = route.request();
    const response = await calendar(
      new Request(request.url(), { method: request.method(), body: request.postData() }),
    );
    return route.fulfill({ status: response.status, json: await response.json() });
  });
});

test("completing and reopening today's event leaves later occurrences open", async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 760 });
  const writes: BrowserRequest[] = [];
  page.on("request", (request) => {
    if (request.method() !== "GET" && request.url().includes("/api/planning/calendar"))
      writes.push(request);
  });
  await page.goto("/#/calendar/day/2026-12-17");
  const editor = page.getByRole("form", { name: "Google Calendar event" });
  const reviews = page.getByRole("link", { name: /^Weekly studio review/ });
  const edits = page.getByRole("link", { name: "Edit event · Weekly studio review" });
  const complete = editor.getByRole("button", { name: "Mark this occurrence done" });
  await edits.click();
  await editor.getByRole("button", { name: "Detailed" }).click();
  await editor.getByLabel("Location").fill("New address");
  await editor.getByRole("button", { name: "Simple" }).click();
  await expect(complete).toBeDisabled();
  await expect(editor).toContainText("Save or discard your edits");
  await page.keyboard.press("Escape");
  expect(writes).toHaveLength(0);

  await edits.click();
  expect(await editor.evaluate((form) => form.scrollWidth <= form.clientWidth)).toBe(true);
  await complete.click();
  await expect(editor).toHaveCount(0);
  await expect(page.getByRole("link", { name: /^Weekly studio review.*Completed/ })).toBeVisible();
  await page.getByRole("button", { name: "Next week" }).click();
  await expect(reviews).toHaveCount(1);
  await edits.first().click();
  await expect(editor.getByLabel("Date", { exact: true })).toHaveValue("2026-12-24");
  await expect(complete).toBeEnabled();
  await page.keyboard.press("Escape");

  await page.getByRole("button", { name: "Previous week" }).click();
  await page
    .getByRole("button", { name: /Show series/ })
    .first()
    .click();
  await page.reload();
  await expect(reviews).toHaveCount(3);
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByLabel("Event type").selectOption("recurring");
  await page.getByLabel("Event status").selectOption("open");
  await expect(reviews).toHaveCount(2);
  await page.getByLabel("Event status").selectOption("completed");
  await expect(reviews).toHaveCount(1);
  await edits.first().click();
  await expect(editor.getByText("Completed", { exact: true })).toBeVisible();
  await editor.getByRole("button", { name: "Reopen this occurrence" }).click();
  await expect(editor).toHaveCount(0);
  await expect(reviews).toHaveCount(0);
  await page.getByRole("button", { name: "Clear filters" }).click();
  await expect(page.locator(".day-panel").getByText("Completed", { exact: true })).toHaveCount(0);
  await expect(page).toHaveURL(/#\/calendar\/week\/2026-12-14$/);
  await expect(reviews).toHaveCount(1);
  expect(writes).toHaveLength(2);
  for (const [index, request] of writes.entries()) {
    expect(request.method()).toBe("PUT");
    expect(new URL(request.url()).pathname).toBe("/api/planning/calendar/brief/completion");
    expect(request.postDataJSON()).toEqual({ etag: expect.any(String), completed: index === 0 });
  }
  expect(writes[1].postDataJSON().etag).not.toBe(writes[0].postDataJSON().etag);
});

test("new and locked events have no completion action and stale changes stay unconfirmed", async ({
  page,
}) => {
  await page.route("**/api/planning/calendar/walk/completion", (route) =>
    route.fulfill({ status: 409, json: { errorCode: "revision_conflict" } }),
  );
  await page.goto("/#/calendar/day/2026-12-17");
  const dialog = page.getByRole("dialog");
  const action = /Mark .* done|Reopen/;
  await page.getByRole("button", { name: "Event", exact: true }).click();
  await expect(dialog.getByLabel("Title")).toBeVisible();
  await expect(dialog.getByRole("button", { name: action })).toHaveCount(0);
  await page.keyboard.press("Escape");
  await page.getByRole("link", { name: "Edit event · Waterfront walk" }).click();
  const editor = page.getByRole("form", { name: "Google Calendar event" });
  await editor.getByRole("button", { name: "Mark event done" }).click();
  await expect(editor.getByRole("alert")).toContainText("Concurrent change");
  await expect(editor.getByRole("button", { name: "Mark event done" })).toBeEnabled();
  await page.keyboard.press("Escape");
  await page.goto("/#/calendar/day/2026-12-19");
  const bookClub = page.getByRole("link", { name: /^Book club/ });
  await expect(bookClub).toBeVisible();
  await expect(page.getByRole("link", { name: "Edit event · Book club" })).toHaveCount(0);
  await bookClub.click();
  const record = page.getByRole("article");
  await expect(record).toContainText("Read-only");
  await expect(record.getByRole("button", { name: action })).toHaveCount(0);
  await expect(record.getByRole("link", { name: "Edit event" })).toHaveCount(0);
});
