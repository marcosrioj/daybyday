import { expect, test, type BrowserContext, type Page } from "@playwright/test";
import { backupFixture } from "./backup-fixture";
import { encryption, fixtures } from "./fixtures";
import type { Encryption } from "../src/shared/types/contracts";

const status = "**/api/encryption";
const alert = (page: Page) =>
  page.getByRole("main").getByRole("alert").filter({ hasText: "not encrypted yet" });
const change = (page: Page) => page.getByRole("dialog", { name: /your key\?$/ });
const button = (page: Page, name: string) => page.getByRole("button", { name, exact: true });

// The key of one user on the server. Each change is held until the test lets it end.
async function keyOf(context: BrowserContext, start: Partial<Encryption>) {
  await fixtures(context);
  const state = {
    now: encryption(start),
    refusal: "",
    changes: 0,
    finish: () => {},
  };
  await context.route(status, (route) => route.fulfill({ json: state.now }));
  await context.route(status + "/key", async (route) => {
    const request = route.request();
    expect(request.method()).toBe("POST");
    expect(request.headers()["x-csrf"]).toBe("unit-test");
    expect(request.postData()).toBeNull();
    state.changes++;
    await new Promise<void>((resolve) => (state.finish = resolve));
    if (state.refusal)
      return route.fulfill({
        status: 409,
        json: { errorCode: state.refusal, messageError: "private sentinel" },
      });
    state.now = encryption({
      changedUtc: "2026-12-24T16:00:00Z",
      nextChangeUtc: "2027-01-24T16:00:00Z",
    });
    return route.fulfill({ json: true });
  });
  return state;
}

test("an account from before encryption is told where its questions are and creates its key once", async ({
  context,
  page,
}, info) => {
  const key = await keyOf(context, { encrypted: false });
  await backupFixture(context, 1);
  for (const [path, heading] of [
    ["today", "Today"],
    ["questions", "Knowledge"],
    ["activity", "Activity"],
    ["settings/mcp", "Settings"],
    ["settings/backups", "Settings"],
  ]) {
    await page.goto("/#/" + path);
    await expect(page.getByRole("heading", { level: 1, name: heading })).toBeVisible();
    await expect(alert(page)).toHaveCount(1);
  }
  await page.goto("/#/questions/new");
  await expect(page.getByRole("dialog", { name: "New question" })).toContainText(
    "not encrypted yet. Create your key under Settings → Encryption",
  );
  await page.goto("/#/questions");
  await expect(page.getByRole("link", { name: "Not encrypted yet" })).toBeVisible();
  await page.screenshot({ path: info.outputPath("alert.png") });

  // The link leads to the one page that says it itself.
  await alert(page).getByRole("link", { name: "Create your key in Settings" }).click();
  await expect(page).toHaveURL("/#/settings/encryption");
  await expect(alert(page)).toHaveCount(0);
  const panel = page.getByRole("region", { name: "Your encryption key" });
  await expect(panel).toContainText("kept as plain text");
  await expect(panel.getByText("Off", { exact: true })).toBeVisible();

  // Opening and leaving the question changes nothing.
  await button(page, "Create key").click();
  await expect(page).toHaveURL("/#/settings/encryption/change");
  await expect(change(page)).toContainText("the backups saved here");
  await page.keyboard.press("Escape");
  await expect(change(page)).toHaveCount(0);
  await page.goBack();
  await page.goForward();
  expect(key.changes).toBe(0);

  await button(page, "Create key").click();
  await page.screenshot({ path: info.outputPath("create.png") });
  await change(page).getByRole("button", { name: "Create key" }).click();
  await expect(change(page).getByRole("status")).toContainText("Encrypting");
  // The question stays until the server answers, and a second click sends nothing.
  await page.keyboard.press("Escape");
  await expect(change(page).getByRole("button", { name: "Create key" })).toBeDisabled();
  key.finish();
  await expect(change(page)).toHaveCount(0);
  await expect(panel.getByRole("status")).toContainText("encrypted with your new key");
  await expect(panel.getByText("On", { exact: true })).toBeVisible();
  await expect(panel.locator("time").last()).toHaveAttribute("datetime", "2027-01-24T16:00:00Z");
  await expect(button(page, "Change key")).toBeDisabled();
  expect(key.changes).toBe(1);

  await page
    .getByRole("navigation", { name: "Main" })
    .getByRole("button", { name: "Knowledge" })
    .click();
  await expect(page.getByRole("link", { name: "Encrypted", exact: true })).toBeVisible();
  await expect(alert(page)).toHaveCount(0);
});

test("a new account is encrypted from the start, and a refused change keeps the key it has", async ({
  context,
  page,
}) => {
  const key = await keyOf(context, {});
  await page.goto("/#/questions/new");
  await expect(page.getByRole("dialog", { name: "New question" })).toContainText(
    "Your question and answer are encrypted with your key.",
  );
  await page.goto("/#/settings/encryption");
  await expect(page.getByRole("main").getByRole("alert")).toHaveCount(0);
  const panel = page.getByRole("region", { name: "Your encryption key" });
  await expect(panel).toContainText("the key your account started with");
  await expect(panel).toContainText("Any time");
  await button(page, "Change key").click();
  await expect(change(page)).toContainText("deletes the old key");

  // Another tab changed it first. The server decides, and nothing it says beyond the code is shown.
  key.refusal = "key_change_too_soon";
  await change(page).getByRole("button", { name: "Change key" }).click();
  await expect.poll(() => key.changes).toBe(1);
  key.finish();
  await expect(change(page).getByRole("alert")).toContainText("once a month");
  await expect(page.locator("body")).not.toContainText("private sentinel");
  await expect(panel).toContainText("the key your account started with");

  // A saved link to the question asks nothing while the key may not change.
  key.now = encryption({
    changedUtc: "2026-12-24T16:00:00Z",
    nextChangeUtc: "2027-01-24T16:00:00Z",
  });
  await page.goto("/#/settings/encryption/change");
  await page.reload();
  await expect(button(page, "Change key")).toBeDisabled();
  await expect(change(page)).toHaveCount(0);
  expect(key.changes).toBe(1);
});

test("an installation that runs with another key says so instead of offering a new one", async ({
  context,
  page,
}) => {
  const key = await keyOf(context, { available: false });
  await page.goto("/#/questions");
  await expect(page.getByRole("main").getByRole("alert").first()).toContainText(
    "runs with another key",
  );
  await page.goto("/#/settings/encryption");
  const panel = page.getByRole("region", { name: "Your encryption key" });
  await expect(panel.getByText("Unavailable", { exact: true })).toBeVisible();
  await expect(panel.getByRole("alert")).toContainText("Nothing is lost");
  await expect(button(page, "Change key")).toBeDisabled();
  expect(key.changes).toBe(0);
});

test("a state that cannot be read is not shown as unencrypted", async ({ context, page }) => {
  await fixtures(context);
  await context.route(status, (route) => route.fulfill({ status: 503, json: {} }));
  await page.goto("/#/questions");
  await expect(page.getByRole("heading", { name: "Questions and answers" })).toBeVisible();
  await expect(alert(page)).toHaveCount(0);
  await expect(page.getByRole("link", { name: /encrypted/i })).toHaveCount(0);
  await page.goto("/#/settings/encryption");
  await expect(page.getByRole("alert")).toContainText("Could not refresh");
  await expect(page.getByRole("region", { name: "What is encrypted" })).toBeVisible();
});

for (const [width, colorScheme] of [
  [320, "dark"],
  [768, "light"],
  [1440, "light"],
  [1440, "dark"],
] as const)
  for (const encrypted of [false, true])
    test(`encryption pages fit ${width} px in ${colorScheme} ${encrypted ? "with" : "without"} a key`, async ({
      context,
      page,
    }, info) => {
      await keyOf(context, {
        encrypted,
        changedUtc: encrypted ? "2026-11-20T16:00:00Z" : null,
      });
      await backupFixture(context, 1);
      await page.setViewportSize({ width, height: 900 });
      await page.emulateMedia({ colorScheme, reducedMotion: "reduce" });
      for (const path of ["today", "questions", "activity", "settings/mcp", "settings/backups"]) {
        await page.goto("/#/" + path);
        const link = page.getByRole("link", { name: "Create your key in Settings" });
        await expect(link).toHaveCount(encrypted ? 0 : 1);
        if (!encrypted) expect((await link.boundingBox())!.height).toBeGreaterThanOrEqual(44);
        await fits(page, width);
        await page.screenshot({ path: info.outputPath(`${path.replace("/", "-")}.png`) });
      }
      await page.goto("/#/settings/encryption");
      await expect(page.getByRole("region", { name: "Your encryption key" })).toBeVisible();
      await fits(page, width);
      await page.screenshot({ path: info.outputPath("encryption.png"), fullPage: true });
      await button(page, encrypted ? "Change key" : "Create key").click();
      await expect(change(page)).toBeVisible();
      await fits(page, width);
      await page.screenshot({ path: info.outputPath("question.png") });
    });

async function fits(page: Page, width: number) {
  await expect(page.getByRole("main").getByText("Loading")).toHaveCount(0);
  await page.evaluate(() => document.fonts.ready);
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
    width,
  );
}
