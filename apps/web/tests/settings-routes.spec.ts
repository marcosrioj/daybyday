import { expect, test } from "@playwright/test";
import { backupFixture } from "./backup-fixture";
import { fixtures } from "./fixtures";

test("settings tabs and Google disconnection follow browser history without disconnecting", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const writes: string[] = [];
  page.on("request", (request) => {
    if (request.method() === "DELETE") writes.push(request.url());
  });
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await page.goto("/#/settings");
  await expect(page).toHaveURL(/#\/settings\/google$/);
  await button("Preferences").click();
  await expect(page).toHaveURL(/#\/settings\/preferences$/);
  await page.reload();
  await expect(page.getByRole("heading", { name: "Dates and times" })).toBeVisible();
  await page.goBack();
  await button("Disconnect Google").click();
  await expect(page).toHaveURL(/#\/settings\/google\/disconnect$/);
  const review = page.getByRole("dialog", { name: "Disconnect Google" });
  await expect(review).toBeVisible();
  await page.goBack();
  await expect(review).toHaveCount(0);
  await page.goForward();
  await expect(review).toBeVisible();
  await button("Cancel").click();
  await expect(page).toHaveURL(/#\/settings\/google$/);
  await expect(button("Disconnect Google")).toBeVisible();
  expect(writes).toEqual([]);
});

test("MCP review links expose only action names and never grant access on navigation", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const writes: string[] = [];
  let enabled = false;
  await page.route("**/api/mcp-access**", async (route) => {
    const method = route.request().method();
    if (method !== "GET") writes.push(method);
    await route.fulfill({
      json: {
        enabled,
        keyId: enabled ? "private-key-id" : null,
        scopes: enabled ? ["activity:read"] : [],
        remoteEndpoint: null,
      },
    });
  });
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await page.goto("/#/settings/mcp");
  await button("Generate key").click();
  await expect(page).toHaveURL(/#\/settings\/mcp\/generate$/);
  await expect(page.getByRole("dialog", { name: "Generate key" })).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(page).toHaveURL(/#\/settings\/mcp$/);
  enabled = true;
  await page.reload();
  await button("Rotate key").click();
  await expect(page).toHaveURL(/#\/settings\/mcp\/rotate$/);
  await expect(page.getByRole("dialog", { name: "Rotate key" })).toBeVisible();
  await button("Cancel").click();
  await button("Revoke key").click();
  await expect(page).toHaveURL(/#\/settings\/mcp\/revoke$/);
  await page.reload();
  await expect(page.getByRole("dialog", { name: "Revoke key" })).toBeVisible();
  await button("Cancel").click();
  await expect(page).toHaveURL(/#\/settings\/mcp$/);
  await expect(page.getByText("Active key · private-key-id")).toBeVisible();
  expect(writes).toEqual([]);
});

test("restore links resolve a saved backup on any page and never reuse confirmation", async ({
  page,
  context,
}) => {
  await fixtures(context);
  const { backups, actions } = await backupFixture(context, 11);
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await page.goto("/#/settings/backups");
  await button("Next").click();
  await expect(page).toHaveURL(/#\/settings\/backups\/page\/2$/);
  await button("Restore").click();
  const review = page.getByRole("dialog", { name: "Restore database?" });
  const field = review.getByLabel("Type RESTORE to confirm");
  const confirm = review.getByRole("button", { name: "Restore database" });
  await expect(page).toHaveURL("/#/settings/backups/restore/" + backups[10].id);
  await page.reload();
  await expect(review).toBeVisible();
  await expect(review.getByText("Mail and OpenAI", { exact: true })).toBeVisible();
  await expect(review).toContainText("mail and OpenAI settings");
  await field.fill("RESTORE");
  await expect(confirm).toBeEnabled();
  await page.evaluate((id) => {
    const staleForm = document.querySelector<HTMLFormElement>("dialog form");
    location.hash = "#/settings/backups/restore/" + id;
    staleForm?.requestSubmit();
  }, backups[0].id);
  await expect(field).toHaveValue("");
  await expect(confirm).toBeDisabled();
  await page.goBack();
  await expect(page).toHaveURL("/#/settings/backups/restore/" + backups[10].id);
  await expect(confirm).toBeDisabled();
  await button("Cancel").click();
  await expect(page).toHaveURL(/#\/settings\/backups\/page\/2$/);
  await page.goto("/#/settings/backups/restore/missing");
  await expect(page.getByRole("alert")).toContainText("no longer available");
  await expect(review).toHaveCount(0);
  expect(actions).toEqual([]);
});
