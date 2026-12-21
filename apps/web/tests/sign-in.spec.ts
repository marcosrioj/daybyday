import { createDemo } from "../dev/demo";
import { expect, test, type BrowserContext, type Page } from "@playwright/test";
import { fixtures } from "./fixtures";

const local = "https://localhost:7443";
const remote = "https://daybyday.marcoslima.ca";
const signIn = (page: Page) =>
  page.getByRole("button", { name: "Sign in with Google", exact: true });
const continueAsOwner = (page: Page) => page.getByRole("link", { name: "Continue as demo owner" });
const workspace = (page: Page) => page.getByRole("button", { name: "Open user menu" });
test.use({ serviceWorkers: "block" });

// Serve the production bundle under both HTTPS origins without contacting either installation.
async function installation(context: BrowserContext, origin: string, configured = true) {
  await context.route("**/*", (route) => {
    const { origin: host, pathname } = new URL(route.request().url());
    if (host !== origin) return route.abort();
    if (pathname === "/") return route.fulfill({ path: "dist/index.html" });
    if (/^\/(day\.svg|theme\.js|assets\/[\w.-]+)$/.test(pathname))
      return route.fulfill({ path: "dist" + pathname });
    return route.abort();
  });
  await fixtures(context);
  let destination = "";
  const state = {
    authenticated: false,
    connected: false,
    configured,
    reject: false,
    damaged: false,
    expiresUtc: new Date(Date.now() + 86_400_000).toISOString(),
    privateRequests: [] as string[],
  };
  await context.route("**/api/**", (route) => {
    const req = route.request();
    const { pathname: path, origin: host } = new URL(req.url());
    expect(host).toBe(origin);
    const ok = (json: unknown) => route.fulfill({ json });
    if (path === "/api/session")
      return ok({
        authenticated: state.authenticated,
        configured: state.configured,
        expiresUtc: state.authenticated ? state.expiresUtc : null,
        connected: state.authenticated && state.connected,
        csrf: "unit-test",
        email: state.authenticated ? "owner@example.invalid" : null,
      });
    if (req.method() !== "GET") expect(req.headers()["x-csrf"]).toBe("unit-test");
    if (path === "/api/session/setup" || path === "/api/session/login") {
      expect(req.method()).toBe("POST");
      if (path.endsWith("/setup")) {
        expect(state.configured).toBe(false);
        expect(req.postDataJSON()).toEqual({ clientId: "synthetic", clientSecret: "fixture-only" });
        destination = "/#/today";
      } else {
        expect(state.configured).toBe(true);
        if (state.damaged)
          return route.fulfill({
            status: 422,
            json: { errorCode: "google_setup_invalid", messageError: "private sentinel" },
          });
        destination = req.postDataJSON().returnTo;
        expect(destination).toMatch(/^\/#\/[a-z]+/);
      }
      const query = new URLSearchParams({
        redirect_uri: host + "/api/session/google/callback",
        state: "fixture",
      });
      return ok("https://accounts.google.com/o/oauth2/v2/auth?" + query);
    }
    if (path === "/api/session/google/callback") {
      if (!state.reject) {
        state.authenticated = true;
        if (!state.configured) state.connected = true;
        state.configured = true;
      }
      const next = state.reject ? "/?google=failed&detail=private-sentinel" : destination;
      return route.fulfill({
        contentType: "text/html",
        body: '<meta http-equiv="refresh" content="0; url=' + next + '">',
      });
    }
    if (path === "/api/session/logout") {
      expect(req.method()).toBe("POST");
      expect(state.authenticated).toBe(true);
      state.authenticated = false;
      return ok(true);
    }
    if (!state.authenticated) {
      state.privateRequests.push(path);
      return route.fulfill({ status: 401, json: { errorCode: "access_denied" } });
    }
    return route.fallback();
  });
  return state;
}

for (const origin of [local, remote]) {
  test(
    "first use only offers setup, then opens Today at " + origin,
    async ({ context, page }, info) => {
      const state = await installation(context, origin, false);
      await page.setViewportSize({ width: 360, height: 800 });
      await page.goto(origin + "/#/settings/backups");
      const input = page.getByLabel("Web application client JSON");
      await expect(input).toBeVisible();
      await expect(page.getByText(origin + "/api/session/google/callback")).toBeVisible();
      await expect(workspace(page)).toHaveCount(0);
      await expect(page.getByRole("textbox")).toHaveCount(0);
      await expect(page.getByRole("checkbox")).toHaveCount(0);
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
        360,
      );
      await page.evaluate(() => document.fonts.ready);
      await page.screenshot({ path: info.outputPath("setup.png"), fullPage: true });
      const upload = () =>
        input.setInputFiles({
          name: "sample.json",
          mimeType: "application/json",
          buffer: Buffer.from(
            JSON.stringify({
              web: { client_id: "synthetic", client_secret: "fixture-only" },
              ignored: "sample",
            }),
          ),
        });
      state.reject = true;
      await upload();
      await signIn(page).click();
      await continueAsOwner(page).click();
      await expect(page.getByRole("alert")).toBeVisible();
      await expect(page.locator("body")).not.toContainText("private-sentinel");
      expect(new URL(page.url()).search).toBe("");
      await expect(input).toHaveValue("");
      state.reject = false;
      await upload();
      await signIn(page).press("Enter");
      await continueAsOwner(page).click();
      await expect(page.getByRole("heading", { name: "Today", exact: true })).toBeVisible();
      await expect(page).toHaveURL(origin + "/#/today");
      expect(
        await page.evaluate(() => JSON.stringify([localStorage, sessionStorage])),
      ).not.toContain("fixture-only");
      expect(state.privateRequests).toEqual([]);
    },
  );

  test("saved client, deep link and sign out at " + origin, async ({ context, page }, info) => {
    const state = await installation(context, origin);
    await page.goto(origin + "/#/questions");
    await expect(signIn(page)).toBeVisible();
    await expect(page.getByRole("button")).toHaveCount(1);
    await expect(page.locator("input")).toHaveCount(0);
    await expect(page.locator("body")).not.toContainText("owner@example.invalid");
    await page.evaluate(() => document.fonts.ready);
    await page.screenshot({ path: info.outputPath("sign-in.png") });
    await signIn(page).click();
    await continueAsOwner(page).click();
    await expect(page.getByRole("heading", { name: "Questions", exact: true })).toBeVisible();
    await expect(page.getByText("Updated via MCP", { exact: true })).toBeVisible();
    const other = await context.newPage();
    await other.goto(origin + "/#/activity");
    await expect(other.getByText("Move the workshop to Friday morning.")).toBeVisible();
    await workspace(page).click();
    await page.getByRole("button", { name: "Sign out" }).click();
    for (const tab of [page, other]) {
      await expect(signIn(tab)).toBeVisible();
      await expect(workspace(tab)).toHaveCount(0);
      await expect(tab.locator("body")).not.toContainText("Move the workshop");
      await expect(tab.locator("body")).not.toContainText("Updated via MCP");
      await expect(tab).toHaveURL(origin + "/");
    }
    expect(state.privateRequests).toEqual([]);
  });
}

test("a protected 401 removes the private page and aborts its requests", async ({
  context,
  page,
}) => {
  const state = await installation(context, local);
  state.authenticated = true;
  await page.goto(local + "/#/questions");
  await expect(page.getByText("Updated via MCP", { exact: true })).toBeVisible();
  state.authenticated = false;
  await page.getByRole("button", { name: "Refresh questions" }).click();
  await expect(signIn(page)).toBeVisible();
  await expect(page.getByText("Updated via MCP", { exact: true })).toHaveCount(0);
  await expect(page).toHaveURL(local + "/");
});

test("a full installation and a sign-up limit are told apart and the markers leave the address", async ({
  context,
  page,
}) => {
  const state = await installation(context, remote);
  await page.goto(remote + "/?google=full&detail=private-sentinel");
  await expect(page.getByRole("alert")).toContainText("reached its limit of members");
  await expect(page.locator("body")).not.toContainText("private-sentinel");
  expect(new URL(page.url()).search).toBe("");
  await page.goto(remote + "/?google=limited");
  await expect(page.getByRole("alert")).toContainText("Too many new accounts were created");
  await expect(signIn(page)).toBeEnabled();
  expect(state.privateRequests).toEqual([]);
});

test("the privacy statement opens before sign-in and leads back", async ({ context, page }) => {
  const state = await installation(context, remote);
  await page.goto(remote);
  await page.getByRole("link", { name: "Privacy statement" }).click();
  await expect(page.getByRole("heading", { name: "Privacy statement", level: 2 })).toBeVisible();
  await expect(page.getByRole("heading", { name: "What the owner can see" })).toBeVisible();
  await expect(signIn(page)).toHaveCount(0);
  await page.getByRole("link", { name: "Back to sign in" }).click();
  await expect(signIn(page)).toBeVisible();
  expect(state.privateRequests).toEqual([]);
});

test("a damaged client never offers anonymous replacement", async ({ context, page }) => {
  const state = await installation(context, remote);
  state.damaged = true;
  await page.goto(remote);
  await signIn(page).click();
  await expect(page.getByRole("alert")).toContainText("host computer");
  await expect(page.locator("body")).not.toContainText("private sentinel");
  await expect(page.locator("input")).toHaveCount(0);
  expect(state.privateRequests).toEqual([]);
});

test("session expiry closes the workspace without waiting for the next API poll", async ({
  context,
  page,
}) => {
  const state = await installation(context, local);
  state.authenticated = true;
  await page.clock.install({ time: new Date("2026-12-18T15:00:00Z") });
  state.expiresUtc = "2026-12-18T15:00:12Z";
  await page.goto(local + "/#/questions");
  await expect(page.getByText("Updated via MCP", { exact: true })).toBeVisible();
  state.authenticated = false;
  await page.clock.fastForward(13_000);
  await expect(signIn(page)).toBeVisible();
  await expect(page).toHaveURL(local + "/");
  await expect(page.getByText("Updated via MCP", { exact: true })).toHaveCount(0);
});

test("a remote owner gets host guidance for ChatGPT sign-in", async ({ context, page }) => {
  const state = await installation(context, remote);
  state.authenticated = true;
  const demo = createDemo("2026-12-18");
  await page.route("**/api/openai", async (route) => {
    const response = await demo(new Request(route.request().url()));
    return route.fulfill({ json: await response.json() });
  });
  await page.goto(remote + "/#/settings/openai");
  const panel = page.getByRole("region", { name: "ChatGPT plan", exact: true });
  await expect(panel).toContainText("https://localhost:7443/");
  await expect(panel.getByRole("button", { name: "Sign in with ChatGPT" })).toHaveCount(0);
});
