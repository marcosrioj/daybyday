import { expect, test, type Page, type Route } from "@playwright/test";
import type { MessageAi, MessageStatus } from "../src/shared/types/contracts";
import { demoServer } from "./demo-server";
import { fixtures, openAiStatus } from "./fixtures";

const today = "2026-12-17";
const google = "00000000-0000-4000-8000-0000000000e1";
const postbox = "00000000-0000-4000-8000-0000000000e2";
const phone = "00000000-0000-4000-8000-0000000000e0";
const ai = "/#/settings/messages/ai";
const accounts = "/#/settings/messages";

async function open(page: Page, address: string, { messages = false } = {}) {
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  const server = await demoServer(page, today, { messages, email: true });
  await page.goto(address);
  return server;
}
const region = (page: Page, name: string) => page.getByRole("region", { name, exact: true });
const form = (page: Page) => page.getByRole("form", { name: "AI choices" });
const choice = (page: Page, name: string) => form(page).getByLabel(name, { exact: true });
// One operation with everything that the page says about it.
const operation = (page: Page, name: string) =>
  form(page)
    .locator(".message-operation")
    .filter({ has: page.getByLabel(name, { exact: true }) });
const save = (page: Page) => form(page).getByRole("button", { name: "Save AI choices" }).click();
const saved = (page: Page) => expect(form(page)).not.toHaveAttribute("data-unsaved");
const loaded = <T>(page: Page, path: string) =>
  page.evaluate(async (address) => (await fetch(address)).json(), path) as Promise<T>;

// Looks for new email in a mailbox and opens the conversation that it brought.
async function look(page: Page, address: string, subject: string) {
  await page.goto(accounts);
  await region(page, address).getByRole("button", { name: "Look for new email" }).click();
  await expect(region(page, address)).toContainText("Looked at1");
  await page.goto("/#/messages");
  await page.getByRole("button", { name: "Linked only" }).click();
  await page.getByRole("link", { name: new RegExp("^" + subject) }).click();
  const conversation = region(page, "Conversation");
  await expect(conversation.getByRole("heading", { name: subject })).toBeVisible();
  await conversation.getByText(/^What DayByDay did/).click();
  return conversation;
}

test("two mailboxes keep different choices, and a pause or an off holds for one of them", async ({
  page,
}) => {
  test.setTimeout(60_000);
  const { writes } = await open(page, ai);
  // Everything starts with one choice for all accounts. It allows nothing by itself.
  await expect(form(page).getByRole("heading", { name: "Personal defaults" })).toBeVisible();
  await expect(region(page, "AI for Messages")).toContainText(
    "A change here also counts for demo@example.invalid, studio@example.invalid",
  );
  await expect(form(page).getByText(/OpenAI may read the messages of/)).toHaveCount(0);
  await choice(page, "Sort messages").selectOption("On");
  for (const name of ["Link to what I have", "Suggest changes"])
    await choice(page, name).selectOption("On");
  await choice(page, "Add tasks and events").selectOption("Review first");
  await save(page);
  await saved(page);
  expect(writes.at(-1)).toMatchObject({
    method: "PUT",
    path: "/api/messages/settings/ai",
    body: { channel: "", accountId: null, sorting: true, creation: "review", allowed: false },
  });

  // The second mailbox takes them over, and still OpenAI may read nothing there.
  const scope = region(page, "AI for Messages").getByLabel("Settings of");
  await scope.selectOption("Email · Postbox · studio@example.invalid");
  await expect(page).toHaveURL(new RegExp(`#/settings/messages/ai/${postbox}$`));
  await expect(choice(page, "Sort messages").locator("option:checked")).toHaveText(
    "As in my email defaults: On",
  );
  await expect(operation(page, "Sort messages")).toContainText("Needs your permission");
  await expect(operation(page, "Sort messages")).toContainText("On, from your personal defaults.");
  await expect(form(page)).toContainText("Files and hidden recipients.");
  await form(page)
    .getByRole("checkbox", { name: /^OpenAI may read the messages of studio@/ })
    .check();
  // Only here a task is added without a question.
  await choice(page, "Add tasks and events").selectOption("Automatic");
  await save(page);
  await saved(page);
  expect(writes.at(-1)).toMatchObject({
    body: {
      ...{ channel: "email", accountId: postbox, allowed: true, noticeVersion: "2026-12-30" },
      ...{ sorting: null, creation: "automatic", linking: null },
    },
  });
  await expect(operation(page, "Sort messages")).toContainText("On From your personal defaults.");
  await expect(operation(page, "Add tasks and events")).toContainText(
    "On Automatic, chosen for this account.",
  );
  // A change to something can only be shown beside a text that is saved.
  await expect(operation(page, "Suggest changes")).toContainText("Held back");
  await scope.selectOption("Email · Google · demo@example.invalid");
  await expect(operation(page, "Add tasks and events")).toContainText(
    "On Review first, chosen for this account.",
  );

  // The first mailbox is paused. What arrives is saved and says why nothing came of it.
  await form(page)
    .getByRole("checkbox", { name: /^Pause OpenAI here/ })
    .check();
  await save(page);
  await saved(page);
  await expect(operation(page, "Sort messages")).toContainText("Paused");
  await expect(choice(page, "Add tasks and events")).toHaveValue("review");
  const paused = await look(page, "demo@example.invalid", "Drawing workshop");
  await expect(paused).toContainText("You paused OpenAI for this account.");
  await expect(paused.getByRole("button", { name: "Add event" })).toHaveCount(0);

  // The other one goes on, once its new email is saved at all.
  await page.goto(accounts);
  await region(page, "studio@example.invalid")
    .getByRole("button", { name: "Save new email" })
    .click();
  await page
    .getByRole("dialog", { name: "Save new email" })
    .getByRole("button", { name: "Agree and save new email" })
    .click();
  const added = await look(page, "studio@example.invalid", "Invoice for the frames");
  await expect(added).toContainText("OpenAI added");
  await expect(
    added
      .getByRole("list", { name: "Tasks and events" })
      .getByRole("link", { name: /^Task: Pay the framing invoice/ }),
  ).toBeVisible();

  // The reason leads to the choices of exactly this account. Every choice is still there after a reload.
  await page.goBack();
  await page.goto(accounts);
  await page.goto(ai + "/" + google);
  await page.reload();
  const pause = form(page).getByRole("checkbox", { name: /^Pause OpenAI here/ });
  await expect(pause).toBeChecked();
  await pause.uncheck();
  await save(page);
  await saved(page);
  await expect(operation(page, "Sort messages")).toContainText("On Chosen for this account.");
  const asked = await look(page, "demo@example.invalid", "Easel");
  await expect(asked).toContainText("OpenAI suggests a new task");
  await expect(asked.getByRole("button", { name: "Add task" })).toBeVisible();

  // Sorting ends for the second mailbox alone, and its next email reaches nobody outside.
  await page.goto(ai + "/" + postbox);
  await choice(page, "Sort messages").selectOption("Off");
  await save(page);
  await saved(page);
  await expect(operation(page, "Add tasks and events")).toContainText("Held back");
  const left = await look(page, "studio@example.invalid", "Second frame");
  await expect(left).toContainText("Left as it is");
  await expect(left).not.toContainText(/by OpenAI|OpenAI added/);
  await left.getByRole("link", { name: "AI settings" }).click();
  await expect(page).toHaveURL(new RegExp(`#/settings/messages/ai/${postbox}$`));
  // Two messages were read, and two were not.
  await expect(region(page, "Used today")).toContainText("Messages sorted11 of 1000");
  await scope.selectOption("Email · Google · demo@example.invalid");
  await expect(operation(page, "Sort messages")).toContainText("On Chosen for this account.");

  // An account that wants the wider choices back drops its own.
  await scope.selectOption("Email · Postbox · studio@example.invalid");
  await form(page).getByRole("button", { name: "Use my email defaults" }).click();
  await save(page);
  await saved(page);
  await expect(operation(page, "Sort messages")).toContainText("On From your personal defaults.");
  await expect(operation(page, "Add tasks and events")).toContainText(
    "On Review first, from your personal defaults.",
  );
});

test("a choice for one channel leaves the other one alone", async ({ page }) => {
  await open(page, ai + "/email", { messages: true });
  await expect(region(page, "AI for Messages")).toContainText(
    "A change here also counts for demo@example.invalid, studio@example.invalid, except",
  );
  await choice(page, "Understand replies").selectOption("On");
  await save(page);
  await saved(page);
  await page.goto(ai + "/" + google);
  await expect(operation(page, "Understand replies")).toContainText("From your email defaults.");
  await page.goto(ai + "/sms");
  await expect(operation(page, "Understand replies")).toContainText("Off Not chosen yet.");
  await page.goto(ai + "/" + phone);
  await expect(operation(page, "Understand replies")).toContainText("On Chosen for this account.");
  // A text has the time zone of its phone, and no code or picture of it goes anywhere.
  await expect(form(page).getByRole("combobox", { name: "Time zone" })).toHaveCount(0);
  await expect(form(page)).toContainText("Texts use the time zone of your phone.");
});

test("unsaved choices survive a failed refresh, and a change in another tab is not overwritten", async ({
  page,
}) => {
  await page.clock.install({ time: new Date(today + "T19:00:00Z") });
  await demoServer(page, today, { email: true });
  await page.goto(ai + "/" + google);
  await choice(page, "Understand replies").selectOption("On");
  await form(page).getByRole("combobox", { name: "Task list" }).click();
  await page.getByRole("option", { name: "Reading", exact: true }).click();
  const down = (route: Route) => route.fulfill({ status: 503 });
  await page.route("**/api/messages/settings/ai", down);
  await page.clock.fastForward(31_000);
  const retry = page.getByRole("button", { name: "Retry" });
  await expect(retry).toBeVisible();
  await expect(choice(page, "Understand replies")).toHaveValue("on");
  await page.unroute("**/api/messages/settings/ai", down);
  await retry.click();
  await expect(retry).toHaveCount(0);
  await expect(choice(page, "Understand replies")).toHaveValue("on");
  await expect(form(page).getByRole("combobox", { name: "Task list" })).toHaveValue("Reading");
  // Another page asks before these choices are lost.
  page.once("dialog", (dialog) => dialog.dismiss());
  await page
    .getByRole("navigation", { name: "Message settings" })
    .getByRole("link", { name: "Accounts" })
    .click();
  await expect(page).toHaveURL(new RegExp(`#/settings/messages/ai/${google}$`));

  await page.evaluate(async (id) => {
    const { scopes } = await (await fetch("/api/messages/settings/ai")).json();
    const { version } = scopes.find((row: { accountId: string }) => row.accountId === id);
    await fetch("/api/messages/settings/ai", {
      method: "PUT",
      body: JSON.stringify({
        ...{ channel: "email", accountId: id, version, paused: true, allowed: true },
        sorting: true,
      }),
    });
  }, google);
  await save(page);
  await expect(page.getByText(/Concurrent change/).first()).toBeVisible();
  // What the other tab chose is shown, and nothing of it was replaced.
  await expect(form(page).getByRole("checkbox", { name: /^Pause OpenAI here/ })).toBeChecked();
});

test("an earlier permission holds for what it was given for, and new uses ask again", async ({
  page,
}) => {
  const { writes } = await open(page, ai + "/" + google);
  const present = await loaded<MessageAi>(page, "/api/messages/settings/ai");
  const scope = present.scopes.find(({ accountId }) => accountId === google)!;
  scope.former = true;
  await page.route("**/api/messages/settings/ai", (route) =>
    route.request().method() === "GET" ? route.fulfill({ json: present }) : route.fallback(),
  );
  await page.reload();
  await expect(form(page)).toContainText("before messages came together here");
  const again = form(page).getByRole("checkbox", { name: /^I agree to the new uses as well/ });
  await expect(again).toHaveCount(0);
  // Less than before needs no new agreement.
  await choice(page, "Suggest changes").selectOption("Off");
  await expect(again).toHaveCount(0);
  await choice(page, "Understand replies").selectOption("On");
  const button = form(page).getByRole("button", { name: "Save AI choices" });
  await expect(button).toBeDisabled();
  await expect(form(page).getByRole("status")).toContainText("Agree to the new uses");
  await again.check();
  await button.click();
  await expect
    .poll(() => writes.at(-1)?.body)
    .toMatchObject({ replies: true, suggestions: false, noticeVersion: "2026-12-30" });
});

test("a daily limit is told where it stops something", async ({ page }) => {
  await open(page, ai + "/" + google, { messages: true });
  const present = await loaded<MessageAi>(page, "/api/messages/settings/ai");
  for (const limit of present.limits)
    if (limit.operation === "sorting") limit.used = limit.channel ? 3 : limit.limit;
  await page.route("**/api/messages/settings/ai", (route) => route.fulfill({ json: present }));
  await page.reload();
  await expect(operation(page, "Sort messages")).toContainText("Limit reached");
  await expect(operation(page, "Understand replies")).not.toContainText("Limit reached");
  await expect(region(page, "Used today")).toContainText("Messages sorted1000 of 1000");
  await expect(region(page, "Used today").getByText("Limit reached")).toHaveCount(1);
  // One limit counts for every account, so another channel gets around nothing.
  await page.goto(ai + "/" + phone);
  await expect(operation(page, "Sort messages")).toContainText("Limit reached");
});

test("email is saved, copied, stopped and deleted here only after its owner read what that means", async ({
  page,
}) => {
  const { writes } = await open(page, accounts);
  const mailbox = region(page, "studio@example.invalid");
  await expect(mailbox).toContainText("Its email is not saved here");
  await expect(mailbox.getByRole("button", { name: "Copy earlier email" })).toHaveCount(0);
  await mailbox.getByRole("button", { name: "Save new email" }).click();
  await expect(page).toHaveURL(new RegExp(`#/settings/messages/keep/${postbox}$`));
  const keep = page.getByRole("dialog", { name: "Save new email" });
  await expect(keep.getByRole("button", { name: "Cancel" })).toBeFocused();
  for (const words of ["What is saved.", "What is left out.", "deleted here 180 days after"])
    await expect(keep).toContainText(words);
  await expect(keep).toContainText("OpenAI reads nothing because of this");
  await page.goBack();
  await expect(keep).toHaveCount(0);
  expect(writes).toEqual([]);
  await page.goForward();
  await keep.getByRole("button", { name: "Agree and save new email" }).click();
  await expect(keep).toHaveCount(0);
  await expect(mailbox).toContainText("New email is saved here since");

  // A copy of earlier email has a beginning that the user chooses, and it never asks OpenAI.
  await mailbox.getByRole("button", { name: "Copy earlier email" }).click();
  const copy = page.getByRole("dialog", { name: "Copy earlier email" });
  await expect(copy).toContainText("OpenAI reads none of it");
  await expect(copy.getByRole("button", { name: "Agree and copy" })).toBeDisabled();
  await copy.getByLabel("Copy everything since").fill("2026-06-01");
  await copy.getByRole("button", { name: "Agree and copy" }).click();
  const progress = mailbox.getByRole("region", { name: "Earlier email" });
  await expect(progress).toContainText("Running");
  await mailbox.getByRole("button", { name: "Cancel the copy" }).click();
  await page
    .getByRole("dialog", { name: "Cancel the copy" })
    .getByRole("button", { name: "Cancel the copy" })
    .click();
  await expect(progress).toContainText("Cancelled");

  await mailbox.getByRole("button", { name: "Stop saving email" }).click();
  const stop = page.getByRole("dialog", { name: "Stop saving email" });
  await expect(stop).toContainText("What is here stays.");
  await stop.getByRole("button", { name: "Stop saving", exact: true }).click();
  await expect(mailbox).toContainText("Its email is not saved here");
  await expect(mailbox).toContainText("1 message saved here");
  await mailbox.getByRole("button", { name: "Delete what is saved here" }).click();
  const clear = page.getByRole("dialog", { name: "Delete what is saved here" });
  await expect(clear).toContainText("Your mailbox keeps all its email");
  await clear.getByRole("button", { name: "Delete it here" }).click();
  await expect(mailbox).toContainText("0 messages saved here");
  // The other mailbox was never part of it.
  await expect(region(page, "demo@example.invalid")).toContainText("4 messages saved here");
  const route = "/api/messages/mailboxes/" + postbox;
  expect(writes).toEqual([
    { method: "PUT", path: route + "/keep", body: { keep: true, noticeVersion: "2026-12-31" } },
    {
      method: "POST",
      path: route + "/import",
      body: { sinceUtc: "2026-06-01T00:00:00Z", noticeVersion: "2026-12-31" },
    },
    { method: "DELETE", path: route + "/import", body: null },
    { method: "PUT", path: route + "/keep", body: { keep: false } },
    { method: "DELETE", path: route + "/messages", body: null },
  ]);
});

test("the copy of earlier email tells how far it came and what it could not take", async ({
  page,
}) => {
  await page.clock.install({ time: new Date(today + "T19:00:00Z") });
  await demoServer(page, today, { email: true });
  await page.goto(`${accounts}/import/${google}`);
  const copy = page.getByRole("dialog", { name: "Copy earlier email" });
  await copy.getByLabel("Copy everything since").fill("2026-06-01");
  await copy.getByRole("button", { name: "Agree and copy" }).click();
  const progress = region(page, "demo@example.invalid").getByRole("region", {
    name: "Earlier email",
  });
  await expect(progress).toContainText("DayByDay copies what you received and sent.");
  // The page looks again every few seconds while a copy runs.
  await expect(async () => {
    await page.clock.fastForward(6_000);
    await expect(progress).toContainText("Finished", { timeout: 300 });
  }).toPass();
  await expect(progress.locator("dl > div")).toHaveText([
    "Found in the mailbox12",
    "Copied9",
    "Were here already0",
    "Left out, such as spam2",
    "Gone from the mailbox1",
    "Linked to tasks and events3",
  ]);
});

test("what went wrong is explained with a way out and a link to the message", async ({
  page,
  context,
}) => {
  await open(page, accounts);
  const status = await loaded<MessageStatus>(page, "/api/messages");
  const activity = await loaded<{ failures: object[] }>(page, "/api/messages/settings/activity");
  Object.assign(status.accounts[0], {
    ...{ error: "openai_quota", checked: 4, skipped: 1, ignored: 1, created: 0, failed: 2 },
  });
  const failure = {
    ...{ messageId: null, threadId: null, channel: "email", accountId: google },
    ...{ stage: "sorting", status: "failed", timeUtc: "2026-12-17T18:00:00Z" },
    ...{ reason: "openai_quota", link: "https://mail.google.com/mail/#all/sample-2" },
  };
  activity.failures = [failure, { ...failure, reason: "openai_timeout" }];
  await fixtures(context, { role: "admin" });
  await page.unrouteAll();
  await page.route("**/api/messages", (route) => route.fulfill({ json: status }));
  await page.route("**/api/messages/people/blocked", (route) => route.fulfill({ json: [] }));
  await page.route("**/api/messages/settings/activity", (route) =>
    route.fulfill({ json: activity }),
  );
  await page.reload();
  const last = region(page, "demo@example.invalid").getByRole("region", { name: "Last look" });
  await expect(last.locator("dl > div")).toHaveText([
    "Looked at4",
    "Left out by a filter1",
    "Nothing for the planner1",
    "Added tasks and events0",
    "Not read2",
  ]);
  const card = page.getByRole("alert").filter({ hasText: "OpenAI credit or limit reached" });
  await expect(card).toContainText("The OpenAI account has no credit left");
  await expect(card.getByRole("link", { name: "Check OpenAI usage" })).toHaveAttribute(
    "href",
    "https://platform.openai.com/usage",
  );
  await expect(card.getByText("openai_quota", { exact: true })).toBeVisible();

  await page.goto(accounts + "/activity");
  const failures = region(page, "Recent failures").getByRole("listitem");
  await expect(failures).toHaveCount(2);
  await expect(failures.first()).toContainText("OpenAI credit or limit reached");
  await expect(failures.last()).toContainText("OpenAI took too long");
  await expect(failures.first().getByRole("link")).toHaveAttribute(
    "href",
    "https://mail.google.com/mail/#all/sample-2",
  );
  await page
    .getByRole("alert")
    .filter({ hasText: "OpenAI took too long" })
    .getByRole("button", { name: "Open OpenAI status" })
    .click();
  await expect(page).toHaveURL(/#\/admin\/openai$/);
  await expect(region(page, "OpenAI connection")).toBeVisible();
});

test("the recent activity counts what came of messages for each account", async ({ page }) => {
  await open(page, accounts + "/activity", { messages: true });
  const activity = region(page, "Recent activity");
  const mail = activity.getByRole("region", { name: "Email · Google · demo@example.invalid" });
  await expect(mail).toContainText("Suggested a change to a task or an event");
  await expect(mail).toContainText("Tasks and events · by OpenAI");
  await expect(
    activity.getByRole("region", { name: "SMS · Simulation · +1 604-555-0100" }),
  ).toBeVisible();
  // Counts and codes only.
  await expect(activity).not.toContainText(/Robin|walk|drawing/i);
});

test("the OpenAI status only reports the host's key and offers no way to type one", async ({
  page,
  context,
}) => {
  await fixtures(context, { role: "admin" });
  const writes: string[] = [];
  let status = openAiStatus();
  await page.route("**/api/openai**", (route) => {
    if (route.request().method() !== "GET") writes.push(route.request().method());
    return route.fulfill({ json: status });
  });
  await page.route("**/api/admin/variables", (route) => route.fulfill({ json: { items: [] } }));
  await page.goto("/#/admin/openai");
  const panel = page.getByRole("region", { name: "OpenAI connection" });
  await expect(panel.getByText("Not ready")).toHaveCount(3);
  // Email and text messages lack the same key, which is said once.
  await expect(panel.getByRole("alert")).toContainText("OpenAI is not set up on this host");
  await expect(panel).toContainText("ENV_OPENAI_API_KEY");
  await expect(panel.getByRole("textbox")).toHaveCount(0);
  await expect(page.getByRole("link", { name: "API keys" })).toBeVisible();

  status = openAiStatus(true);
  await page.reload();
  await expect(panel.getByText("Ready", { exact: true })).toBeVisible();
  await expect(panel.getByRole("alert")).toHaveCount(0);

  // A model for email says nothing about text messages.
  status.sms = { ready: false, problem: "openai_model_required", model: null, effort: null };
  await page.reload();
  await expect(panel.getByText("Partly ready")).toBeVisible();
  await expect(panel.getByRole("alert")).toContainText("No OpenAI model is set.");
  await expect(panel.getByText("gpt-sample, reasoning: Low")).toHaveCount(1);
  expect(writes).toEqual([]);
});

test("a user learns that the installation cannot read messages, and is offered no admin action", async ({
  page,
  context,
}) => {
  await open(page, ai + "/" + google);
  const status = await loaded<MessageStatus>(page, "/api/messages");
  const present = await loaded<MessageAi>(page, "/api/messages/settings/ai");
  for (const scope of present.scopes) {
    Object.assign(scope, { problem: "openai_key_required", model: null, effort: null });
    for (const one of scope.operations)
      if (one.state === "enabled")
        Object.assign(one, { state: "unavailable", reason: "openai_key_required" });
  }
  await fixtures(context);
  await page.unrouteAll();
  await page.route("**/api/messages", (route) => route.fulfill({ json: status }));
  await page.route("**/api/messages/settings/ai", (route) => route.fulfill({ json: present }));
  await page.reload();
  const problem = form(page).getByRole("alert").filter({ hasText: "OpenAI is not set up" });
  await expect(problem).toBeVisible();
  await expect(problem.getByRole("button")).toHaveCount(0);
  await expect(problem.getByRole("link")).toHaveCount(0);
  await expect(operation(page, "Sort messages")).toContainText("Not available");
  // The user still decides for themself, and it holds from the day that the installation is ready.
  await expect(choice(page, "Sort messages")).toBeEnabled();
  await expect(page.getByRole("button", { name: "Admin" })).toHaveCount(0);
});

test("without a mailbox the message settings lead to Integrations", async ({ page, context }) => {
  await fixtures(context, { connected: false });
  await page.goto(accounts);
  const empty = region(page, "Message accounts");
  await expect(empty).toContainText("No mailbox is connected.");
  await empty.getByRole("link", { name: "Open Integrations" }).click();
  await expect(page).toHaveURL(/#\/settings\/integrations$/);
});

test("unlinked retention defaults to seven days and shortening it takes confirmation", async ({
  page,
}) => {
  const { writes } = await open(page, accounts);
  const days = page.getByLabel("Days to keep unlinked messages", { exact: true });
  const save = page.getByRole("button", { name: "Save retention" });
  await expect(days).toHaveValue("7");
  for (const invalid of ["0", "1.5", "181"]) {
    await days.fill(invalid);
    await expect(save).toBeDisabled();
  }
  await days.fill("3");
  await save.click();
  const dialog = page.getByRole("dialog", { name: "Shorten message retention" });
  await dialog.getByRole("button", { name: "Cancel" }).click();
  expect(writes).toEqual([]);
  await save.click();
  await dialog.getByRole("button", { name: "Shorten retention" }).click();
  await expect(days).toHaveValue("3");
  await expect(save).toBeDisabled();
  expect(writes).toEqual([
    { method: "PUT", path: "/api/messages/settings/retention", body: { days: 3, previousDays: 7 } },
  ]);
  await page.reload();
  await expect(days).toHaveValue("3");
  await days.fill("14");
  await save.click();
  await expect(save).toBeDisabled();
  await expect(days).toHaveValue("14");
});
