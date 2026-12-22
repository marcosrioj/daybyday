import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

const access = (extra: object = {}) => ({
  enabled: false,
  keyId: null,
  scopes: [],
  remoteEndpoint: "https://mcp.example.invalid",
  staticKeyEnabled: true,
  oAuthEnabled: true,
  ...extra,
});

test("the owner reviews an assistant's request, narrows its permissions and allows it", async ({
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
        requested: ["planning:read", "mail:read"],
        available: ["planning:read", "planning:write", "mail:read", "mail:send"],
        expiresUtc: "2026-12-17T20:10:00Z",
      },
    });
  });
  await page.goto("/#/settings/mcp/connect/abc123");
  await expect(page.getByRole("heading", { name: "Connect Planner assistant?" })).toBeVisible();
  await expect(page.getByText("assistant.example.invalid")).toBeVisible();
  const planning = page.getByRole("checkbox", { name: /Read Google tasks and events/ });
  const mail = page.getByRole("checkbox", { name: /Search and read Gmail/ });
  const send = page.getByRole("checkbox", { name: /Send email/ });
  await expect(planning).toBeChecked();
  await expect(mail).toBeChecked();
  await expect(send).not.toBeChecked();
  // Nothing is decided until the owner answers.
  expect(decision).toBeUndefined();
  await mail.uncheck();
  await page.getByRole("button", { name: "Allow" }).click();
  await expect.poll(() => decision).toEqual({ approve: true, scopes: ["planning:read"] });
});

test("declining sends the owner's answer and grants nothing", async ({ page, context }) => {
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

test("an expired request explains itself and the owner can leave", async ({ page, context }) => {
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
      scopes: ["planning:read", "mail:read"],
      createdUtc: "2026-12-16T20:00:00Z",
      lastUsedUtc: "2026-12-17T19:50:00Z",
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
  await expect(panel.getByText("planning:read · mail:read")).toBeVisible();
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

test("with the static key switched off only OAuth is offered", async ({ page, context }) => {
  await fixtures(context);
  await page.route("**/api/mcp-access", (route) =>
    route.fulfill({ json: access({ staticKeyEnabled: false }) }),
  );
  await page.goto("/#/settings/mcp");
  await expect(page.getByText("Static key off")).toBeVisible();
  await expect(page.getByRole("button", { name: "Generate key" })).toHaveCount(0);
  await expect(page.getByRole("region", { name: "Connected assistants" })).toBeVisible();
});

const memberSession = {
  authenticated: true,
  expiresUtc: "2099-01-01T00:00:00Z",
  connected: true,
  configured: true,
  occurrencesConfigured: false,
  occurrencesConnected: false,
  mailConnected: false,
  email: "member@example.invalid",
  csrf: "unit-test",
  role: "member",
};

test("a member sees their own address and no key", async ({ page, context }) => {
  await fixtures(context);
  await page.route("**/api/session", (route) => route.fulfill({ json: memberSession }));
  await page.route("**/api/mcp-access", (route) =>
    route.fulfill({
      json: access({
        remoteEndpoint: "https://mcp.example.invalid/11111111-1111-4111-8111-111111111111",
        staticKeyEnabled: false,
      }),
    }),
  );
  await page.goto("/#/settings/mcp");
  await expect(page.getByRole("heading", { name: "Your MCP address" })).toBeVisible();
  await expect(
    page.getByText("https://mcp.example.invalid/11111111-1111-4111-8111-111111111111"),
  ).toBeVisible();
  await expect(page.getByRole("region", { name: "Connected assistants" })).toBeVisible();
  // The static key and its permissions are the owner's.
  await expect(page.getByRole("button", { name: "Generate key" })).toHaveCount(0);
  await expect(page.getByText("Local endpoint")).toHaveCount(0);
});

test("a request made at another user's address is explained and cannot be answered", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await page.route("**/api/session", (route) => route.fulfill({ json: memberSession }));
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
