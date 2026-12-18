import { firefox, expect } from "@playwright/test";
import path from "node:path";
const root = process.argv[2];
const url = "https://localhost:7443";
if (!/^\/tmp\/day test\.[a-zA-Z0-9]{8}$/.test(root)) throw Error("Expected native test fixture");
const launch = (profile) =>
  firefox.launchPersistentContext(path.join(root, profile), {
    headless: true,
    locale: "en-CA",
    viewport: { width: 1440, height: 900 },
  });
const owner = await launch("owner");
try {
  const page = await owner.newPage();
  page.setDefaultTimeout(10000);
  page.on("pageerror", (err) => console.log("Browser exception", err.name));
  page.on("response", (res) => {
    if (!res.ok()) console.log(new URL(res.url()).pathname, res.status());
  });
  await page.goto(url);
  await page.getByLabel("Passphrase").fill("DBD-SYNTHETIC 12 Zebra ! temporary");
  await page.getByRole("button", { name: "Open vault" }).click();
  const title = "Connect your Google account to see your tasks and calendar.";
  await expect(page.getByText(title, { exact: true })).toBeVisible();
  await expect(page.getByLabel("New task", { exact: true })).toHaveCount(0);
  await page.getByRole("button", { name: "Google settings" }).click();
  await expect(page.getByLabel("Client ID", { exact: true })).toBeVisible();
  await expect(page.getByLabel("Client secret")).toHaveAttribute("type", "password");
  await expect(page.getByRole("button", { name: "Connect Google" })).toBeVisible();
  await page.getByRole("navigation").getByRole("button", { name: "Routines", exact: true }).click();
  const dispatched = page.waitForResponse(
    (r) => r.request().method() === "POST" && r.url().endsWith("/run"),
  );
  await page.getByRole("button", { name: "Simulate", exact: true }).first().click();
  const receipt = await dispatched;
  expect(receipt.status()).toBe(202);
  const correlation = await receipt.json();
  const run = page.locator("section").filter({ hasText: correlation });
  await expect(run.getByText("Completed", { exact: true })).toBeVisible({
    timeout: 20000,
  });
  await expect(run.getByText(/Simulation/)).toBeVisible();
  await page.getByRole("navigation").getByRole("button", { name: "Today", exact: true }).click();
  await expect(page.getByText(title, { exact: true })).toBeVisible();
  const outsider = await launch("outsider");
  try {
    const other = await outsider.newPage();
    await other.goto(url);
    await expect(other.getByLabel("Passphrase")).toBeVisible();
    await expect(other.getByText(title)).toHaveCount(0);
    expect(
      await other.evaluate(async () => (await fetch("/api/planning/google-tasks")).status),
    ).toBe(401);
  } finally {
    await outsider.close();
  }
  const second = await owner.newPage();
  await second.goto(url);
  await expect(second.getByText(title, { exact: true })).toBeVisible();
  const locked = second.waitForResponse((r) => r.url() === url + "/api/session/lock");
  await second.getByRole("button", { name: "Lock", exact: true }).click();
  expect((await locked).status()).toBe(200);
  for (const tab of [page, second]) {
    await expect(tab.getByText(title)).toHaveCount(0);
    await expect(tab.getByLabel("Passphrase")).toBeVisible();
  }
  console.log(
    "Firefox HTTPS, disconnected Google account, simulation, session isolation and two-tab lock OK",
  );
} finally {
  await owner.close();
}
