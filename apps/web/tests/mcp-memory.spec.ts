import { expect, test, type BrowserContext, type Page } from "@playwright/test";
import { fixtures } from "./fixtures";

const id = "11111111-1111-4111-8111-111111111111";
const connection = (changes: object = {}) => ({
  id,
  clientName: "Planner assistant",
  scopes: ["planning:read", "planning:write", "memory:read", "memory:write"],
  createdUtc: "2026-12-16T20:00:00Z",
  lastUsedUtc: "2026-12-17T19:50:00Z",
  centralMemory: null as boolean | null,
  centralMemoryAskedUtc: null as string | null,
  ...changes,
});
const yes = /^Yes, it is my central memory/;
const no = /^No, only when I ask/;

const noOverflow = (page: Page) =>
  expect
    .poll(() => page.evaluate(() => document.documentElement.scrollWidth - innerWidth))
    .toBeLessThanOrEqual(0);

// The approval page of one request. The answers of the user arrive in the list.
async function approval(context: BrowserContext, page: Page, refuse?: string) {
  await fixtures(context);
  const decisions: unknown[] = [];
  const scopes = ["planning:read", "memory:read", "memory:write"];
  await page.route("**/api/oauth/requests/abc123", async (route) => {
    if (route.request().method() === "POST") {
      decisions.push(route.request().postDataJSON());
      return refuse
        ? route.fulfill({ status: 422, json: { errorCode: refuse } })
        : route.fulfill({ json: "com.example.assistant:/done?code=issued" });
    }
    await route.fulfill({
      json: {
        id: "abc123",
        clientName: "Planner assistant",
        redirectHost: "assistant.example.invalid",
        requested: scopes,
        available: scopes,
        expiresUtc: "2026-12-17T20:10:00Z",
      },
    });
  });
  await page.goto("/#/settings/mcp/connect/abc123");
  return decisions;
}

test("an approval waits for an answer about the central memory, and nothing is selected first", async ({
  page,
  context,
}) => {
  const decisions = await approval(context, page);
  const allow = page.getByRole("button", { name: "Allow" });
  const question = page.getByRole("group", {
    name: "Is DayByDay your central memory for Planner assistant?",
  });
  await expect(question.getByRole("radio")).toHaveCount(2);
  for (const radio of await question.getByRole("radio").all())
    await expect(radio).not.toBeChecked();
  // The page is called Memory, so the answer says that this is where the assistant looks.
  await expect(question).toContainText("look in Memory, your questions and answers,");
  await expect(allow).toBeDisabled();
  await expect(page.getByText("Answer the question above to allow the connection.")).toBeVisible();

  await question.getByRole("radio", { name: yes }).check();
  await expect(allow).toBeEnabled();
  // The questions and answers are the memory, so the page says when the assistant could not use it.
  const warning = question.getByRole("status");
  await expect(warning).toHaveCount(0);
  await page.getByRole("checkbox", { name: /Read questions, answers/ }).uncheck();
  await expect(warning).toContainText("Your questions and answers are the memory.");
  await page.getByRole("checkbox", { name: /Read questions, answers/ }).check();
  await expect(warning).toHaveCount(0);
  expect(decisions).toEqual([]);
  await allow.click();
  await expect
    .poll(() => decisions)
    .toEqual([
      {
        approve: true,
        scopes: ["planning:read", "memory:write", "memory:read"],
        centralMemory: true,
      },
    ]);
});

for (const colorScheme of ["light", "dark"] as const)
  test(`the approval works by keyboard at 320 px in the ${colorScheme} theme`, async ({
    page,
    context,
    browserName,
  }, info) => {
    await page.setViewportSize({ width: 320, height: 900 });
    await page.emulateMedia({ colorScheme, reducedMotion: "reduce" });
    const decisions = await approval(context, page);
    const choice = page.getByRole("radio", { name: yes });
    await expect(choice).toBeVisible();
    await noOverflow(page);
    // WebKit follows the macOS setting that leaves controls out of the Tab order.
    if (browserName === "webkit") await choice.focus();
    else {
      await page.getByRole("checkbox", { name: /shared tags/ }).focus();
      await page.keyboard.press("Tab");
    }
    await expect(choice).toBeFocused();
    await page.keyboard.press("Space");
    await expect(choice).toBeChecked();
    await page.keyboard.press("ArrowDown");
    await expect(page.getByRole("radio", { name: no })).toBeChecked();
    await page.screenshot({
      path: info.outputPath(`approval-320-${colorScheme}.png`),
      fullPage: true,
    });
    await page.getByRole("button", { name: "Allow" }).press("Enter");
    await expect.poll(() => decisions).toHaveLength(1);
    expect(decisions[0]).toMatchObject({ approve: true, centralMemory: false });
  });

test("an approval that the server refuses explains what is missing", async ({ page, context }) => {
  await approval(context, page, "central_memory_required");
  await page.getByRole("radio", { name: no }).check();
  await page.getByRole("button", { name: "Allow" }).click();
  await expect(page.getByRole("alert")).toContainText(
    "Answer if DayByDay is your central memory for this assistant",
  );
  await expect(page.getByRole("button", { name: "Allow" })).toBeEnabled();
});

test("each connected assistant shows its answer and its date, and the user changes it", async ({
  page,
  context,
}, info) => {
  await fixtures(context);
  const other = "22222222-2222-4222-8222-222222222222";
  const items = [
    connection(),
    connection({
      id: other,
      clientName: "Mail assistant",
      scopes: ["planning:read", "messages:email:read"],
      centralMemory: true,
      centralMemoryAskedUtc: "2026-12-16T20:00:00Z",
    }),
  ];
  const audit = [
    { event: "memory_declined", detail: "settings" },
    { event: "memory_confirmed", detail: "form" },
    { event: "memory_asked", detail: "chat" },
    { event: "approved", detail: "" },
  ].map((entry) => ({
    timeUtc: "2026-12-16T20:00:00Z",
    clientName: "Planner assistant",
    ...entry,
  }));
  const writes: unknown[] = [];
  let fail = false;
  await page.route("**/api/oauth/connections", (route) => route.fulfill({ json: { items } }));
  await page.route("**/api/oauth/audit", (route) => route.fulfill({ json: { items: audit } }));
  await page.route("**/api/oauth/connections/*/central-memory", (route) => {
    const request = route.request();
    if (fail)
      return route.fulfill({ status: 404, json: { errorCode: "oauth_connection_missing" } });
    writes.push([request.method(), new URL(request.url()).pathname, request.postDataJSON()]);
    items[0].centralMemory = request.postDataJSON().confirmed;
    items[0].centralMemoryAskedUtc = "2026-12-17T20:00:00Z";
    return route.fulfill({ json: true });
  });
  await page.setViewportSize({ width: 1280, height: 1500 });
  await page.goto("/#/settings/mcp");
  const panel = page.getByRole("region", { name: "Connected assistants" });
  const planner = panel.getByRole("listitem").filter({ hasText: "Planner assistant" }).first();
  const mail = panel.getByRole("listitem").filter({ hasText: "Mail assistant" });
  const answer = planner.getByRole("group", { name: "Central memory" });
  await expect(planner).toContainText("No answer yet");
  await expect(answer).toHaveAccessibleDescription("No answer yet");
  await expect(answer.getByRole("radio", { checked: true })).toHaveCount(0);
  await expect(mail.getByRole("radio", { name: "Yes" })).toBeChecked();
  await expect(mail).toContainText("Answered 2026-12-16");
  await expect(mail).toContainText("It may not read and edit your questions and answers");

  await answer.getByRole("radio", { name: "Yes" }).check({ force: true });
  await expect
    .poll(() => writes)
    .toEqual([["PUT", `/api/oauth/connections/${id}/central-memory`, { confirmed: true }]]);
  await expect(answer.getByRole("radio", { name: "Yes" })).toBeChecked();
  await expect(answer).toHaveAccessibleDescription(/^Answered 2026-12-17/);
  // The keyboard moves the choice too.
  await answer.getByRole("radio", { name: "Yes" }).press("ArrowRight");
  await expect.poll(() => writes).toHaveLength(2);
  await expect(answer.getByRole("radio", { name: "No" })).toBeChecked();
  // A No is asked about again, so its date can be the one of a later question.
  await expect(answer).toHaveAccessibleDescription(/^Last asked or answered 2026-12-17/);

  await panel.getByText("Recent activity").click();
  await expect(panel).toContainText("Central memory set to No in Settings");
  await expect(panel).toContainText("Central memory set to Yes through a form in the assistant");
  await expect(panel).toContainText(
    "DayByDay asked about your central memory through the conversation",
  );
  await page.screenshot({ path: info.outputPath("connections.png"), fullPage: true });

  fail = true;
  await answer.getByRole("radio", { name: "Yes" }).click({ force: true });
  await expect(panel.getByRole("alert")).toContainText("This connection is already closed.");
  await expect(answer.getByRole("radio", { name: "No" })).toBeChecked();
});

test("the user writes rules for every assistant and chooses when a No is asked about again", async ({
  page,
  context,
}, info) => {
  await fixtures(context);
  let settings = { rules: "", askDays: 30 };
  let refuse: string | null = null;
  const writes: unknown[] = [];
  await page.route("**/api/mcp-access/settings", (route) => {
    if (route.request().method() !== "PUT") return route.fulfill({ json: settings });
    if (refuse) return route.fulfill({ status: 422, json: { errorCode: refuse } });
    writes.push(route.request().postDataJSON());
    settings = route.request().postDataJSON();
    settings.rules = settings.rules.trim();
    return route.fulfill({ json: true });
  });
  await page.goto("/#/settings/mcp");
  const panel = page.getByRole("region", { name: "Rules for your assistants" });
  const rules = panel.getByLabel("Rules", { exact: true });
  const again = panel.getByLabel("Ask again after a No");
  await expect(again).toHaveAccessibleDescription(/A Yes is never asked about again/);
  await expect(rules).toHaveValue("");
  await expect(again).toHaveValue("30");
  await expect(again.getByRole("option")).toHaveText(["7 days", "30 days", "90 days", "Never"]);
  await rules.fill("Answer in French. ");
  await expect(panel.getByText("18 of 600 characters")).toBeVisible();
  await expect(rules).toHaveAccessibleDescription(/18 of 600 characters/);

  refuse = "invalid_rules";
  await panel.getByRole("button", { name: "Save rules" }).click();
  await expect(panel.getByRole("alert")).toContainText("Use up to 600 characters of plain text");
  await expect(rules).toHaveValue("Answer in French. ");
  refuse = null;
  await again.selectOption("0");
  await panel.getByRole("button", { name: "Save rules" }).click();
  await expect.poll(() => writes).toEqual([{ rules: "Answer in French. ", askDays: 0 }]);
  await expect(rules).toHaveValue("Answer in French.");
  await expect(again).toHaveValue("0");
  await expect(panel.getByRole("alert")).toHaveCount(0);

  // The field takes no more than what every assistant can receive.
  await rules.fill("");
  await rules.pressSequentially("a");
  expect(await rules.getAttribute("maxlength")).toBe("600");
  for (const colorScheme of ["light", "dark"] as const) {
    await page.setViewportSize({ width: 320, height: 900 });
    await page.emulateMedia({ colorScheme, reducedMotion: "reduce" });
    await noOverflow(page);
    await page.screenshot({
      path: info.outputPath(`mcp-access-320-${colorScheme}.png`),
      fullPage: true,
    });
  }
});

test("rules that cannot be read offer a retry and no form", async ({ page, context }) => {
  await fixtures(context);
  let broken = true;
  await page.route("**/api/mcp-access/settings", (route) =>
    broken
      ? route.fulfill({ status: 503, json: {} })
      : route.fulfill({ json: { rules: "Answer in French.", askDays: 7 } }),
  );
  await page.goto("/#/settings/mcp");
  const panel = page.getByRole("region", { name: "Rules for your assistants" });
  await expect(panel.getByRole("alert")).toContainText("Could not refresh.", { timeout: 15_000 });
  await expect(panel.getByRole("textbox")).toHaveCount(0);
  broken = false;
  await panel.getByRole("button", { name: "Retry" }).click();
  await expect(panel.getByLabel("Rules", { exact: true })).toHaveValue("Answer in French.");
});
