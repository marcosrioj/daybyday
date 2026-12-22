import { expect, test, type Page } from "@playwright/test";
import { fixtures } from "./fixtures";

type Row = {
  name: string;
  group: string;
  kind: string;
  value: string;
  default: string;
  source: string;
  summary: string;
  min: number;
  max: number;
  updatedUtc: string | null;
};

const row = (patch: Partial<Row> & Pick<Row, "name" | "kind">): Row => ({
  group: "Sign-up",
  value: "1",
  default: "1",
  source: "default",
  summary: "A setting.",
  min: 0,
  max: 100,
  updatedUtc: null,
  ...patch,
});

// The Admin API answered from the test. Nothing leaves the browser.
async function admin(page: Page) {
  const calls: string[] = [];
  let variables: Row[] = [
    row({ name: "DAY_SIGNUP", kind: "flag", summary: "Any Google account may create an account." }),
    row({
      name: "DAY_MAX_MEMBERS",
      kind: "count",
      value: "7",
      default: "25",
      source: "environment",
      max: 100000,
    }),
    row({
      name: "DAY_SYNC_WEBHOOK",
      kind: "address",
      group: "Google sync",
      value: "",
      default: "",
    }),
  ];
  let pending = 3;
  let strays = 2;
  await page.route("**/api/admin/**", async (route) => {
    const { pathname } = new URL(route.request().url());
    const method = route.request().method();
    const name = decodeURIComponent(pathname.split("/").at(-1) ?? "");
    if (pathname.endsWith("/overview"))
      return route.fulfill({
        json: {
          members: 2,
          disabledMembers: 1,
          assistantConnections: 3,
          signupOpen: true,
          oAuthEnabled: true,
          staticKeyEnabled: false,
          syncEnabled: true,
          savedVariables: variables.filter((item) => item.source === "database").length,
          deployment: {
            webOrigin: "https://day.example.test",
            mcpOrigin: "https://mcp.example.test",
            mcpPort: 8081,
            openAiCallbackOpen: true,
          },
          storage: {
            provider: "s3",
            location: "storage:9000",
            bucket: "daybyday",
            configured: true,
            reachable: true,
            problem: null,
            areas: [],
          },
        },
      });
    if (pathname.endsWith("/variables")) return route.fulfill({ json: { items: variables } });
    if (pathname.includes("/variables/")) {
      calls.push(
        `${method} ${pathname}${method === "PUT" ? " " + route.request().postData() : ""}`,
      );
      if (method === "PUT") {
        const { value } = route.request().postDataJSON() as { value: string };
        variables = variables.map((item) =>
          item.name === name
            ? { ...item, value, source: "database", updatedUtc: "2026-12-21T12:00:00Z" }
            : item,
        );
      } else
        variables = variables.map((item) =>
          item.name === name
            ? { ...item, value: item.default, source: "default", updatedUtc: null }
            : item,
        );
      return route.fulfill({ json: true });
    }
    if (pathname.endsWith("/storage"))
      return route.fulfill({
        json: {
          provider: "s3",
          location: "storage:9000",
          bucket: "daybyday",
          configured: true,
          reachable: true,
          problem: null,
          areas: [
            {
              name: "attachments",
              objects: 5,
              bytes: 2048,
              pending,
              pendingBytes: 300,
              unreferenced: strays,
            },
            {
              name: "backups",
              objects: 2,
              bytes: 4096,
              pending: 0,
              pendingBytes: 0,
              unreferenced: 0,
            },
          ],
        },
      });
    calls.push(`${method} ${pathname}`);
    if (pathname.endsWith("/move")) pending = 0;
    if (pathname.endsWith("/sweep")) strays = 0;
    return route.fulfill({ json: true });
  });
  return calls;
}

test("the owner opens Admin from the sidebar and sees the installation at a glance", async ({
  page,
  context,
}) => {
  await fixtures(context);
  await admin(page);
  await page.goto("/");
  await page.getByRole("button", { name: "Admin", exact: true }).click();
  await expect(page).toHaveURL(/#\/admin\/overview$/);
  await expect(page.getByRole("heading", { name: "Admin", level: 1 })).toBeVisible();
  const nav = page.getByRole("navigation", { name: "Admin" });
  for (const tab of ["Overview", "Variables", "People", "Storage"])
    await expect(nav.getByRole("button", { name: tab, exact: true })).toBeVisible();
  const overview = page.getByRole("region", { name: "Overview" });
  await expect(overview.getByText("2 (1 disabled)")).toBeVisible();
  await expect(overview.getByText("Ready (storage:9000)")).toBeVisible();
  await expect(overview.getByText("https://mcp.example.test")).toBeVisible();
});

test("a variable is saved, applies at once and goes back to its default", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const calls = await admin(page);
  await page.goto("/#/admin/variables");
  const panel = page.getByRole("region", { name: "Variables" });
  await expect(panel.getByRole("group", { name: "Sign-up" })).toBeVisible();
  await expect(panel.getByText("From the host environment")).toBeVisible();

  const members = panel.getByRole("spinbutton", { name: "max members" });
  await expect(members).toHaveValue("7");
  const save = panel.getByRole("listitem").filter({ hasText: "DAY_MAX_MEMBERS" });
  await expect(save.getByRole("button", { name: "Save" })).toBeDisabled();
  await members.fill("12");
  await save.getByRole("button", { name: "Save" }).click();
  await expect
    .poll(() => calls)
    .toEqual(['PUT /api/admin/variables/DAY_MAX_MEMBERS {"value":"12"}']);
  await expect(save.getByText("Saved here")).toBeVisible();
  await expect(members).toHaveValue("12");

  await panel.getByRole("combobox", { name: "signup" }).selectOption("0");
  await panel
    .getByRole("listitem")
    .filter({ hasText: "DAY_SIGNUP" })
    .getByRole("button", { name: "Save" })
    .click();
  await expect.poll(() => calls.at(-1)).toBe('PUT /api/admin/variables/DAY_SIGNUP {"value":"0"}');

  await save.getByRole("button", { name: "Reset max members" }).click();
  await expect.poll(() => calls.at(-1)).toBe("DELETE /api/admin/variables/DAY_MAX_MEMBERS");
  await expect(members).toHaveValue("25");
  await expect(save.getByText("Built-in default")).toBeVisible();
});

test("the storage tab moves files in and removes the ones nothing uses", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const calls = await admin(page);
  await page.goto("/#/admin/storage");
  const panel = page.getByRole("region", { name: "Storage" });
  await expect(panel.getByText("Connected to storage:9000, bucket daybyday.")).toBeVisible();
  await expect(panel.getByText(/3 still outside the store/)).toBeVisible();
  await expect(panel.getByText(/2 that nothing uses/)).toBeVisible();
  const attachments = panel.getByRole("listitem").filter({ hasText: "Attachments" });
  await attachments.getByRole("button", { name: "Move into the store" }).click();
  await expect.poll(() => calls).toEqual(["POST /api/admin/storage/attachments/move"]);
  await attachments.getByRole("button", { name: "Remove unused files" }).click();
  await expect.poll(() => calls.at(-1)).toBe("POST /api/admin/storage/attachments/sweep");
  await expect(attachments.getByRole("button", { name: "Move into the store" })).toBeDisabled();
  await expect(attachments.getByRole("button", { name: "Remove unused files" })).toBeDisabled();
  const backups = panel.getByRole("listitem").filter({ hasText: "Backups" });
  await expect(backups.getByRole("button", { name: "Move into the store" })).toBeDisabled();
});

test("an old People link opens Admin for the owner", async ({ page, context }) => {
  await fixtures(context);
  await page.route("**/api/users**", (route) =>
    route.fulfill({
      json: { items: [], signupOpen: false, maxMembers: 0, signupsPerHour: 0 },
    }),
  );
  await page.goto("/#/settings/users");
  await expect(page).toHaveURL(/#\/admin\/people$/);
  await expect(page.getByRole("region", { name: "People" })).toBeVisible();
});

test("a member never sees Admin and its link opens Today", async ({ page, context }) => {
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
  let asked = 0;
  await page.route("**/api/admin/**", (route) => {
    asked += 1;
    return route.fulfill({ status: 403, json: { error: "owner_only" } });
  });
  await page.goto("/#/admin/variables");
  await expect(page).toHaveURL(/#\/today$|\/$/);
  await expect(page.getByRole("button", { name: "Admin", exact: true })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Activity", exact: true })).toBeVisible();
  expect(asked).toBe(0);
});
