import { expect, test, type Page } from "@playwright/test";
import { fixtures } from "./fixtures";

const owner = {
  id: "00000000-0000-4000-8000-0000000d4b01",
  email: "owner@example.invalid",
  role: "owner",
  createdUtc: "2026-12-01T10:00:00Z",
  lastSeenUtc: "2026-12-21T10:00:00Z",
  disabledUtc: null,
};
const member = {
  id: "11111111-1111-4111-8111-111111111111",
  email: "member@example.invalid",
  role: "member",
  createdUtc: "2026-12-10T10:00:00Z",
  lastSeenUtc: null,
  disabledUtc: null,
};

type Person = Omit<typeof owner, "disabledUtc" | "lastSeenUtc"> & {
  lastSeenUtc: string | null;
  disabledUtc: string | null;
};

async function people(page: Page, signupOpen = false) {
  const calls: string[] = [];
  let rows: Person[] = [owner, member];
  await page.route("**/api/users**", async (route) => {
    const { pathname, search } = new URL(route.request().url());
    const method = route.request().method();
    if (method === "GET") return route.fulfill({ json: { items: rows, signupOpen } });
    calls.push(`${method} ${pathname}${search}`);
    if (method === "DELETE") rows = rows.filter((row) => !pathname.endsWith(row.id));
    else
      rows = rows.map((row) =>
        pathname.includes(row.id)
          ? { ...row, disabledUtc: search.includes("value=true") ? "2026-12-21T12:00:00Z" : null }
          : row,
      );
    return route.fulfill({ json: true });
  });
  return calls;
}

test("the owner sees who can sign in, disables a member and removes them", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const calls = await people(page);
  await page.goto("/#/settings/users");
  await expect(page.getByText("New accounts are closed")).toBeVisible();
  await expect(page.getByText("member@example.invalid")).toBeVisible();
  await expect(page.getByRole("region", { name: "People" }).getByText("Owner")).toBeVisible();
  await page.getByRole("button", { name: "Disable" }).click();
  await expect.poll(() => calls).toEqual([`POST /api/users/${member.id}/disabled?value=true`]);
  await expect(page.getByRole("button", { name: "Enable" })).toBeVisible();
  await page.getByRole("button", { name: "Remove" }).click();
  await expect(page.getByText("cannot be undone")).toBeVisible();
  await page.getByRole("button", { name: "Remove", exact: true }).last().click();
  await expect.poll(() => calls.at(-1)).toBe(`DELETE /api/users/${member.id}`);
  await expect(page.getByText("member@example.invalid")).toHaveCount(0);
});

test("open sign-up is stated plainly", async ({ page, context }) => {
  await fixtures(context);
  await people(page, true);
  await page.goto("/#/settings/users");
  await expect(page.getByText("Any Google account with a verified email")).toBeVisible();
});

test("a member sees their own Google, Gmail, OpenAI key, backups and preferences", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await page.route("**/api/session", (route) =>
    route.fulfill({
      json: {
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
      },
    }),
  );
  await page.route("**/api/oauth/connections", (route) => route.fulfill({ json: { items: [] } }));
  await page.route("**/api/oauth/audit", (route) => route.fulfill({ json: { items: [] } }));
  await page.goto("/#/settings/google");
  const nav = page.getByRole("navigation").filter({ hasText: "Preferences" });
  await expect(nav.getByRole("button", { name: "MCP access" })).toBeVisible();
  await expect(nav.getByRole("button", { name: "Preferences" })).toBeVisible();
  await expect(nav.getByRole("button", { name: "Google", exact: true })).toBeVisible();
  for (const shown of ["Mail", "OpenAI", "Backups"])
    await expect(nav.getByRole("button", { name: shown, exact: true })).toBeVisible();
  await expect(nav.getByRole("button", { name: "People", exact: true })).toHaveCount(0);
  await expect(page.getByRole("heading", { name: "Your Google account" })).toBeVisible();
  await expect(page.getByText("Connected as member@example.invalid")).toBeVisible();
  await expect(page.getByRole("button", { name: "Allow Gmail" })).toBeVisible();
  // A member's OpenAI tab offers an API key only. Signing in with ChatGPT is the owner's.
  await page.route("**/api/openai", (route) =>
    route.fulfill({
      json: {
        provider: "platform",
        ready: false,
        problem: "openai_key_required",
        chatGpt: {
          connected: false,
          planEnabled: false,
          email: null,
          model: null,
          effort: null,
          signIn: "idle",
          signInError: null,
          renewByUtc: null,
        },
        platform: { connected: false, keyHint: null, model: null, effort: null, savedUtc: null },
      },
    }),
  );
  await nav.getByRole("button", { name: "OpenAI", exact: true }).click();
  await expect(page.getByText("Your OpenAI API key is kept private to your account")).toBeVisible();
  await expect(page.getByRole("group", { name: "Connection" })).toHaveCount(0);
});
