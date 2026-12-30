import { expect, test, type Page } from "@playwright/test";
import { demoServer } from "./demo-server";
import { fixtures, openAiStatus } from "./fixtures";

type Row = {
  name: string;
  group: string;
  kind: string;
  value: string;
  default: string;
  source: string;
  summary: string;
  min: number;
  max: number;
  choices: string[];
  updatedUtc: string | null;
};

const row = (patch: Partial<Row> & Pick<Row, "name" | "kind">): Row => ({
  group: "Sign-up",
  value: "1",
  default: "1",
  source: "default",
  summary: "A setting.",
  min: 0,
  max: 100,
  choices: [],
  updatedUtc: null,
  ...patch,
});

// The Admin API answered from the test. Nothing leaves the browser.
async function admin(page: Page) {
  const calls: string[] = [];
  let variables: Row[] = [
    row({ name: "ENV_SIGNUP", kind: "flag", summary: "Anyone may create an account." }),
    row({
      name: "ENV_MAX_USERS",
      kind: "count",
      value: "7",
      default: "25",
      source: "environment",
      max: 100000,
    }),
    row({
      name: "ENV_SYNC_WEBHOOK",
      kind: "address",
      group: "Provider sync",
      value: "",
      default: "",
    }),
    row({
      name: "ENV_GMAIL_TOPIC",
      kind: "name",
      group: "Mail notifications",
      value: "",
      default: "",
    }),
    row({
      name: "ENV_OPENAI_MODEL",
      kind: "name",
      group: "OpenAI",
      value: "gpt-sample",
      default: "",
      source: "environment",
    }),
    row({
      name: "ENV_OPENAI_REASONING",
      kind: "choice",
      group: "OpenAI",
      value: "low",
      default: "",
      source: "environment",
      choices: ["", "none", "low", "xhigh"],
    }),
    row({
      name: "ENV_OPENAI_SMS_MODEL",
      kind: "name",
      group: "OpenAI",
      value: "",
      default: "",
    }),
    row({
      name: "ENV_OPENAI_SMS_REASONING",
      kind: "choice",
      group: "OpenAI",
      value: "",
      default: "",
      choices: ["", "default", "none", "low", "xhigh"],
    }),
  ];
  let strays = 2;
  await page.route("**/api/admin/**", async (route) => {
    const { pathname } = new URL(route.request().url());
    const method = route.request().method();
    const name = decodeURIComponent(pathname.split("/").at(-1) ?? "");
    if (pathname.endsWith("/overview"))
      return route.fulfill({
        json: {
          users: 2,
          disabledUsers: 1,
          assistantConnections: 3,
          signupOpen: true,
          oAuthEnabled: true,
          syncEnabled: true,
          savedVariables: variables.filter((item) => item.source === "database").length,
          deployment: {
            webOrigin: "https://day.example.test",
            mcpOrigin: "https://mcp.example.test",
            mcpPort: 8081,
          },
          storage: {
            provider: "s3",
            location: "storage:9000",
            bucket: "daybyday",
            configured: true,
            reachable: true,
            problem: null,
            areas: [],
          },
        },
      });
    if (pathname.endsWith("/variables")) return route.fulfill({ json: { items: variables } });
    if (pathname.includes("/variables/")) {
      calls.push(
        `${method} ${pathname}${method === "PUT" ? " " + route.request().postData() : ""}`,
      );
      if (method === "PUT") {
        const { value } = route.request().postDataJSON() as { value: string };
        variables = variables.map((item) =>
          item.name === name
            ? { ...item, value, source: "database", updatedUtc: "2026-12-21T12:00:00Z" }
            : item,
        );
      } else
        variables = variables.map((item) =>
          item.name === name
            ? { ...item, value: item.default, source: "default", updatedUtc: null }
            : item,
        );
      return route.fulfill({ json: true });
    }
    if (pathname.endsWith("/storage"))
      return route.fulfill({
        json: {
          provider: "s3",
          location: "storage:9000",
          bucket: "daybyday",
          configured: true,
          reachable: true,
          problem: null,
          areas: [
            {
              name: "attachments",
              objects: 5,
              bytes: 2048,
              unreferenced: strays,
            },
            {
              name: "backups",
              objects: 2,
              bytes: 4096,
              unreferenced: 0,
            },
          ],
        },
      });
    calls.push(`${method} ${pathname}`);
    if (pathname.endsWith("/sweep")) strays = 0;
    return route.fulfill({ json: true });
  });
  return calls;
}

test("an admin opens Admin from the sidebar and sees the installation at a glance", async ({
  page,
  context,
}) => {
  await fixtures(context, { role: "admin" });
  await admin(page);
  await page.goto("/");
  await expect(page.getByRole("group", { name: "Administration" })).toBeVisible();
  await page.getByRole("button", { name: "Admin", exact: true }).click();
  await expect(page).toHaveURL(/#\/admin\/overview$/);
  await expect(page.getByRole("heading", { name: "Admin", level: 1 })).toBeVisible();
  const nav = page.getByRole("navigation", { name: "Admin" });
  for (const tab of ["Overview", "People", "Variables", "Storage", "OpenAI", "SMS"])
    await expect(nav.getByRole("button", { name: tab, exact: true })).toBeVisible();
  const overview = page.getByRole("region", { name: "Overview" });
  const people = overview.getByRole("link", { name: /People/ });
  await expect(people.locator("strong")).toHaveText("2");
  await expect(people).toContainText("1 disabled");
  await expect(people).toHaveAttribute("href", "#/admin/people");
  await expect(overview.getByText("Ready (storage:9000)")).toBeVisible();
  await expect(overview.getByText("https://mcp.example.test")).toBeVisible();
});

test("changing admin pages returns to the top, including Back", async ({ page, context }) => {
  await fixtures(context, { role: "admin" });
  await admin(page);
  await page.route("**/api/openai", (route) => route.fulfill({ json: openAiStatus(true) }));
  await page.setViewportSize({ width: 390, height: 650 });
  await page.goto("/#/admin/openai");
  const nav = page.getByRole("navigation", { name: "Admin" });
  await nav.getByRole("button", { name: "Variables" }).click();
  await expect(page.getByRole("spinbutton", { name: "max users" })).toBeVisible();
  await page.evaluate(() => window.scrollTo(0, 800));
  expect(await page.evaluate(() => window.scrollY)).toBeGreaterThan(200);
  await page.goBack();
  await expect(nav.getByRole("button", { name: "OpenAI" })).toHaveAttribute("aria-current", "page");
  await expect(nav).toBeInViewport();
});

test("a variable edited elsewhere never silently replaces a draft during a refresh", async ({
  page,
  context,
}) => {
  await fixtures(context, { role: "admin" });
  await admin(page);
  await page.goto("/#/admin/variables");
  const users = page.getByRole("spinbutton", { name: "max users" });
  await users.fill("12");
  await page.route("**/api/admin/variables", (route) =>
    route.fulfill({
      json: {
        items: [
          row({ name: "ENV_SIGNUP", kind: "flag", value: "0", source: "database" }),
          row({ name: "ENV_MAX_USERS", kind: "count", value: "15", source: "database" }),
        ],
      },
    }),
  );
  const signup = page.getByRole("listitem").filter({ hasText: "ENV_SIGNUP" });
  await signup.getByRole("combobox").selectOption("0");
  await signup.getByRole("button", { name: "Save" }).click();
  await expect(signup.getByText("Saved here")).toBeVisible();
  await expect(users).toHaveValue("12");
  const rowWithDraft = page.getByRole("listitem").filter({ hasText: "ENV_MAX_USERS" });
  await expect(rowWithDraft.getByRole("alert")).toContainText("15");
  await rowWithDraft.getByRole("button", { name: "Use current value" }).click();
  await expect(users).toHaveValue("15");
});

test("search and source filters preserve unsaved edits and keep the search private", async ({
  page,
  context,
}) => {
  await fixtures(context, { role: "admin" });
  const calls = await admin(page);
  await page.goto("/#/admin/variables");
  const users = page.getByRole("spinbutton", { name: "max users" });
  await users.fill("42");
  const search = page.getByRole("textbox", { name: "Search variables" });
  await search.fill("ENV_OPENAI");
  await expect(users).toBeHidden();
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByRole("combobox", { name: "Source" }).selectOption("environment");
  await expect(page.getByRole("listitem")).toHaveCount(2);
  await page.getByRole("combobox", { name: "Group" }).selectOption("Sign-up");
  await expect(page.getByText("No matching variables")).toBeVisible();
  expect(page.url()).not.toContain("ENV_OPENAI");
  expect(await page.evaluate(() => JSON.stringify([localStorage, sessionStorage]))).not.toContain(
    "ENV_OPENAI",
  );
  await page.getByRole("button", { name: /Clear \(3\)/ }).click();
  await expect(users).toHaveValue("42");
  page.once("dialog", (dialog) => dialog.dismiss());
  await page
    .getByRole("navigation", { name: "Admin" })
    .getByRole("button", { name: "Storage" })
    .click();
  await expect(users).toHaveValue("42");
  expect(calls).toEqual([]);
});

test("an unavailable store shows unknown usage and disables cleanup", async ({ page, context }) => {
  await fixtures(context, { role: "admin" });
  await page.route("**/api/admin/storage", (route) =>
    route.fulfill({
      json: {
        provider: "s3",
        location: "storage:9000",
        bucket: "daybyday",
        configured: true,
        reachable: false,
        problem: "PRIVATE_DIAGNOSTIC",
        areas: [{ name: "messages", objects: 0, bytes: 0, unreferenced: 0 }],
      },
    }),
  );
  await page.goto("/#/admin/storage");
  const panel = page.getByRole("region", { name: "Storage" });
  await expect(panel.getByRole("status")).toContainText("not answering");
  await expect(panel).not.toContainText("PRIVATE_DIAGNOSTIC");
  await expect(panel.getByRole("definition")).toHaveText(["—", "—", "—"]);
  await expect(panel.getByText("Pending email")).toBeVisible();
  await expect(panel.getByRole("button", { name: "Remove unused files" })).toBeDisabled();
});

for (const [width, colorScheme] of [
  [320, "dark"],
  [768, "light"],
  [1440, "dark"],
] as const) {
  test(`all six admin pages work by keyboard at ${width} px`, async ({ page }, info) => {
    await page.setViewportSize({ width, height: 820 });
    await page.emulateMedia({ colorScheme });
    const { writes } = await demoServer(page, "2026-12-18", { messages: true, email: true });
    await page.goto("/#/admin");
    const nav = page.getByRole("navigation", { name: "Admin", exact: true });
    for (const [name, section] of [
      ["Overview", "Host settings"],
      ["People", "Accounts"],
      ["Variables", "Sign-up"],
      ["Storage", "Usage by area"],
      ["OpenAI", "Models, reasoning"],
      ["SMS", "Costs"],
    ]) {
      const tab = nav.getByRole("button", { name, exact: true });
      await expect(tab).toBeInViewport({ ratio: 1 });
      await tab.press("Enter");
      await expect(tab).toHaveAttribute("aria-current", "page");
      const panel = page.getByRole("region", { name, exact: true });
      await expect(panel.getByRole("heading", { name: section }).first()).toBeVisible();
      await page.evaluate(() => document.fonts.ready);
      const overflow = await page
        .locator("main, .admin-page, .admin-nav")
        .evaluateAll((elements) =>
          elements.filter((el) => el.scrollWidth > el.clientWidth + 1).map((el) => el.className),
        );
      expect(overflow, name).toEqual([]);
      expect(
        await nav
          .getByRole("button")
          .evaluateAll((tabs) => tabs.every((t) => t.getBoundingClientRect().height >= 44)),
      ).toBe(true);
      await page.screenshot({ path: info.outputPath(name + "-" + width + ".png") });
    }
    expect(writes).toEqual([]);
  });
}

test("a name variable is typed as text and an address as a URL", async ({ page, context }) => {
  await fixtures(context, { role: "admin" });
  await admin(page);
  await page.goto("/#/admin/variables");
  const panel = page.getByRole("region", { name: "Variables" });
  await expect(panel.getByRole("textbox", { name: "gmail topic" })).toHaveAttribute("type", "text");
  await expect(panel.getByRole("textbox", { name: "sync webhook" })).toHaveAttribute("type", "url");
  await expect(panel.getByRole("textbox", { name: "gmail topic" })).toHaveAttribute(
    "maxlength",
    "320",
  );
  await expect(panel.getByRole("textbox", { name: "sync webhook" })).toHaveAttribute(
    "maxlength",
    "300",
  );
});

test("a variable is saved, applies at once and goes back to its default", async ({
  page,
  context,
}) => {
  await fixtures(context, { role: "admin" });
  const calls = await admin(page);
  await page.goto("/#/admin/variables");
  const panel = page.getByRole("region", { name: "Variables" });
  await expect(panel.getByRole("group", { name: "Sign-up" })).toBeVisible();

  const users = panel.getByRole("spinbutton", { name: "max users" });
  await expect(users).toHaveValue("7");
  const save = panel.getByRole("listitem").filter({ hasText: "ENV_MAX_USERS" });
  await expect(save.getByText("From the host environment")).toBeVisible();
  await expect(save.getByRole("button", { name: "Save" })).toBeDisabled();
  await users.fill("12");
  await save.getByRole("button", { name: "Save" }).click();
  await expect.poll(() => calls).toEqual(['PUT /api/admin/variables/ENV_MAX_USERS {"value":"12"}']);
  await expect(save.getByText("Saved here")).toBeVisible();
  await expect(users).toHaveValue("12");

  await panel.getByRole("combobox", { name: "Sign-up" }).selectOption("0");
  await panel
    .getByRole("listitem")
    .filter({ hasText: "ENV_SIGNUP" })
    .getByRole("button", { name: "Save" })
    .click();
  await expect.poll(() => calls.at(-1)).toBe('PUT /api/admin/variables/ENV_SIGNUP {"value":"0"}');

  await save.getByRole("button", { name: "Reset max users" }).click();
  await expect.poll(() => calls.at(-1)).toBe("DELETE /api/admin/variables/ENV_MAX_USERS");
  await expect(users).toHaveValue("25");
  await expect(save.getByText("Built-in default")).toBeVisible();
});

test("the model and reasoning level of the host are changed in the OpenAI tab and in Variables", async ({
  page,
  context,
}, info) => {
  await fixtures(context, { role: "admin" });
  const calls = await admin(page);
  await page.route("**/api/openai", (route) => route.fulfill({ json: openAiStatus(true) }));
  await page.goto("/#/admin/openai");
  const panel = page.getByRole("region", { name: "OpenAI connection" });
  const level = panel.getByRole("combobox", { name: "openai reasoning" });
  await expect(level).toHaveValue("low");
  await expect(panel.getByText("From the host environment")).toHaveCount(2);
  await expect(level.getByRole("option")).toHaveText([
    "Model default",
    "None",
    "Low",
    "Extra high",
  ]);
  await level.selectOption("Extra high");
  const levels = panel.getByRole("listitem").filter({ hasText: "ENV_OPENAI_REASONING" });
  await levels.getByRole("button", { name: "Save" }).click();
  await expect
    .poll(() => calls)
    .toEqual(['PUT /api/admin/variables/ENV_OPENAI_REASONING {"value":"xhigh"}']);
  await expect(levels.getByText("Saved here")).toBeVisible();
  const model = panel.getByRole("textbox", { name: "openai model" });
  await expect(model).toHaveValue("gpt-sample");
  await model.fill("gpt-other");
  const models = panel.getByRole("listitem").filter({ hasText: "ENV_OPENAI_MODEL" });
  await models.getByRole("button", { name: "Save" }).click();
  await expect
    .poll(() => calls.at(-1))
    .toBe('PUT /api/admin/variables/ENV_OPENAI_MODEL {"value":"gpt-other"}');
  await expect(models.getByText("Saved here")).toBeVisible();

  // Text messages follow email until they get a model and a level of their own.
  const own = panel.getByRole("textbox", { name: "openai sms model" });
  await expect(own).toHaveValue("");
  await expect(own).toHaveAttribute("placeholder", "The same as for email");
  await own.fill("gpt-small");
  await panel
    .getByRole("listitem")
    .filter({ hasText: "ENV_OPENAI_SMS_MODEL" })
    .getByRole("button", { name: "Save" })
    .click();
  await expect
    .poll(() => calls.at(-1))
    .toBe('PUT /api/admin/variables/ENV_OPENAI_SMS_MODEL {"value":"gpt-small"}');
  const texts = panel.getByRole("combobox", { name: "openai sms reasoning" });
  await expect(texts.getByRole("option")).toHaveText([
    "The same as for email",
    "Model default",
    "None",
    "Low",
    "Extra high",
  ]);
  await texts.selectOption("Model default");
  await panel
    .getByRole("listitem")
    .filter({ hasText: "ENV_OPENAI_SMS_REASONING" })
    .getByRole("button", { name: "Save" })
    .click();
  await expect
    .poll(() => calls.at(-1))
    .toBe('PUT /api/admin/variables/ENV_OPENAI_SMS_REASONING {"value":"default"}');
  await expect(level).toHaveValue("xhigh");
  await page.screenshot({ path: info.outputPath("openai.png"), fullPage: true });

  await page.goto("/#/admin/variables");
  const group = page.getByRole("region", { name: "Variables" }).getByRole("group", {
    name: "OpenAI",
  });
  const same = group.getByRole("combobox", { name: "openai reasoning" });
  await expect(same).toHaveValue("xhigh");
  await expect(group.getByRole("textbox", { name: "openai model" })).toHaveValue("gpt-other");
  await same.selectOption("Model default");
  await group
    .getByRole("listitem")
    .filter({ hasText: "ENV_OPENAI_REASONING" })
    .getByRole("button", { name: "Save" })
    .click();
  await expect
    .poll(() => calls.at(-1))
    .toBe('PUT /api/admin/variables/ENV_OPENAI_REASONING {"value":""}');
  await group.getByRole("button", { name: "Reset openai reasoning" }).click();
  await expect.poll(() => calls.at(-1)).toBe("DELETE /api/admin/variables/ENV_OPENAI_REASONING");
});

test("the storage tab removes the files nothing uses", async ({ page, context }) => {
  await fixtures(context, { role: "admin" });
  const calls = await admin(page);
  await page.goto("/#/admin/storage");
  const panel = page.getByRole("region", { name: "Storage" });
  await expect(panel.getByText("Connected to storage:9000, bucket daybyday.")).toBeVisible();
  await expect(panel.getByText(/2 unused/)).toBeVisible();
  const attachments = panel.getByRole("listitem").filter({ hasText: "Attachments" });
  const clean = attachments.getByRole("button", { name: "Remove unused files" });
  await clean.click();
  const confirm = page.getByRole("dialog");
  await expect(confirm).toContainText("Attachments");
  await confirm.getByRole("button", { name: "Cancel" }).click();
  expect(calls).toEqual([]);
  await clean.click();
  await confirm.getByRole("button", { name: "Remove unused files" }).click();
  await expect.poll(() => calls).toEqual(["POST /api/admin/storage/attachments/sweep"]);
  await expect(attachments.getByRole("button", { name: "Remove unused files" })).toBeDisabled();
  const backups = panel.getByRole("listitem").filter({ hasText: "Backups" });
  await expect(backups.getByRole("button", { name: "Remove unused files" })).toBeDisabled();
});

test("only an admin sees Admin and its link opens Today", async ({ page, context }) => {
  await fixtures(context);
  let asked = 0;
  await page.route("**/api/admin/**", (route) => {
    asked += 1;
    return route.fulfill({ status: 403, json: { errorCode: "admin_only" } });
  });
  await page.goto("/#/admin/variables");
  await expect(page).toHaveURL(/#\/today$|\/$/);
  await expect(page.getByRole("button", { name: "Admin", exact: true })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Activity", exact: true })).toBeVisible();
  expect(asked).toBe(0);
});
