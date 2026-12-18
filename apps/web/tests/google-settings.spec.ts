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
  const input = schedules.getByLabel("Task schedules client JSON");
  const connect = () =>
    page.waitForRequest(
      (request) => request.url().endsWith("/api/session/google") && request.method() === "POST",
    );

  await expect(page.getByText("Disconnected", { exact: true })).toBeVisible();
  await expect(schedules).toHaveCount(0);
  await page.getByRole("button", { name: "Sign in with Google" }).click();
  await consent.click();
  await expect(schedules).toContainText("read-only access");
  await expect(schedules).toContainText("Use this client for an AI-powered agent");
  await expect(schedules).toContainText("https://localhost:7443/api/session/google/callback");
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);

  const web = { client_id: "schedules", client_secret: "fixture-only" };
  const choose = (data: unknown) =>
    input.setInputFiles({
      name: "schedules.json",
      mimeType: "application/json",
      buffer: Buffer.from(JSON.stringify(data)),
    });
  await choose({ installed: web });
  await signIn.click();
  await expect(schedules.getByRole("alert")).toContainText("OAuth web application client");
  await choose({ web, ignored: "unused" });
  const setup = connect();
  await signIn.click();
  expect((await setup).postDataJSON()).toEqual({
    taskOccurrences: true,
    clientId: web.client_id,
    clientSecret: web.client_secret,
  });
  await consent.click();
  await expect(schedules.getByText("Connected", { exact: true })).toBeVisible();
  await expect(input).toHaveCount(0);
  expect(
    await page.evaluate(() => JSON.stringify(localStorage) + JSON.stringify(sessionStorage)),
  ).not.toContain(web.client_secret);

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
