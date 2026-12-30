import { expect, test, type Page } from "@playwright/test";
import { fixtures, user } from "./fixtures";

const admin = {
  id: "22222222-2222-4222-8222-222222222222",
  email: "admin@example.invalid",
  role: "admin",
  createdUtc: "2026-12-01T10:00:00Z",
  lastSeenUtc: "2026-12-21T10:00:00Z",
  disabledUtc: null,
};
const person = {
  id: "11111111-1111-4111-8111-111111111111",
  email: "alex@example.invalid",
  role: "user",
  createdUtc: "2026-12-10T10:00:00Z",
  lastSeenUtc: null,
  disabledUtc: null,
};

type Person = Omit<typeof admin, "disabledUtc" | "lastSeenUtc"> & {
  lastSeenUtc: string | null;
  disabledUtc: string | null;
};

async function people(page: Page, limits = { signupOpen: true, maxUsers: 0, signupsPerHour: 0 }) {
  const calls: string[] = [];
  let rows: Person[] = [admin, person];
  await page.route("**/api/users**", async (route) => {
    const request = route.request();
    const { pathname, search } = new URL(request.url());
    const method = request.method();
    if (method === "GET") return route.fulfill({ json: { items: rows, ...limits } });
    calls.push(`${method} ${pathname}${search}`);
    const change = (row: Person): Person => {
      if (!pathname.includes(row.id)) return row;
      return method === "PUT"
        ? { ...row, role: request.postDataJSON().role }
        : { ...row, disabledUtc: search.includes("value=true") ? "2026-12-21T12:00:00Z" : null };
    };
    if (method === "PUT" && request.postDataJSON().role === "user" && pathname.includes(admin.id))
      return route.fulfill({ status: 409, json: { errorCode: "last_admin" } });
    rows =
      method === "DELETE" ? rows.filter((row) => !pathname.endsWith(row.id)) : rows.map(change);
    return route.fulfill({ json: true });
  });
  return calls;
}

test("an admin disables a person, changes their role and removes them", async ({
  page,
  context,
}) => {
  await fixtures(context, { role: "admin" });
  const calls = await people(page);
  await page.goto("/#/admin/people");
  const panel = page.getByRole("region", { name: "People" });
  const row = panel.getByRole("listitem").filter({ hasText: person.email });
  await expect(panel.getByText("Anyone with a verified account")).toBeVisible();
  await expect(panel.getByText("Admin", { exact: true })).toHaveCount(1);
  await row.getByRole("button", { name: "Disable" }).click();
  await expect.poll(() => calls).toEqual([`POST /api/users/${person.id}/disabled?value=true`]);
  await expect(row.getByRole("button", { name: "Enable" })).toBeVisible();

  await row.getByRole("button", { name: "Make admin" }).click();
  await expect.poll(() => calls.at(-1)).toBe(`PUT /api/users/${person.id}/role`);
  await expect(row.getByText("Admin", { exact: true })).toBeVisible();
  await expect(row.getByRole("button", { name: "Remove admin" })).toBeVisible();

  await row.getByRole("button", { name: "Remove", exact: true }).click();
  const review = page.getByRole("dialog");
  await expect(review).toContainText("cannot be undone");
  await review.getByRole("button", { name: "Remove", exact: true }).click();
  await expect.poll(() => calls.at(-1)).toBe(`DELETE /api/users/${person.id}`);
  await expect(page.getByText(person.email)).toHaveCount(0);
});

test("the last admin stays an admin", async ({ page, context }) => {
  await fixtures(context, { role: "admin" });
  await people(page);
  await page.goto("/#/admin/people");
  const row = page.getByRole("listitem").filter({ hasText: admin.email });
  await row.getByRole("button", { name: "Remove admin" }).click();
  await expect(page.getByRole("alert")).toContainText("Make someone else an admin first");
  await expect(row.getByText("Admin", { exact: true })).toBeVisible();
});

test("people can be filtered by role, sign-in and email without changing access", async ({
  page,
  context,
}) => {
  await fixtures(context, { role: "admin" });
  const calls = await people(page);
  await page.goto("/#/admin/people");
  const panel = page.getByRole("region", { name: "People" });
  await panel.getByRole("button", { name: "Filters" }).click();
  await panel.getByRole("combobox", { name: "Role" }).selectOption("admin");
  await expect(panel.getByText(admin.email)).toBeVisible();
  await expect(panel.getByText(person.email)).toHaveCount(0);
  await panel.getByRole("combobox", { name: "Sign-in" }).selectOption("disabled");
  await expect(panel.getByText("No matching accounts")).toBeVisible();
  await panel.getByRole("button", { name: /Clear/ }).click();
  await panel.getByRole("textbox", { name: "Search accounts" }).fill("ALEX");
  await expect(panel.getByText(person.email)).toBeVisible();
  await expect(panel.getByText(admin.email)).toHaveCount(0);
  expect(page.url()).not.toContain("ALEX");
  expect(calls).toEqual([]);
});

test("People states the limits of the installation", async ({ page, context }) => {
  await fixtures(context, { role: "admin" });
  await people(page, { signupOpen: false, maxUsers: 25, signupsPerHour: 10 });
  await page.goto("/#/admin/people");
  await expect(page.getByText("New accounts are closed")).toBeVisible();
  await expect(page.getByText("2 of 25 accounts are used.")).toBeVisible();
  await expect(page.getByText("At most 10 new accounts can be created in an hour.")).toBeVisible();
});

for (const role of ["user", "admin"])
  test(`${role}: Settings are the same for every role`, async ({ page, context }) => {
    await fixtures(context, { role });
    await page.goto("/#/settings/integrations");
    const nav = page.getByRole("navigation", { name: "Settings" });
    await expect(nav.getByRole("button")).toHaveText([
      "Integrations",
      "Messages",
      "MCP access",
      "Encryption",
      "Backups",
      "Privacy",
      "Preferences",
    ]);
    await nav.getByRole("button", { name: "Privacy" }).click();
    await expect(page.getByRole("heading", { name: "Privacy statement" })).toBeVisible();
    await expect(page.getByRole("heading", { name: "What others can see" })).toBeVisible();
    await expect(page.getByRole("button", { name: "Remove my account" })).toBeVisible();
  });

test("a user removes their own account only after typing their email", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const bodies: unknown[] = [];
  await page.route("**/api/account/removal", (route) => {
    bodies.push(route.request().postDataJSON());
    return route.fulfill({ json: true });
  });
  await page.goto("/#/settings/privacy");
  await page.getByRole("button", { name: "Remove my account" }).click();
  const dialog = page.getByRole("dialog");
  const confirm = dialog.getByRole("button", { name: "Remove my account" });
  const field = dialog.getByLabel(`Type ${user.email} to confirm`);
  await expect(confirm).toBeDisabled();
  await field.fill("someone@example.invalid");
  await expect(confirm).toBeDisabled();
  await field.fill(" Sam@Example.invalid ");
  await expect(confirm).toBeEnabled();
  await confirm.click();
  await expect.poll(() => bodies).toEqual([{ confirmation: "Sam@Example.invalid" }]);
});
