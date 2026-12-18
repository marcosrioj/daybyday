import { test, expect, type BrowserContext } from "@playwright/test";
import type {
  Item,
  McpGrant,
  McpGrantRequest,
} from "../src/shared/types/contracts";

const sentinel = "Prepare review <script>oops()</script>";
const backupId = "59666225-0a32-41ad-abc0-f02cf9ab1a79";
const disabledGrant: McpGrant = {
  enabled: false,
  remoteEndpoint: null,
  keyId: null,
  scopes: [],
  createdUtc: null,
  expiresUtc: null,
};
async function fixtures(context: BrowserContext, initialKey?: string) {
  let unlocked = false;
  let initialized = !initialKey;
  const items: Item[] = [];
  const csrf = "unit-test";
  await context.route("**/api/**", async (route) => {
    const req = route.request(),
      path = new URL(req.url()).pathname;
    const ok = (json: unknown) => route.fulfill({ json });
    if (req.method() !== "GET" && req.headers()["x-csrf"] !== csrf)
      return route.fulfill({ status: 403 });
    if (path === "/api/webauthn/options")
      return ok({ required: false, options: null });
    if (path === "/api/session")
      return ok({ unlocked, initialized, csrf, idleMinutes: 5 });
    if (path === "/api/session/setup" && !initialized) {
      initialized = true;
      unlocked = true;
      return ok(initialKey);
    }
    if (path === "/api/session/unlock") {
      unlocked = true;
      return ok(true);
    }
    if (!unlocked) return route.fulfill({ status: 401 });
    if (path === "/api/session/lock") {
      unlocked = false;
      return ok(true);
    }
    if (path === "/api/session/activity") return ok(true);
    if (path === "/api/mcp-access")
      return ok(
        initialKey
          ? {
              enabled: true,
              keyId: "initial",
              scopes: ["today:read"],
              createdUtc: "2026-12-17T16:00:00Z",
              expiresUtc: null,
            }
          : disabledGrant,
      );
    if (path.startsWith("/api/planning/tasks")) {
      if (req.method() === "GET") return ok(items);
      const body = req.postDataJSON() as Item;
      if (!body.version) items.push({ ...body, version: 1 });
      else
        items.splice(
          items.findIndex((i) => i.id === body.id),
          1,
          { ...body, version: body.version + 1 },
        );
      return ok(body.id);
    }
    if (path === "/api/operations/backups")
      return ok({
        path: "/tmp/day-by-day-test/backups",
        hours: 6,
        items: [
          {
            id: backupId,
            requestedUtc: "2026-12-17T08:00:00Z",
            completedUtc: "2026-12-17T08:01:00Z",
            sizeBytes: 100000,
            status: "completed",
          },
        ],
      });
    if (path === "/api/automation/routines")
      return ok([
        {
          id: "routine-test",
          name: "Plan my day",
          kind: "plan",
          zone: "America/Vancouver",
          cron: "0 8 * * *",
          paused: true,
          version: 1,
          nextUtc: [],
        },
      ]);
    return ok([]);
  });
  return () => {
    unlocked = false;
  };
}
for (const width of [360, 768, 1440]) {
  test("vault and workspace " + width, async ({ context, page }, info) => {
    const errors: string[] = [];
    page.on("pageerror", (error) => errors.push(error.name));
    await fixtures(context);
    await page.setViewportSize({ width, height: 900 });
    await page.emulateMedia({
      colorScheme: width === 768 ? "dark" : "light",
      reducedMotion: "reduce",
    });
    const shot = async (name: string) => {
      await page.evaluate(() => document.fonts.ready);
      expect(
        await page.evaluate(() => document.documentElement.scrollWidth),
      ).toBeLessThanOrEqual(width);
      await page.screenshot({
        path: info.outputPath(name + ".png"),
        fullPage: true,
      });
    };
    await page.goto("/");
    await expect(page.getByLabel("Passphrase")).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("lang", "en-CA");
    await shot("locked");
    await page
      .getByLabel("Passphrase")
      .fill("DBD-SYNTHETIC fixture passphrase !");
    await page.keyboard.press("Enter");
    const input = page.getByLabel("New task", { exact: true });
    await input.fill(sentinel);
    await input.press("Enter");
    const title = page.getByText(sentinel, { exact: true });
    await expect(title).toBeVisible();
    await shot("today");
    await page.locator(".title").focus();
    await page.keyboard.press("Enter");
    await expect(page.getByRole("dialog")).toBeVisible();
    await shot("editor");
    await page.keyboard.press("Escape");
    await expect(page.getByRole("dialog")).toHaveCount(0);
    await expect(page.locator(".title")).toBeFocused();
    await page.keyboard.press("Control+k");
    await expect(page.getByRole("dialog").getByRole("textbox")).toBeFocused();
    await page.keyboard.press("Escape");
    expect(
      await page.evaluate(
        () => JSON.stringify(localStorage) + JSON.stringify(sessionStorage),
      ),
    ).not.toContain("Prepare review");
    async function go(name: string) {
      if (width < 1280)
        await page.getByRole("button", { name: "Menu", exact: true }).click();
      await page
        .getByRole("navigation")
        .getByRole("button", { name, exact: true })
        .click();
    }
    await go("Calendar");
    await shot("calendar");
    await go("Routines");
    await expect(page.getByText("Plan my day")).toBeVisible();
    await shot("routine");
    await go("Settings");
    await page.getByRole("button", { name: "Backups" }).click();
    await expect(page.getByText("Local backup")).toBeVisible();
    await shot("backup");
    await page.getByRole("button", { name: "Rehearse recovery" }).click();
    await expect(page.getByRole("dialog")).toContainText(
      `./daybyday restore --dry-run ${backupId} --kit "$HOME/DayByDay/kit"`,
    );
    await page.keyboard.press("Escape");
    await page.getByRole("button", { name: "MCP access" }).click();
    await expect(page.getByText("Local MCP is running.")).toBeVisible();
    await expect(page.getByText("No active key")).toBeVisible();
    await expect(
      page.getByText("./daybyday tunnel configure --hostname <hostname>"),
    ).toBeVisible();
    await expect(page.getByText(/Remote endpoint/)).toHaveCount(0);
    await shot("mcp");
    await go("Today");
    const second = await context.newPage();
    await second.goto("/");
    await expect(second.getByText(sentinel, { exact: true })).toBeVisible();
    await second.getByRole("button", { name: "Lock", exact: true }).click();
    await expect(page.getByLabel("Passphrase")).toBeVisible();
    await expect(title).toHaveCount(0);
    expect(errors).toEqual([]);
  });
}

test("background pages re-check session and discard forms after expiry", async ({
  context,
  page,
}) => {
  const expire = await fixtures(context);
  await page.goto("/");
  await page.getByLabel("Passphrase").fill("DBD-SYNTHETIC temporary value");
  await page.keyboard.press("Enter");
  const input = page.getByRole("textbox", { name: "New task", exact: true });
  await input.fill("DBD-SYNTHETIC draft");
  const tab = await context.newPage();
  await tab.goto("/");
  await expect(
    tab.getByRole("textbox", { name: "New task", exact: true }),
  ).toBeVisible();
  expire();
  await Promise.all(
    [tab, page].map((p) =>
      p.evaluate(() =>
        window.dispatchEvent(
          new PageTransitionEvent("pageshow", { persisted: true }),
        ),
      ),
    ),
  );
  for (const p of [tab, page]) {
    await expect(p.getByLabel("Passphrase")).toBeVisible();
    await expect(p.locator("#capture")).toHaveCount(0);
    expect(await p.content()).not.toContain("DBD-SYNTHETIC");
  }
});
test("task completion, undo, details and private local search", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.goto("/");
  await page.getByLabel("Passphrase").fill("DBD-SYNTHETIC temporary value");
  await page.keyboard.press("Enter");
  const input = page.getByRole("textbox", { name: "New task", exact: true });
  await input.fill("Appointment");
  await input.press("Enter");
  await page.getByRole("button", { name: /Complete or reopen/ }).click();
  await expect(page.getByText("Appointment", { exact: true })).toHaveCount(0);
  await page.getByRole("button", { name: "Undo", exact: true }).click();
  await page.getByText("Appointment", { exact: true }).click();
  await page.getByLabel("Content").fill("DBD-SYNTHETIC journal");
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await page.keyboard.press("Control+k");
  await page.getByRole("dialog").getByRole("textbox").fill("journal");
  await expect(
    page.getByRole("dialog").getByText("Appointment", { exact: true }),
  ).toBeVisible();
  expect(page.url()).not.toContain("journal");
});
test("session lock wins over an in-flight mutation", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.goto("/");
  await page.getByLabel("Passphrase").fill("DBD-SYNTHETIC temporary value");
  await page.keyboard.press("Enter");
  let done: () => void = () => {};
  const hold = new Promise<void>((resolve) => {
    done = resolve;
  });
  await page.route("**/api/planning/tasks", async (route) => {
    await hold;
    await route.fulfill({ json: "mock" });
  });
  const input = page.getByRole("textbox", { name: "New task", exact: true });
  await input.fill("DBD-SYNTHETIC");
  const started = page.waitForRequest(
    (r) => r.url().endsWith("/api/planning/tasks") && r.method() === "POST",
  );
  await input.press("Enter");
  await started;
  await page.getByRole("button", { name: "Lock", exact: true }).click();
  done();
  await expect(page.getByLabel("Passphrase")).toBeVisible();
  expect(await page.content()).not.toContain("DBD-SYNTHETIC");
  await expect(page.getByText("Saved")).toHaveCount(0);
});

test("synthetic day with conflicts and 200% text size", async ({
  context,
  page,
}, info) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T16:00:00Z"));
  await page.setViewportSize({ width: 1440, height: 900 });
  const common = {
    version: 1,
    description: "",
    listName: "",
    tags: "",
    priority: 0,
    dueDate: "2026-12-17",
    startUtc: null,
    endUtc: null,
    kind: "task",
    recurrence: "none",
    completed: false,
    archived: false,
  };
  const data = [
    {
      id: "a",
      title: "Choose books for the book club",
      listName: "Reading",
      dueDate: "2026-12-16",
    },
    {
      id: "b",
      title: "Draft the workshop agenda",
      listName: "Workshop",
      priority: 3,
    },
    { id: "c", title: "Gather drawing supplies", listName: "Workshop" },
    {
      id: "d",
      title: "Return library books",
      listName: "Reading",
      startUtc: "2026-12-17T23:00:00Z",
    },
    {
      id: "e",
      title: "Workshop planning",
      kind: "event",
      startUtc: "2026-12-17T18:00:00Z",
      endUtc: "2026-12-17T19:00:00Z",
    },
    {
      id: "f",
      title: "Agenda review",
      kind: "event",
      startUtc: "2026-12-17T18:30:00Z",
      endUtc: "2026-12-17T19:00:00Z",
    },
  ].map((row) => ({ ...common, ...row }));
  await page.route("**/api/planning/tasks?*", (route) =>
    route.fulfill({ json: data }),
  );
  await page.goto("/");
  await page.getByLabel("Passphrase").fill("DBD-SYNTHETIC temporary value");
  await page.keyboard.press("Enter");
  await expect(page.getByText("Conflict", { exact: true })).toHaveCount(2);
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({
    path: info.outputPath("schedule.png"),
    fullPage: true,
  });
  await page.setViewportSize({ width: 720, height: 450 });
  await page.evaluate(() => {
    document.documentElement.style.fontSize = "200%";
  });
  expect(
    await page.evaluate(() => document.documentElement.scrollWidth),
  ).toBeLessThanOrEqual(720);
  await page.screenshot({
    path: info.outputPath("large-text.png"),
    fullPage: true,
  });
});

for (const action of ["dismiss", "pagehide", "lock"]) {
  test(
    "vault setup clears its one-time MCP key on " + action,
    async ({ context, page }) => {
      const key = "ab".repeat(32);
      const phrase = "DBD-SYNTHETIC test phrase";
      await fixtures(context, key);
      await page.goto("/");
      await expect(page.getByText(/issues a read-only MCP key/)).toBeVisible();
      await page.getByLabel("Setup code").fill("test-code");
      const recovery = page.getByLabel("Vault recovery key");
      await expect(recovery).toHaveAccessibleDescription(
        /show-key --kit "FOLDER".*kit passphrase only in the terminal/,
      );
      await recovery.fill("test-recovery");
      await page.getByLabel("Passphrase", { exact: true }).fill(phrase);
      await page.getByLabel("Repeat passphrase").fill(phrase);
      await page.getByRole("button", { name: "Create and open" }).click();
      const dialog = page.getByRole("dialog", { name: "Save your MCP key" });
      const secret = dialog.getByLabel("New MCP key");
      await expect(secret).toHaveAttribute("type", "password");
      await expect(secret).toHaveValue(key);
      await expect(dialog).toContainText("today’s counts");
      await expect(dialog).toContainText("no automatic expiry");
      await expect(dialog).toContainText("Settings → MCP access");
      await dialog.getByRole("button", { name: "Show key" }).click();
      await expect(secret).toHaveAttribute("type", "text");
      expect(
        await page.evaluate(() =>
          JSON.stringify([localStorage, sessionStorage]),
        ),
      ).not.toContain(key);
      if (action === "pagehide") {
        await page.evaluate(() => {
          for (const type of ["pagehide", "pageshow"])
            window.dispatchEvent(
              new PageTransitionEvent(type, { persisted: true }),
            );
        });
      } else if (action === "lock") {
        await dialog.getByRole("button", { name: "Lock" }).click();
        await page.getByLabel("Passphrase").fill(phrase);
        await page.getByRole("button", { name: "Open vault" }).click();
      } else {
        await dialog.getByRole("button", { name: "Dismiss" }).click();
      }
      await expect(page.getByLabel("New task", { exact: true })).toBeVisible();
      await expect(dialog).toHaveCount(0);
      expect(await page.content()).not.toContain(key);
      await page.reload();
      await expect(page.getByLabel("New task", { exact: true })).toBeVisible();
      await expect(dialog).toHaveCount(0);
    },
  );
}

test("MCP access confirms key changes and refuses stale replacements", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.setViewportSize({ width: 1440, height: 900 });
  const passphrase = "DBD-SYNTHETIC temporary value";
  const requests: McpGrantRequest[] = [];
  const remoteEndpoint = "https://mcp.example.com/api/mcp";
  let grant = disabledGrant;
  await page.route("**/api/mcp-access", async (route) => {
    const req = route.request();
    if (req.method() === "GET")
      return route.fulfill({ json: { ...grant, remoteEndpoint } });
    const body = req.postDataJSON() as McpGrantRequest;
    requests.push(body);
    if (body.expectedKeyId !== grant.keyId)
      return route.fulfill({
        status: 409,
        json: { errorCode: "revision_conflict" },
      });
    grant = body.enabled
      ? {
          enabled: true,
          keyId: "key-" + requests.length,
          scopes: body.scopes,
          createdUtc: "2026-12-17T16:00:00Z",
          expiresUtc: body.expiresInDays === 0 ? null : "2026-12-18T16:00:00Z",
        }
      : disabledGrant;
    return route.fulfill({
      json: body.enabled ? "test-secret-" + requests.length : "",
    });
  });
  await page.goto("/");
  await page.getByLabel("Passphrase").fill(passphrase);
  await page.keyboard.press("Enter");
  const button = (name: string) =>
    page.getByRole("button", { name, exact: true });
  const dialog = page.getByRole("dialog");
  const secret = dialog.getByLabel("New MCP key");
  async function confirm(name: string) {
    await button(name).click();
    await expect(dialog.getByLabel("Vault passphrase")).toBeFocused();
    await dialog.getByLabel("Vault passphrase").fill(passphrase);
    await dialog.getByRole("button", { name, exact: true }).click();
  }

  await button("Settings").click();
  await button("MCP access").click();
  await expect(
    page.getByText(new URL("/api/mcp", page.url()).href),
  ).toBeVisible();
  await expect(page.getByText(remoteEndpoint)).toBeVisible();
  await expect(page.getByText(/The web interface stays local/)).toBeVisible();
  await expect(page.getByText(/tunnel configure/)).toHaveCount(0);
  await expect(
    page.getByText("Authorization: Bearer <your key>"),
  ).toBeVisible();
  await expect(page.getByRole("checkbox", { checked: true })).toHaveCount(1);
  const counts = page.getByRole("checkbox", { name: /Today’s counts/ });
  await counts.uncheck();
  await expect(button("Generate key")).toBeDisabled();
  await counts.check();
  await button("Generate key").click();
  await dialog.getByLabel("Vault passphrase").fill(passphrase);
  await page.evaluate(() => {
    for (const type of ["pagehide", "pageshow"])
      window.dispatchEvent(new PageTransitionEvent(type, { persisted: true }));
  });
  await expect(page.locator("dialog")).toHaveCount(0);
  await confirm("Generate key");
  await expect(secret).toHaveValue("test-secret-1");
  await expect(secret).toHaveAttribute("type", "password");
  expect(requests[0]).toEqual({
    passphrase,
    enabled: true,
    expectedKeyId: null,
    scopes: ["today:read"],
    expiresInDays: 1,
  });
  await button("Show key").click();
  await expect(secret).toHaveAttribute("type", "text");
  await page.keyboard.press("Escape");
  await expect(secret).toHaveCount(0);
  await expect(page.getByText("Key active")).toBeVisible();

  // Simulate rotation elsewhere before this tab refreshes the displayed metadata.
  grant = {
    ...grant,
    keyId: "other-tab",
    enabled: false,
    scopes: ["planning:read"],
  };
  await confirm("Replace key");
  await expect(page.getByText("Key expired")).toBeVisible();
  await expect(page.getByText("planning:read", { exact: true })).toBeVisible();
  expect(requests[1].expectedKeyId).toBe("key-1");
  await expect(secret).toHaveCount(0);
  await page.getByRole("checkbox", { name: /Edit planning/ }).check();
  await page.getByRole("checkbox", { name: /Read automation/ }).check();
  await page.getByRole("checkbox", { name: /Edit automation/ }).check();
  await page.getByLabel("Key expiry").selectOption("0");
  await confirm("Replace key");
  await expect(secret).toHaveValue("test-secret-3");
  expect(requests[2]).toMatchObject({
    expectedKeyId: "other-tab",
    scopes: [
      "planning:read",
      "planning:write",
      "automation:read",
      "automation:write",
    ],
    expiresInDays: 0,
  });
  await button("Dismiss").click();
  await expect(secret).toHaveCount(0);
  await expect(page.getByText(/Created .*No automatic expiry/)).toBeVisible();
  await button("Revoke key").click();
  await button("Cancel").click();
  expect(requests).toHaveLength(3);
  await confirm("Revoke key");
  await expect(page.getByText("Local MCP is running.")).toBeVisible();
  await expect(page.getByText("No active key")).toBeVisible();
  expect(requests[3]).toMatchObject({
    expectedKeyId: "key-3",
    enabled: false,
    scopes: [],
  });
  expect(await page.content()).not.toContain("test-secret-");
  expect(
    await page.evaluate(() => JSON.stringify([localStorage, sessionStorage])),
  ).not.toMatch(/test-secret-|DBD-SYNTHETIC/);
});
