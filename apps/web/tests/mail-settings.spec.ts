import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";
import type { MailStatus, OpenAiStatus } from "../src/shared/types/contracts";

function mailStatus(): MailStatus {
  return {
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
  status.topic = "projects/sample-project/topics/saved";
  let unavailable = false;
  await page.route("**/api/mail", (route) =>
    unavailable ? route.fulfill({ status: 503 }) : route.fulfill({ json: status }),
  );
  await page.goto("/#/settings/mail");
  const topic = page.getByLabel("Pub/Sub topic");
  const save = page.getByRole("button", { name: "Save mail settings" });
  await expect(topic).toHaveValue(status.topic);
  const draft = "projects/sample-project/topics/edited";
  await topic.fill(draft);
  unavailable = true;
  await page.clock.fastForward(31_000);
  const retry = page.getByRole("button", { name: "Retry" });
  await expect(retry).toBeVisible();
  await expect(topic).toHaveValue(draft);
  await expect(save).toBeDisabled();
  unavailable = false;
  await retry.click();
  await expect(retry).toHaveCount(0);
  await expect(save).toBeEnabled();
  await expect(topic).toHaveValue(draft);
});

test("mail settings save Pub/Sub names and stop notifications only after review", async ({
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
  await expect(gmail.getByText(/Gmail management is not allowed/)).toBeVisible();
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
    lastChecked: 4,
    lastSkipped: 1,
    lastIgnored: 1,
    lastCreated: 0,
    lastFailed: 2,
    lastError: "chatgpt_quota",
    failures: [
      { messageId: "sample-message-2", failedUtc: "2026-12-18T20:00:00Z", code: "chatgpt_quota" },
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
  await expect(failures.getByRole("listitem").last()).toContainText("OpenAI took too long");
  await expect(failures.getByRole("link", { name: "Open in Gmail" }).first()).toHaveAttribute(
    "href",
    "https://mail.google.com/mail/?authuser=owner%40example.invalid#all/sample-message-2",
  );

  status.lastError = "openai_timeout";
  await page.route("**/api/openai", (route) => route.fulfill({ json: openAiStatus() }));
  await page.reload();
  await page
    .getByRole("alert")
    .filter({ hasText: "OpenAI took too long" })
    .getByRole("button", { name: "Open OpenAI settings" })
    .click();
  await expect(page).toHaveURL(/#\/settings\/openai$/);
  await expect(page.getByRole("region", { name: "OpenAI connection" })).toBeVisible();
});

function openAiStatus(): OpenAiStatus {
  return {
    provider: "chatgpt",
    ready: false,
    problem: "openai_model_required",
    chatGpt: {
      connected: true,
      planEnabled: true,
      email: "owner@example.invalid",
      model: null,
      effort: null,
      signIn: "idle",
      signInError: null,
      renewByUtc: "2027-01-17T20:00:00Z",
    },
    platform: { connected: false, keyHint: null, model: null, effort: null, savedUtc: null },
  };
}

// A small stand-in for the server: saving a model selects its connection.
async function openAiRoutes(
  page: import("@playwright/test").Page,
  status: OpenAiStatus,
  writes: { method: string; path: string; body?: unknown }[],
  revoked = true,
) {
  await page.route("**/api/openai**", async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname;
    if (path === "/api/openai/models")
      return route.fulfill({
        json:
          url.searchParams.get("provider") === "platform"
            ? [
                { id: "gpt-sample", title: "gpt-sample", efforts: ["low", "high"] },
                { id: "gpt-sample-chat", title: "gpt-sample-chat", efforts: [] },
              ]
            : [
                { id: "sample-large", title: "Sample Large", efforts: ["medium", "high"] },
                { id: "sample-mini", title: "Sample Mini", efforts: ["low", "medium"] },
              ],
      });
    if (request.method() === "GET") return route.fulfill({ json: status });
    expect(request.headers()["x-csrf"]).toBe("unit-test");
    const body = request.postData() ? request.postDataJSON() : undefined;
    writes.push({ method: request.method(), path, body });
    if (path === "/api/openai/settings") {
      const { provider, model, effort } = body as {
        provider: string;
        model: string;
        effort: string | null;
      };
      Object.assign(provider === "platform" ? status.platform : status.chatGpt, { model, effort });
      Object.assign(status, { provider, ready: true, problem: null });
    }
    if (path === "/api/openai/chatgpt" && request.method() === "DELETE") {
      Object.assign(status.chatGpt, { connected: false, email: null });
      if (status.provider === "chatgpt")
        Object.assign(status, { ready: false, problem: "chatgpt_disconnected" });
      return route.fulfill({ json: revoked });
    }
    if (path === "/api/openai/platform/key") {
      const saved = request.method() === "PUT";
      Object.assign(status.platform, {
        connected: saved,
        keyHint: saved ? "wxyz" : null,
        savedUtc: saved ? "2026-12-18T20:00:00Z" : null,
      });
      if (!saved && status.provider === "platform")
        Object.assign(status, { ready: false, problem: "openai_key_required" });
    }
    if (path === "/api/openai/chatgpt/connect")
      return route.fulfill({
        json:
          "https://auth.openai.com/api/accounts/authorize?" +
          new URLSearchParams({ redirect_uri: "http://127.0.0.1:1456/auth/callback" }),
      });
    return route.fulfill({ json: true });
  });
}

test("OpenAI settings choose a ChatGPT plan model and disconnect only after review", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const writes: { method: string; path: string; body?: unknown }[] = [];
  const status = openAiStatus();
  await context.route("https://auth.openai.com/**", (route) =>
    route.fulfill({ contentType: "text/html", body: "<h1>ChatGPT sign-in fixture</h1>" }),
  );
  await openAiRoutes(page, status, writes);
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  // Links saved before the rename still open the OpenAI tab.
  await page.goto("/#/settings/chatgpt");
  await expect(page).toHaveURL(/#\/settings\/openai$/);
  await expect(page.getByRole("button", { name: "OpenAI", exact: true })).toHaveAttribute(
    "aria-current",
    "page",
  );
  await expect(
    page.getByRole("alert").filter({ hasText: "is selected but not ready" }),
  ).toBeVisible();
  await expect(page.getByRole("radio", { name: /ChatGPT plan/ })).toBeChecked();
  await expect(
    page.getByText("Choose a model before DayByDay can sort incoming email."),
  ).toBeVisible();
  await page.getByRole("combobox", { name: "Model", exact: true }).selectOption("sample-mini");
  await expect(page.getByRole("combobox", { name: "Reasoning", exact: true })).toHaveValue("low");
  await button("Save model").click();
  await expect(page.getByText("Current: sample-mini · Low")).toBeVisible();
  await expect(page.getByText("In use: ChatGPT plan · sample-mini · Low")).toBeVisible();

  await button("Disconnect ChatGPT").click();
  await expect(page).toHaveURL(/#\/settings\/openai\/disconnect$/);
  await page
    .getByRole("dialog", { name: "Disconnect ChatGPT" })
    .getByRole("button", { name: "Confirm disconnection" })
    .click();
  await expect(page.getByText("Disconnected", { exact: true })).toBeVisible();
  await expect(page.getByText("ChatGPT disconnected.", { exact: true })).toBeVisible();
  await expect(page.getByText(/OpenAI did not confirm revocation/)).toHaveCount(0);

  await button("Sign in with ChatGPT").click();
  await expect(page).toHaveURL(/^https:\/\/auth\.openai\.com\/api\/accounts\/authorize\?/);
  expect(writes).toEqual([
    {
      method: "PUT",
      path: "/api/openai/settings",
      body: { provider: "chatgpt", model: "sample-mini", effort: "low" },
    },
    { method: "DELETE", path: "/api/openai/chatgpt" },
    { method: "POST", path: "/api/openai/chatgpt/connect" },
  ]);
});

test("local ChatGPT disconnection warns when OpenAI cannot confirm revocation", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const writes: { method: string; path: string; body?: unknown }[] = [];
  await openAiRoutes(page, openAiStatus(), writes, false);
  await page.goto("/#/settings/openai");
  await page.getByRole("button", { name: "Disconnect ChatGPT" }).click();
  await page.getByRole("button", { name: "Confirm disconnection" }).click();
  await expect(page.getByText("Disconnected", { exact: true })).toBeVisible();
  await expect(page.getByText(/OpenAI did not confirm revocation/)).toContainText(
    "Remove DayByDay in ChatGPT connection settings.",
  );
  await expect(page.getByText("Saved", { exact: true })).toHaveCount(0);
  await expect(page.getByText("ChatGPT disconnected.", { exact: true })).toHaveCount(0);
  expect(writes).toEqual([{ method: "DELETE", path: "/api/openai/chatgpt" }]);
});

test("OpenAI settings save a Platform key, use its model and remove it only after review", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const writes: { method: string; path: string; body?: unknown }[] = [];
  const status = openAiStatus();
  Object.assign(status, { ready: true, problem: null });
  Object.assign(status.chatGpt, { model: "sample-mini", effort: "low" });
  await openAiRoutes(page, status, writes);
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  const key = "sk-proj-SYNTHETIC0000000000000000wxyz";
  await page.goto("/#/settings/openai");
  await expect(page.getByText("In use: ChatGPT plan · sample-mini · Low")).toBeVisible();

  await page.getByRole("radio", { name: /OpenAI Platform/ }).check();
  const platform = page.getByRole("region", { name: "OpenAI Platform" });
  await expect(platform.getByText("No key", { exact: true })).toBeVisible();
  await expect(page.getByText("DayByDay uses the ChatGPT plan now.")).toBeVisible();
  await expect(platform.getByRole("link", { name: "Limits" })).toHaveAttribute(
    "href",
    "https://platform.openai.com/settings/organization/limits",
  );
  const field = platform.getByLabel("API key");
  await expect(field).toHaveAttribute("type", "password");
  await field.fill("not-a-key");
  await expect(button("Save key")).toBeDisabled();
  await field.fill(" " + key + " ");
  await button("Save key").click();
  await expect(platform.getByText("Key ending in wxyz")).toBeVisible();
  await expect(field).toHaveCount(0);

  const model = page.getByRole("region", { name: "OpenAI Platform model" });
  await model.getByRole("combobox", { name: "Model", exact: true }).selectOption("gpt-sample");
  await expect(model.getByRole("combobox", { name: "Reasoning", exact: true })).toHaveValue("");
  await model.getByRole("combobox", { name: "Reasoning", exact: true }).selectOption("low");
  await button("Use OpenAI Platform").click();
  await expect(page.getByText("In use: OpenAI Platform · gpt-sample · Low")).toBeVisible();
  await expect(page.getByRole("radio", { name: /OpenAI Platform/ })).toBeChecked();

  await button("Remove key").click();
  await expect(page).toHaveURL(/#\/settings\/openai\/remove-key$/);
  await page
    .getByRole("dialog", { name: "Remove API key" })
    .getByRole("button", { name: "Confirm removal" })
    .click();
  await expect(
    page.getByRole("alert").filter({ hasText: "Add an OpenAI Platform API key" }),
  ).toBeVisible();
  expect(writes).toEqual([
    { method: "PUT", path: "/api/openai/platform/key", body: { key } },
    {
      method: "PUT",
      path: "/api/openai/settings",
      body: { provider: "platform", model: "gpt-sample", effort: "low" },
    },
    { method: "DELETE", path: "/api/openai/platform/key" },
  ]);
  expect(
    JSON.stringify(await page.evaluate(() => ({ ...localStorage, ...sessionStorage }))),
  ).not.toContain(key);
});
