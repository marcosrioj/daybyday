import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

test("task schedules use a separate read-only Google connection and disconnect with planning", async ({
  context,
  page,
}) => {
  await fixtures(context, false);
  await page.setViewportSize({ width: 360, height: 780 });
  await page.goto("/#/settings/google");
  const schedules = page.getByRole("region", { name: "Task schedules and repeats" });
  const consent = page.getByRole("link", { name: "Continue as demo owner" });
  const signIn = schedules.getByRole("button", { name: "Sign in with Google" });
  const connect = () =>
    page.waitForRequest(
      (request) => request.url().endsWith("/api/session/google") && request.method() === "POST",
    );

  await expect(page.getByText("Disconnected", { exact: true })).toBeVisible();
  await expect(schedules).toHaveCount(0);
  await page.getByRole("button", { name: "Sign in with Google" }).click();
  await consent.click();
  await expect(schedules).toContainText("read-only access");
  // The host holds the clients, so nothing here asks for a client file or secret.
  await expect(schedules.locator('input[type="file"]')).toHaveCount(0);
  await expect(page.getByRole("region", { name: "Google Cloud redirect addresses" })).toContainText(
    "https://localhost:7443/api/session/google/callback",
  );
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);

  const first = connect();
  await signIn.click();
  expect((await first).postDataJSON()).toEqual({ taskOccurrences: true });
  await consent.click();
  await expect(schedules.getByText("Connected", { exact: true })).toBeVisible();

  const renew = connect();
  await signIn.click();
  expect((await renew).postDataJSON()).toEqual({ taskOccurrences: true });
  await consent.click();
  await page.getByRole("button", { name: "Disconnect Google" }).click();
  await expect(page.getByRole("dialog")).toContainText("also disconnects task schedules");
  await page.getByRole("button", { name: "Confirm disconnection" }).click();
  await expect(page.getByText("Disconnected", { exact: true })).toBeVisible();
  await expect(schedules).toHaveCount(0);
});
