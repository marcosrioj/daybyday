import { expect, test } from "@playwright/test";
import { fixtures, integration } from "./fixtures";

test("a user connects and disconnects a provider and stays in Integrations", async ({
  context,
  page,
}, info) => {
  await fixtures(context, { connected: false });
  await page.setViewportSize({ width: 360, height: 780 });
  await page.goto("/#/settings/integrations");
  const google = page.getByRole("region", { name: "Google", exact: true });
  const button = (name: string) => google.getByRole("button", { name, exact: true });
  await expect(google.getByText("Not connected", { exact: true })).toBeVisible();
  await expect(google.getByRole("listitem")).toHaveCount(4);
  await expect(page.locator("input")).toHaveCount(0);
  await expect(page.getByRole("region", { name: "Google sync" })).toHaveCount(0);

  const asked = page.waitForRequest((request) => request.url().endsWith("/google/connect"));
  await button("Connect Google").click();
  expect((await asked).postData()).toBeNull();
  await page.getByRole("link", { name: "Continue as demo user" }).click();
  await expect(page.getByText("Account connected.", { exact: true })).toBeVisible();
  await expect(page).toHaveURL(/#\/settings\/integrations$/);
  expect(new URL(page.url()).search).toBe("");
  await expect(google.getByText("Allowed", { exact: true })).toHaveCount(4);
  await expect(page.getByRole("region", { name: "Google sync" })).toBeVisible();
  await expect(page.getByRole("region", { name: "Import from Google" })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path: info.outputPath("integrations.png"), fullPage: true });

  await button("Disconnect").click();
  const review = page.getByRole("dialog", { name: "Disconnect Google" });
  await expect(review).toContainText("Everything already in DayByDay stays");
  await review.getByRole("button", { name: "Confirm disconnection" }).click();
  await expect(google.getByText("Not connected", { exact: true })).toBeVisible();
  await expect(button("Connect Google")).toBeEnabled();
});

test("each provider shows what it may do and what needs attention", async ({ context, page }) => {
  await fixtures(context);
  let item = integration(true, {
    capabilities: [
      { id: "tasks", granted: true },
      { id: "calendar", granted: true },
      { id: "mail", granted: false },
      { id: "mail_manage", granted: false },
    ],
  });
  await page.route("**/api/integrations", (route) => route.fulfill({ json: [item] }));
  await page.goto("/#/settings/integrations");
  const google = page.getByRole("region", { name: "Google", exact: true });
  await expect(google.getByText("Not allowed", { exact: true })).toHaveCount(2);
  await expect(google.getByRole("button", { name: "Allow the rest" })).toBeEnabled();
  item = integration(true, { needsReconnect: true });
  await page.reload();
  await expect(google).toContainText("no longer accepts the saved access");
  await expect(google.getByRole("button", { name: "Sign in again" })).toBeEnabled();
  item = integration(false, { configured: false });
  await page.reload();
  await expect(google).toContainText("Google is not set up on this host.");
  await expect(google.getByRole("button", { name: "Connect Google" })).toBeDisabled();
});

test("the page lists every provider that the server offers", async ({ context, page }) => {
  await fixtures(context);
  await page.route("**/api/integrations", (route) =>
    route.fulfill({
      json: [
        integration(true),
        integration(false, {
          provider: "example",
          name: "Example",
          capabilities: [{ id: "mail", granted: false }],
        }),
      ],
    }),
  );
  await page.goto("/#/settings/integrations");
  const example = page.getByRole("region", { name: "Example", exact: true });
  await expect(example.getByRole("button", { name: "Connect Example" })).toBeEnabled();
  await expect(example.getByRole("listitem")).toHaveCount(1);
});

test("a failed connection returns to Integrations with safe feedback", async ({
  context,
  page,
}) => {
  await fixtures(context, { connected: false });
  await page.goto("/?integration=failed&detail=private-sentinel");
  await expect(page).toHaveURL(/\/#\/settings\/integrations$/);
  await expect(page.getByRole("alert")).toContainText("The account could not be connected.");
  await expect(page.locator("body")).not.toContainText("private-sentinel");
  await page.goto("/?integration=in-use");
  await expect(page.getByRole("alert")).toContainText("already connected to another user");
  await expect(page.getByRole("button", { name: "Connect Google" })).toBeEnabled();
});
