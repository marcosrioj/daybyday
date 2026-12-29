import { expect, test } from "@playwright/test";
import { fixtures, openAiStatus } from "./fixtures";
import type { MailStatus } from "../src/shared/types/contracts";

function mailStatus(): MailStatus {
  return {
    connected: true,
    provider: "google",
    email: "sam@example.invalid",
    pushConfigured: true,
    watching: false,
    watchExpiresUtc: null,
    triageEnabled: false,
    taskListId: null,
    zone: "America/Vancouver",
    lastSyncUtc: null,
    lastChecked: 0,
    lastSkipped: 0,
    lastIgnored: 0,
    lastCreated: 0,
    lastFailed: 0,
    lastError: null,
    failures: [],
    canModify: false,
  };
}

test("mail settings keep an unsaved draft through a failed refresh and retry", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await page.clock.install();
  const status = mailStatus();
  let unavailable = false;
  await page.route("**/api/mail", (route) =>
    unavailable ? route.fulfill({ status: 503 }) : route.fulfill({ json: status }),
  );
  await page.goto("/#/settings/mail");
  const sorting = page.getByLabel(/Create tasks and events from relevant email/);
  const save = page.getByRole("button", { name: "Save mail settings" });
  await expect(sorting).not.toBeChecked();
  await sorting.check();
  await page.getByRole("combobox", { name: "Task list", exact: true }).click();
  await page.getByRole("option", { name: "Workshop", exact: true }).click();
  await expect(save).toBeEnabled();
  unavailable = true;
  await page.clock.fastForward(31_000);
  const retry = page.getByRole("button", { name: "Retry" });
  await expect(retry).toBeVisible();
  await expect(sorting).toBeChecked();
  await expect(save).toBeDisabled();
  unavailable = false;
  await retry.click();
  await expect(retry).toHaveCount(0);
  await expect(save).toBeEnabled();
  await expect(sorting).toBeChecked();
});

test("mail settings save how mail is sorted and stop notifications only after review", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const writes: { method: string; path: string; body?: unknown }[] = [];
  const status = mailStatus();
  await page.route(/\/api\/mail(?:\/(?:settings|watch))?$/, async (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname;
    if (request.method() === "GET") return route.fulfill({ json: status });
    expect(request.headers()["x-csrf"]).toBe("unit-test");
    const body = request.postData() ? request.postDataJSON() : undefined;
    writes.push({ method: request.method(), path, body });
    if (path === "/api/mail/settings") Object.assign(status, body);
    if (path === "/api/mail/watch") {
      status.watching = request.method() === "POST";
      status.watchExpiresUtc = status.watching ? "2026-12-24T20:00:00Z" : null;
      status.lastSyncUtc = status.watching ? "2026-12-18T20:00:00Z" : status.lastSyncUtc;
      status.lastError = status.watching ? "history_expired" : null;
    }
    return route.fulfill({ json: true });
  });
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await page.goto("/#/settings/mail");
  const mailbox = page.getByRole("region", { name: "Mailbox" });
  await expect(mailbox.getByText("sam@example.invalid")).toBeVisible();
  await expect(mailbox.getByText(/Organizing mail is not allowed/)).toBeVisible();
  // The notification channel belongs to the installation, so there is nothing about it to fill in here.
  await expect(page.getByLabel(/topic|subscription|service account/i)).toHaveCount(0);

  await page.getByLabel(/Create tasks and events from relevant email/).check();
  await expect(page.getByText("Choose a task list to create tasks from email.")).toBeVisible();
  await expect(button("Save mail settings")).toBeDisabled();
  await page.getByRole("combobox", { name: "Task list", exact: true }).click();
  await page.getByRole("option", { name: "Workshop", exact: true }).click();
  await button("Save mail settings").click();
  await expect.poll(() => writes.length).toBe(1);
  expect(writes[0]).toEqual({
    method: "PUT",
    path: "/api/mail/settings",
    body: {
      triageEnabled: true,
      taskListId: "demo",
      zone: "America/Vancouver",
    },
  });

  await button("Start notifications").click();
  await expect(page.getByText("Receiving", { exact: true })).toBeVisible();
  const skipped = page.getByRole("alert").filter({ hasText: "Some messages were skipped" });
  await expect(skipped).toContainText("The mailbox no longer had the earlier changes");
  await expect(skipped.getByRole("link")).toHaveCount(0);
  await button("Stop notifications").click();
  await expect(page).toHaveURL(/#\/settings\/mail\/stop$/);
  const review = page.getByRole("dialog", { name: "Stop notifications" });
  await page.goBack();
  await expect(review).toHaveCount(0);
  await page.goForward();
  await review.getByRole("button", { name: "Confirm" }).click();
  await expect(page.getByText("Stopped", { exact: true })).toBeVisible();
  expect(writes.map(({ method, path }) => method + " " + path)).toEqual([
    "PUT /api/mail/settings",
    "POST /api/mail/watch",
    "DELETE /api/mail/watch",
  ]);
});

test("mail settings explain failures with an action and link each message to the mailbox", async ({
  page,
  context,
}) => {
  await fixtures(context, { role: "admin" });
  const status: MailStatus = {
    connected: true,
    provider: "google",
    email: "sam@example.invalid",
    pushConfigured: true,
    watching: true,
    watchExpiresUtc: "2026-12-24T20:00:00Z",
    triageEnabled: true,
    taskListId: "demo",
    zone: "America/Vancouver",
    lastSyncUtc: "2026-12-18T20:00:00Z",
    lastChecked: 4,
    lastSkipped: 1,
    lastIgnored: 1,
    lastCreated: 0,
    lastFailed: 2,
    lastError: "openai_quota",
    failures: [
      { messageId: "sample-message-2", failedUtc: "2026-12-18T20:00:00Z", code: "openai_quota" },
      { messageId: "sample-message-1", failedUtc: "2026-12-18T19:00:00Z", code: "openai_timeout" },
    ],
    canModify: true,
  };
  await page.route("**/api/mail", (route) => route.fulfill({ json: status }));
  await page.goto("/#/settings/mail");
  await expect(page.getByText(/never deleted permanently/)).toBeVisible();
  const review = page.getByRole("region", { name: "Notifications" });
  for (const [label, count] of [
    ["Messages reviewed", "4"],
    ["Skipped by filters", "1"],
    ["Ignored by OpenAI", "1"],
    ["Records created", "0"],
    ["Failed", "2"],
  ]) {
    const row = review.locator("dl > div").filter({ hasText: new RegExp(`^${label}`) });
    await expect(row.locator("dd")).toHaveText(count);
  }
  await expect(review.getByText(/mail from your own address/)).toBeVisible();
  const card = page.getByRole("alert").filter({ hasText: "OpenAI credit or limit reached" });
  await expect(card).toContainText("The OpenAI account has no credit left");
  await expect(card.getByRole("link", { name: "Check OpenAI usage" })).toHaveAttribute(
    "href",
    "https://platform.openai.com/usage",
  );
  await expect(card.getByText("openai_quota", { exact: true })).toBeVisible();

  const failures = page.getByRole("list", { name: "Recent failures" });
  await expect(failures.getByRole("listitem")).toHaveCount(2);
  await expect(failures.getByRole("listitem").first()).toContainText(
    "OpenAI credit or limit reached",
  );
  await expect(failures.getByRole("listitem").last()).toContainText("OpenAI took too long");
  await expect(failures.getByRole("link", { name: "Open message" }).first()).toHaveAttribute(
    "href",
    "https://mail.google.com/mail/?authuser=sam%40example.invalid#all/sample-message-2",
  );

  status.lastError = "openai_timeout";
  await page.route("**/api/openai", (route) => route.fulfill({ json: openAiStatus() }));
  await page.reload();
  await page
    .getByRole("alert")
    .filter({ hasText: "OpenAI took too long" })
    .getByRole("button", { name: "Open OpenAI status" })
    .click();
  await expect(page).toHaveURL(/#\/admin\/openai$/);
  await expect(page.getByRole("region", { name: "OpenAI connection" })).toBeVisible();
});

test("the OpenAI status only reports the host's key and offers no way to type one", async ({
  page,
  context,
}) => {
  await fixtures(context, { role: "admin" });
  const writes: string[] = [];
  let status = openAiStatus();
  await page.route("**/api/openai**", (route) => {
    if (route.request().method() !== "GET") writes.push(route.request().method());
    return route.fulfill({ json: status });
  });
  await page.route("**/api/admin/variables", (route) => route.fulfill({ json: { items: [] } }));
  await page.goto("/#/admin/openai");
  const panel = page.getByRole("region", { name: "OpenAI connection" });
  await expect(panel.getByText("Not ready")).toHaveCount(3);
  // Email and text messages lack the same key, which is said once.
  await expect(panel.getByRole("alert")).toContainText("OpenAI is not set up on this host");
  await expect(panel).toContainText("ENV_OPENAI_API_KEY");
  await expect(panel.getByRole("textbox")).toHaveCount(0);
  await expect(page.getByRole("link", { name: "API keys" })).toBeVisible();

  status = openAiStatus(true);
  await page.reload();
  await expect(panel.getByText("Ready", { exact: true })).toBeVisible();
  await expect(panel.getByRole("alert")).toHaveCount(0);

  // A model for email says nothing about text messages.
  status.sms = { ready: false, problem: "openai_model_required", model: null, effort: null };
  await page.reload();
  await expect(panel.getByText("Partly ready")).toBeVisible();
  await expect(panel.getByRole("alert")).toContainText("No OpenAI model is set.");
  await expect(panel.getByText("gpt-sample, reasoning: Low")).toHaveCount(1);
  expect(writes).toEqual([]);
});

test("a user is told when the installation cannot notify or sort, and is offered no admin action", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await page.route("**/api/openai", (route) => route.fulfill({ json: openAiStatus() }));
  await page.route("**/api/mail", (route) =>
    route.fulfill({
      json: { ...mailStatus(), pushConfigured: false, lastError: "openai_key_required" },
    }),
  );
  await page.goto("/#/settings/mail");
  const incoming = page.getByRole("region", { name: "Incoming email" });
  await expect(incoming).toContainText("Mail notifications are not set up on this installation");
  await expect(incoming).toContainText("Email sorting is not available right now");
  await expect(page.getByRole("button", { name: "Start notifications" })).toBeDisabled();
  const problem = page.getByRole("alert").filter({ hasText: "OpenAI is not set up" });
  await expect(problem).toBeVisible();
  await expect(problem.getByRole("button")).toHaveCount(0);
});

test("without a mailbox the Mail tab leads to Integrations", async ({ page, context }) => {
  await fixtures(context, { connected: false });
  await page.route("**/api/mail", (route) =>
    route.fulfill({ json: { ...mailStatus(), connected: false, provider: null, email: null } }),
  );
  await page.goto("/#/settings/mail");
  await page.getByRole("button", { name: "Open Integrations" }).click();
  await expect(page).toHaveURL(/#\/settings\/integrations$/);
});
