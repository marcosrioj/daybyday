import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";
import type { ChatGptStatus, MailStatus } from "../src/shared/types/contracts";

test("mail settings save Pub/Sub names and stop notifications only after review", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const writes: { method: string; path: string; body?: unknown }[] = [];
  const status: MailStatus = {
    connected: true,
    email: "owner@example.invalid",
    pushConfigured: false,
    pushEndpoint: "https://planner.example.invalid/api/mail/push",
    topic: null,
    subscription: null,
    serviceAccount: null,
    watching: false,
    watchExpiresUtc: null,
    triageEnabled: false,
    taskListId: null,
    zone: "America/Vancouver",
    lastSyncUtc: null,
    lastChecked: 0,
    lastCreated: 0,
    lastFailed: 0,
    lastError: null,
    failures: [],
  };
  await page.route("**/api/mail**", async (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname;
    if (request.method() === "GET") return route.fulfill({ json: status });
    expect(request.headers()["x-csrf"]).toBe("unit-test");
    const body = request.postData() ? request.postDataJSON() : undefined;
    writes.push({ method: request.method(), path, body });
    if (path === "/api/mail/settings") Object.assign(status, body, { pushConfigured: true });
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
  await expect(page.getByRole("heading", { name: "Gmail" })).toBeVisible();
  const gmail = page
    .locator("section")
    .filter({ has: page.getByRole("heading", { name: "Gmail" }) });
  await expect(gmail.getByText("owner@example.invalid")).toBeVisible();
  await expect(page.getByText("https://planner.example.invalid/api/mail/push")).toBeVisible();
  await expect(button("Start notifications")).toBeDisabled();

  await page.getByLabel("Pub/Sub topic").fill("projects/sample-project/topics/daybyday-mail");
  await page
    .getByLabel("Push subscription")
    .fill("projects/sample-project/subscriptions/daybyday-push");
  await page
    .getByLabel("Push service account")
    .fill("DayByDay-Push@sample-project.iam.gserviceaccount.com");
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
      topic: "projects/sample-project/topics/daybyday-mail",
      subscription: "projects/sample-project/subscriptions/daybyday-push",
      serviceAccount: "daybyday-push@sample-project.iam.gserviceaccount.com",
      triageEnabled: true,
      taskListId: "demo",
      zone: "America/Vancouver",
    },
  });

  await button("Start notifications").click();
  await expect(page.getByText("Receiving", { exact: true })).toBeVisible();
  const skipped = page.getByRole("alert").filter({ hasText: "Some messages were skipped" });
  await expect(skipped).toContainText("Gmail no longer had the earlier changes");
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

test("mail settings explain failures with an action and link each message to Gmail", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const status: MailStatus = {
    connected: true,
    email: "owner@example.invalid",
    pushConfigured: true,
    pushEndpoint: "https://planner.example.invalid/api/mail/push",
    topic: "projects/sample-project/topics/daybyday-mail",
    subscription: "projects/sample-project/subscriptions/daybyday-push",
    serviceAccount: "daybyday-push@sample-project.iam.gserviceaccount.com",
    watching: true,
    watchExpiresUtc: "2026-12-24T20:00:00Z",
    triageEnabled: true,
    taskListId: "demo",
    zone: "America/Vancouver",
    lastSyncUtc: "2026-12-18T20:00:00Z",
    lastChecked: 2,
    lastCreated: 0,
    lastFailed: 2,
    lastError: "chatgpt_quota",
    failures: [
      { messageId: "sample-message-2", failedUtc: "2026-12-18T20:00:00Z", code: "chatgpt_quota" },
      { messageId: "sample-message-1", failedUtc: "2026-12-18T19:00:00Z", code: "chatgpt_timeout" },
    ],
  };
  await page.route("**/api/mail", (route) => route.fulfill({ json: status }));
  await page.goto("/#/settings/mail");
  const card = page.getByRole("alert").filter({ hasText: "ChatGPT plan limit reached" });
  await expect(card).toContainText("Your plan's allowance for apps is used up.");
  await expect(card.getByRole("link", { name: "Check ChatGPT usage" })).toHaveAttribute(
    "href",
    "https://chatgpt.com/#settings/Usage",
  );
  await expect(card.getByText("chatgpt_quota", { exact: true })).toBeVisible();

  const failures = page.getByRole("list", { name: "Recent failures" });
  await expect(failures.getByRole("listitem")).toHaveCount(2);
  await expect(failures.getByRole("listitem").first()).toContainText("ChatGPT plan limit reached");
  await expect(failures.getByRole("listitem").last()).toContainText("ChatGPT took too long");
  await expect(failures.getByRole("link", { name: "Open in Gmail" }).first()).toHaveAttribute(
    "href",
    "https://mail.google.com/mail/?authuser=owner%40example.invalid#all/sample-message-2",
  );

  status.lastError = "chatgpt_timeout";
  await page.reload();
  await page
    .getByRole("alert")
    .filter({ hasText: "ChatGPT took too long" })
    .getByRole("button", { name: "Open ChatGPT settings" })
    .click();
  await expect(page).toHaveURL(/#\/settings\/chatgpt$/);
});

test("ChatGPT settings choose an account model and disconnect only after review", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const writes: { method: string; path: string; body?: unknown }[] = [];
  const status: ChatGptStatus = {
    connected: true,
    planEnabled: true,
    email: "owner@example.invalid",
    model: null,
    effort: null,
    signIn: "idle",
    signInError: null,
    renewByUtc: "2027-01-17T20:00:00Z",
  };
  await context.route("https://auth.openai.com/**", (route) =>
    route.fulfill({ contentType: "text/html", body: "<h1>ChatGPT sign-in fixture</h1>" }),
  );
  await page.route("**/api/chatgpt**", async (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname;
    if (path === "/api/chatgpt/models")
      return route.fulfill({
        json: [
          { id: "sample-large", title: "Sample Large", efforts: ["medium", "high"] },
          { id: "sample-mini", title: "Sample Mini", efforts: ["low", "medium"] },
        ],
      });
    if (request.method() === "GET") return route.fulfill({ json: status });
    const body = request.postData() ? request.postDataJSON() : undefined;
    writes.push({ method: request.method(), path, body });
    if (path === "/api/chatgpt/settings") Object.assign(status, body);
    if (request.method() === "DELETE") Object.assign(status, { connected: false, email: null });
    if (path === "/api/chatgpt/connect")
      return route.fulfill({
        json:
          "https://auth.openai.com/api/accounts/authorize?" +
          new URLSearchParams({ redirect_uri: "http://127.0.0.1:1456/auth/callback" }),
      });
    return route.fulfill({ json: true });
  });
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await page.goto("/#/settings/chatgpt");
  await expect(
    page.getByText("Choose a model before DayByDay can sort incoming email."),
  ).toBeVisible();
  await page.getByRole("combobox", { name: "Model", exact: true }).selectOption("sample-mini");
  await expect(page.getByRole("combobox", { name: "Reasoning", exact: true })).toHaveValue("low");
  await button("Save model").click();
  await expect(page.getByText("Current: sample-mini · Low")).toBeVisible();

  await button("Disconnect ChatGPT").click();
  await expect(page).toHaveURL(/#\/settings\/chatgpt\/disconnect$/);
  await page
    .getByRole("dialog", { name: "Disconnect ChatGPT" })
    .getByRole("button", { name: "Confirm disconnection" })
    .click();
  await expect(page.getByText("Disconnected", { exact: true })).toBeVisible();

  await button("Sign in with ChatGPT").click();
  await expect(page).toHaveURL(/^https:\/\/auth\.openai\.com\/api\/accounts\/authorize\?/);
  expect(writes).toEqual([
    { method: "PUT", path: "/api/chatgpt/settings", body: { model: "sample-mini", effort: "low" } },
    { method: "DELETE", path: "/api/chatgpt" },
    { method: "POST", path: "/api/chatgpt/connect" },
  ]);
});
