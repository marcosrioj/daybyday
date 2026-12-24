import { expect, test, type BrowserContext, type Page } from "@playwright/test";
import { fixtures, user } from "./fixtures";

const local = "https://localhost:7443";
const remote = "https://daybyday.example.test";
const signIn = (page: Page) =>
  page.getByRole("button", { name: "Sign in with Google", exact: true });
const continueAsUser = (page: Page) => page.getByRole("link", { name: "Continue as demo user" });
const workspace = (page: Page) => page.getByRole("button", { name: "Open user menu" });
test.use({ serviceWorkers: "block" });

// Serve the production bundle under both HTTPS origins without contacting either installation.
async function installation(context: BrowserContext, origin: string, configured = true) {
  await context.route("**/*", (route) => {
    const { origin: host, pathname } = new URL(route.request().url());
    if (host !== origin) return route.abort();
    if (pathname === "/") return route.fulfill({ path: "dist/index.html" });
    if (["/privacy", "/terms"].includes(pathname))
      return route.fulfill({ path: `dist${pathname}.html` });
    if (/^\/(day\.svg|theme\.js|assets\/[\w.-]+)$/.test(pathname))
      return route.fulfill({ path: "dist" + pathname });
    return route.abort();
  });
  await fixtures(context);
  let destination = "";
  const state = {
    authenticated: false,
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
        expiresUtc: state.authenticated ? state.expiresUtc : null,
        csrf: user.csrf,
        email: state.authenticated ? user.email : null,
        role: state.authenticated ? user.role : null,
        providers: state.configured ? user.providers : [],
      });
    if (req.method() !== "GET") expect(req.headers()["x-csrf"]).toBe("unit-test");
    if (path === "/api/session/login") {
      expect(req.method()).toBe("POST");
      expect(state.configured).toBe(true);
      if (state.damaged)
        return route.fulfill({
          status: 422,
          json: { errorCode: "provider_not_configured", messageError: "private sentinel" },
        });
      expect(req.postDataJSON().provider).toBe("google");
      destination = req.postDataJSON().returnTo;
      expect(destination).toMatch(/^\/#\/[a-z]+/);
      const query = new URLSearchParams({
        redirect_uri: host + "/api/session/google/callback",
        state: "fixture",
      });
      return ok("https://accounts.google.com/o/oauth2/v2/auth?" + query);
    }
    if (path === "/api/session/google/callback") {
      if (!state.reject) {
        state.authenticated = true;
      }
      const next = state.reject ? "/?signin=failed&detail=private-sentinel" : destination;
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
    "a host without a sign-in provider explains it and offers nothing to type at " + origin,
    async ({ context, page }, info) => {
      const state = await installation(context, origin, false);
      await page.setViewportSize({ width: 360, height: 800 });
      await page.goto(origin + "/#/settings/backups");
      await expect(page.getByRole("status")).toContainText("Nobody can sign in yet");
      await expect(page.getByRole("button")).toHaveCount(0);
      await expect(workspace(page)).toHaveCount(0);
      await expect(page.locator("input")).toHaveCount(0);
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
        360,
      );
      await page.evaluate(() => document.fonts.ready);
      await page.screenshot({ path: info.outputPath("not-configured.png"), fullPage: true });
      expect(state.privateRequests).toEqual([]);
    },
  );

  test("deep link and sign out at " + origin, async ({ context, page }, info) => {
    const state = await installation(context, origin);
    await page.goto(origin + "/#/questions");
    await expect(signIn(page)).toBeVisible();
    await expect(page.getByRole("button")).toHaveCount(1);
    await expect(page.locator("input")).toHaveCount(0);
    await expect(page.locator("body")).not.toContainText(user.email);
    await page.evaluate(() => document.fonts.ready);
    await page.screenshot({ path: info.outputPath("sign-in.png") });
    await signIn(page).click();
    await continueAsUser(page).click();
    await expect(page.getByRole("heading", { name: "Knowledge", exact: true })).toBeVisible();
    await expect(page.getByText("Updated via MCP - Claude", { exact: true })).toBeVisible();
    const other = await context.newPage();
    await other.goto(origin + "/#/activity");
    await expect(other.getByText("Move the workshop to Friday morning.")).toBeVisible();
    await workspace(page).click();
    await page.getByRole("button", { name: "Sign out" }).click();
    for (const tab of [page, other]) {
      await expect(signIn(tab)).toBeVisible();
      await expect(workspace(tab)).toHaveCount(0);
      await expect(tab.locator("body")).not.toContainText("Move the workshop");
      await expect(tab.locator("body")).not.toContainText("Updated via MCP - Claude");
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
  await expect(page.getByText("Updated via MCP - Claude", { exact: true })).toBeVisible();
  state.authenticated = false;
  await page.getByRole("button", { name: "Refresh questions" }).click();
  await expect(signIn(page)).toBeVisible();
  await expect(page.getByText("Updated via MCP - Claude", { exact: true })).toHaveCount(0);
  await expect(page).toHaveURL(local + "/");
});

test("a full installation and a sign-up limit are told apart and the markers leave the address", async ({
  context,
  page,
}) => {
  const state = await installation(context, remote);
  await page.goto(remote + "/?signin=full&detail=private-sentinel");
  await expect(page.getByRole("alert")).toContainText("reached its limit of accounts");
  await expect(page.locator("body")).not.toContainText("private-sentinel");
  expect(new URL(page.url()).search).toBe("");
  await page.goto(remote + "/?signin=limited");
  await expect(page.getByRole("alert")).toContainText("Too many new accounts were created");
  await expect(signIn(page)).toBeEnabled();
  // Without its installation key the host could not encrypt what a new account writes, so it creates none.
  await page.goto(remote + "/?signin=unavailable");
  await expect(page.getByRole("alert")).toContainText("runs without its encryption key");
  expect(state.privateRequests).toEqual([]);
});

for (const [name, path, heading] of [
  ["Privacy statement", "/privacy", "What others can see"],
  ["Terms of service", "/terms", "What is not allowed"],
] as const)
  test(`the ${name.toLowerCase()} has a public address that opens with and without a session`, async ({
    context,
    page,
  }, info) => {
    const state = await installation(context, remote);
    await page.goto(remote);
    await page.getByRole("link", { name }).click();
    await expect(page).toHaveURL(remote + path);
    await expect(page.getByRole("heading", { name, level: 2 })).toBeVisible();
    await expect(page.getByRole("heading", { name: heading })).toBeVisible();
    await expect(signIn(page)).toHaveCount(0);
    await page.screenshot({ path: info.outputPath("public-page.png") });
    await page.getByRole("link", { name: "Back to DayByDay" }).click();
    await expect(signIn(page)).toBeVisible();
    state.authenticated = true;
    await page.goto(remote + path);
    await expect(page.getByRole("heading", { name, level: 2 })).toBeVisible();
    await expect(workspace(page)).toHaveCount(0);
    expect(state.privateRequests).toEqual([]);
  });

test("the public pages can be read without running scripts", async ({ browser }) => {
  const context = await browser.newContext({ javaScriptEnabled: false });
  await installation(context, remote);
  const page = await context.newPage();
  await page.goto(remote + "/privacy");
  await expect(page).toHaveTitle("Privacy policy - DayByDay");
  for (const name of [
    "Google user data it accesses, and why",
    "Limits on the use of Google user data",
    "Who receives it",
    "How it is protected",
    "Keeping, copying and deleting",
  ])
    await expect(page.getByRole("heading", { name })).toBeVisible();
  await page.goto(remote + "/terms");
  await expect(page).toHaveTitle("Terms of service - DayByDay");
  await expect(page.getByRole("heading", { name: "What is not allowed" })).toBeVisible();
  await context.close();
});

test("a provider that stopped working is explained without private details", async ({
  context,
  page,
}) => {
  const state = await installation(context, remote);
  state.damaged = true;
  await page.goto(remote);
  await signIn(page).click();
  await expect(page.getByRole("alert")).toContainText("not set up on this host");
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
  await expect(page.getByText("Updated via MCP - Claude", { exact: true })).toBeVisible();
  state.authenticated = false;
  await page.clock.fastForward(13_000);
  await expect(signIn(page)).toBeVisible();
  await expect(page).toHaveURL(local + "/");
  await expect(page.getByText("Updated via MCP - Claude", { exact: true })).toHaveCount(0);
});

test("a rejected sign-in returns to the sign-in page", async ({ context, page }) => {
  const state = await installation(context, remote);
  state.reject = true;
  await page.goto(remote);
  await signIn(page).click();
  await continueAsUser(page).click();
  await expect(page.getByRole("alert")).toContainText("could not confirm sign-in");
  await expect(page.locator("body")).not.toContainText("private-sentinel");
  await expect(signIn(page)).toBeEnabled();
});

test("a second provider gets its own button without any change here", async ({ context, page }) => {
  await installation(context, remote);
  await context.route("**/api/session", (route) =>
    route.fulfill({
      json: {
        authenticated: false,
        csrf: user.csrf,
        providers: [...user.providers, { id: "example", name: "Example" }],
      },
    }),
  );
  await page.goto(remote);
  await expect(signIn(page)).toBeEnabled();
  await expect(page.getByRole("button", { name: "Sign in with Example" })).toBeEnabled();
});
