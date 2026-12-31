import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

const address = "https://mcp.example.invalid/11111111-1111-4111-8111-111111111111";
const access = (extra: object = {}) => ({ address, oAuthEnabled: true, ...extra });

test("a user reviews an assistant's request, narrows its permissions and allows it", async ({
  page,
  context,
}) => {
  await fixtures(context);
  let decision: { approve: boolean; scopes: string[] } | undefined;
  await page.route("**/api/mcp-access", (route) => route.fulfill({ json: access() }));
  await page.route("**/api/oauth/requests/abc123", async (route) => {
    if (route.request().method() === "POST") {
      decision = route.request().postDataJSON();
      return route.fulfill({
        json: "com.example.assistant:/done?code=issued&state=s1&iss=https%3A%2F%2Fmcp.example.invalid",
      });
    }
    await route.fulfill({
      json: {
        id: "abc123",
        clientName: "Planner assistant",
        redirectHost: "assistant.example.invalid",
        requested: ["planning:read", "messages:email:read", "messages:reprocess"],
        available: [
          "planning:read",
          "planning:write",
          "messages:email:read",
          "messages:email:send",
          "messages:reprocess",
        ],
        expiresUtc: "2026-12-17T20:10:00Z",
      },
    });
  });
  await page.goto("/#/settings/mcp/connect/abc123");
  await expect(page.getByRole("heading", { name: "Connect Planner assistant?" })).toBeVisible();
  await expect(page.getByText("assistant.example.invalid")).toBeVisible();
  const planning = page.getByRole("checkbox", { name: /Read tasks and events/ });
  const mail = page.getByRole("checkbox", { name: /Search and read messages/ });
  const send = page.getByRole("checkbox", { name: /Send email/ });
  await expect(
    page.getByRole("checkbox", { name: /Run message decisions again/ }),
  ).not.toBeChecked();
  await expect(planning).toBeChecked();
  await expect(mail).toBeChecked();
  await expect(send).not.toBeChecked();
  // Nothing is decided until the user answers.
  expect(decision).toBeUndefined();
  await mail.uncheck();
  await page.getByRole("radio", { name: /^No, only when I ask/ }).check();
  await page.getByRole("button", { name: "Allow" }).click();
  await expect
    .poll(() => decision)
    .toEqual({ approve: true, scopes: ["planning:read"], centralMemory: false });
});

test("sending and deleting email is never selected for the user, even when it is requested", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const scopes = [
    "planning:read",
    "messages:email:read",
    "messages:email:send",
    "messages:email:write",
  ];
  let decision: { approve: boolean; scopes: string[] } | undefined;
  await page.route("**/api/mcp-access", (route) => route.fulfill({ json: access() }));
  await page.route("**/api/oauth/requests/abc123", async (route) => {
    if (route.request().method() === "POST") {
      decision = route.request().postDataJSON();
      return route.fulfill({ json: "com.example.assistant:/done?code=issued" });
    }
    await route.fulfill({
      json: {
        id: "abc123",
        clientName: "Planner assistant",
        redirectHost: "assistant.example.invalid",
        requested: scopes,
        available: scopes,
        expiresUtc: "2026-12-17T20:10:00Z",
      },
    });
  });
  await page.goto("/#/settings/mcp/connect/abc123");
  const send = page.getByRole("checkbox", { name: /Send email .* move email to Trash/ });
  await expect(send).not.toBeChecked();
  for (const name of [/Read tasks and events/, /Search and read messages/, /Write email drafts/])
    await expect(page.getByRole("checkbox", { name })).toBeChecked();
  const notice = page.getByText("Planner assistant also asked to send and delete email.");
  await expect(notice).toBeVisible();
  // The user can still give it, and the notice has nothing left to say.
  await send.check();
  await expect(notice).toHaveCount(0);
  await page.getByRole("radio", { name: /^No, only when I ask/ }).check();
  await page.getByRole("button", { name: "Allow" }).click();
  await expect.poll(() => decision?.approve).toBe(true);
  expect(decision?.scopes.toSorted()).toEqual(scopes.toSorted());
});

test("text messages are offered only where the installation has them, and never selected", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const scopes = ["planning:read", "messages:sms:read", "messages:sms:send", "messages:sms:write"];
  let decision: { approve: boolean; scopes: string[] } | undefined;
  let mode = "disabled";
  await page.route("**/api/messages", (route) =>
    route.fulfill({ json: { accounts: [], sms: { mode } } }),
  );
  await page.route("**/api/mcp-access", (route) => route.fulfill({ json: access() }));
  await page.route("**/api/oauth/requests/abc123", async (route) => {
    if (route.request().method() === "POST") {
      decision = route.request().postDataJSON();
      return route.fulfill({ json: "com.example.assistant:/done?code=issued" });
    }
    await route.fulfill({
      json: {
        id: "abc123",
        clientName: "Planner assistant",
        redirectHost: "assistant.example.invalid",
        requested: scopes,
        available: scopes,
        expiresUtc: "2026-12-17T20:10:00Z",
      },
    });
  });
  await page.goto("/#/settings/mcp/connect/abc123");
  await expect(page.getByRole("checkbox", { name: /Read tasks and events/ })).toBeChecked();
  await expect(page.getByRole("checkbox", { name: /text messages/i })).toHaveCount(0);
  await expect(page.getByText(/also asked to/)).toHaveCount(0);

  mode = "simulation";
  await page.reload();
  const texts = page.getByRole("checkbox", { name: /text messages/i });
  await expect(texts).toHaveCount(3);
  for (const box of await texts.all()) await expect(box).not.toBeChecked();
  const notice = page.getByText(/^Planner assistant also asked to/);
  await expect(notice).toHaveText(
    "Planner assistant also asked to read your text messages, send text messages and write drafts of text messages. Select them only if you want that.",
  );
  await page.getByRole("checkbox", { name: /Read your text messages/ }).check();
  await page.getByRole("checkbox", { name: /Write drafts of text messages/ }).check();
  await expect(notice).toHaveText(
    "Planner assistant also asked to send text messages. Select it only if you want that.",
  );
  await page.getByRole("radio", { name: /^No, only when I ask/ }).check();
  await page.getByRole("button", { name: "Allow" }).click();
  await expect.poll(() => decision?.approve).toBe(true);
  expect(decision?.scopes.toSorted()).toEqual([
    "messages:sms:read",
    "messages:sms:write",
    "planning:read",
  ]);
});

test("declining sends the user's answer and grants nothing", async ({ page, context }) => {
  await fixtures(context);
  let decision: { approve: boolean; scopes: string[] } | undefined;
  await page.route("**/api/mcp-access", (route) => route.fulfill({ json: access() }));
  await page.route("**/api/oauth/requests/abc123", async (route) => {
    if (route.request().method() === "POST") {
      decision = route.request().postDataJSON();
      return route.fulfill({ json: "com.example.assistant:/done?error=access_denied" });
    }
    await route.fulfill({
      json: {
        id: "abc123",
        clientName: "Planner assistant",
        redirectHost: "assistant.example.invalid",
        requested: ["planning:read"],
        available: ["planning:read", "planning:write"],
        expiresUtc: "2026-12-17T20:10:00Z",
      },
    });
  });
  await page.goto("/#/settings/mcp/connect/abc123");
  await page.getByRole("button", { name: "Decline" }).click();
  await expect.poll(() => decision).toEqual({ approve: false, scopes: [] });
});

test("an expired request explains itself and the user can leave", async ({ page, context }) => {
  await fixtures(context);
  await page.route("**/api/mcp-access", (route) => route.fulfill({ json: access() }));
  await page.route("**/api/oauth/requests/gone", (route) =>
    route.fulfill({
      status: 404,
      json: { errorCode: "oauth_request_missing", messageError: "oauth_request_missing", data: {} },
    }),
  );
  await page.goto("/#/settings/mcp/connect/gone");
  await expect(
    page
      .getByRole("alert")
      .or(page.getByText(/expired|try again|failed/i))
      .first(),
  ).toBeVisible();
});

test("connected assistants are listed and disconnecting needs a confirmation", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T20:00:00Z"));
  let items = [
    {
      id: "11111111-1111-4111-8111-111111111111",
      clientName: "Planner assistant",
      scopes: ["planning:read", "messages:email:read"],
      createdUtc: "2026-12-16T20:00:00Z",
      lastUsedUtc: "2026-12-17T19:50:00Z",
      centralMemory: false,
      centralMemoryAskedUtc: "2026-12-16T20:00:00Z",
    },
  ];
  const deleted: string[] = [];
  await page.route("**/api/mcp-access", (route) => route.fulfill({ json: access() }));
  await page.route("**/api/oauth/connections", (route) => route.fulfill({ json: { items } }));
  await page.route("**/api/oauth/audit", (route) =>
    route.fulfill({
      json: {
        items: [
          {
            timeUtc: "2026-12-16T20:00:00Z",
            event: "approved",
            clientName: "Planner assistant",
            detail: "",
          },
        ],
      },
    }),
  );
  await page.route("**/api/oauth/connections/*", (route) => {
    deleted.push(route.request().method() + " " + new URL(route.request().url()).pathname);
    items = [];
    return route.fulfill({ json: true });
  });
  await page.goto("/#/settings/mcp");
  const panel = page.getByRole("region", { name: "Connected assistants" });
  await expect(panel.getByRole("heading", { name: "Planner assistant" })).toBeVisible();
  await expect(panel.getByText("planning:read · messages:email:read")).toBeVisible();
  await panel.getByText("Recent activity").click();
  await expect(panel.getByText(/You approved a connection/)).toBeVisible();
  await panel.getByRole("button", { name: "Disconnect" }).click();
  const dialog = page.getByRole("dialog", { name: "Disconnect Planner assistant" });
  await expect(dialog).toBeVisible();
  expect(deleted).toEqual([]);
  await dialog.getByRole("button", { name: "Cancel" }).click();
  expect(deleted).toEqual([]);
  await panel.getByRole("button", { name: "Disconnect" }).click();
  await dialog.getByRole("button", { name: "Disconnect" }).click();
  await expect
    .poll(() => deleted)
    .toEqual(["DELETE /api/oauth/connections/11111111-1111-4111-8111-111111111111"]);
  await expect(panel.getByText("No assistant is connected.")).toBeVisible();
});

test("everyone sees their own address, and an admin can switch assistants off", async ({
  page,
  context,
}) => {
  await fixtures(context);
  let current = access();
  await page.route("**/api/mcp-access", (route) => route.fulfill({ json: current }));
  await page.goto("/#/settings/mcp");
  const panel = page.getByRole("region", { name: "Your MCP address" });
  await expect(panel.getByText(address)).toBeVisible();
  await expect(panel.getByText("On", { exact: true })).toBeVisible();
  await expect(page.getByRole("region", { name: "Connected assistants" })).toBeVisible();
  current = access({ oAuthEnabled: false });
  await page.reload();
  await expect(panel).toContainText("An admin turned assistant access off");
  await expect(page.getByRole("region", { name: "Connected assistants" })).toHaveCount(0);
  current = access({ address: address.replace("mcp.example.invalid", "localhost:7443") });
  await page.reload();
  await expect(panel).toContainText("Only programs on the computer that runs DayByDay");
});

test("a request made at another user's address is explained and cannot be answered", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await page.route("**/api/oauth/requests/abc123", (route) =>
    route.fulfill({ status: 403, json: { errorCode: "oauth_address_mismatch" } }),
  );
  await page.goto("/#/settings/mcp/connect/abc123");
  await expect(
    page.getByRole("heading", { name: "This request is for another address" }),
  ).toBeVisible();
  await expect(page.getByRole("alert")).toContainText("another user's MCP address");
  await expect(page.getByRole("button", { name: "Allow" })).toHaveCount(0);
});
