import { expect, test, type Page, type Route } from "@playwright/test";
import { demoServer } from "./demo-server";

const today = "2026-12-17";
const id = (end: string) => "00000000-0000-4000-8000-0000000000" + end;
// Somebody who wants to move an event, a reservation that is not in the planner yet, a newsletter, and an email that the
// user wrote from a second mailbox, which can do less.
const [visit, museum, news, frames] = ["f1", "f2", "f3", "f4"].map(id);
const robin = id("a5");
const conversations = "/#/messages/view/";

async function open(page: Page, address: string, { messages = false, email = true } = {}) {
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  const server = await demoServer(page, today, { messages, email });
  await page.goto(address);
  return server;
}
const region = (page: Page, name: string) => page.getByRole("region", { name, exact: true });
const rows = (page: Page) =>
  page
    .getByRole("list", { name: "Conversations" })
    .getByRole("listitem")
    .filter({
      has: page.locator(".message-row-link"),
    });
const messages = (page: Page) =>
  page.getByRole("list", { name: "Messages", exact: true }).locator("> li");
const final = (page: Page) => page.getByRole("figure", { name: "Final email" });
const overflow = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);

test("latest arrivals need confirmation for each page and show the fresh decisions separately", async ({
  page,
}) => {
  await page.setViewportSize({ width: 320, height: 740 });
  await open(page, "/#/messages", { messages: true });
  const runs: unknown[] = [];
  await page.route("**/api/messages/reprocess", async (route) => {
    expect(route.request().method()).toBe("POST");
    runs.push(route.request().postDataJSON());
    const time = "2026-12-17T19:00:00Z";
    const step = {
      actor: "rule",
      startedUtc: time,
      finishedUtc: time,
      eligible: true,
      validation: "passed",
      modelCalled: false,
      performed: false,
    };
    await route.fulfill({
      json: {
        channel: "sms",
        accountId: id("e0"),
        selected: 1,
        skipped: 0,
        failed: 0,
        modelCalls: 1,
        actions: 1,
        created: 1,
        pendingReview: 0,
        nextPageToken: runs.length === 1 ? "next" : null,
        items: [
          {
            messageId: id("c1"),
            threadId: id("b1"),
            known: true,
            deliveryState: "received",
            persistedEffect: "created",
            previousOutcomes: [{ stage: "intake", status: "saved", actor: "rule" }],
            choices: [
              { operation: "creation", value: "automatic", source: "account", state: "on" },
            ],
            stages: [
              { ...step, stage: "intake", status: "revalidated" },
              { ...step, stage: "reply", status: "skipped", reason: "nothing_waits" },
              {
                ...step,
                stage: "sorting",
                status: "created",
                modelCalled: true,
                actor: "ai",
                model: "sample-model",
                reasoning: "low",
                promptVersion: "synthetic_v1",
                itemKind: "task",
                performed: true,
              },
              { ...step, stage: "review", status: "skipped", reason: "nothing_waits" },
            ],
          },
        ],
      },
    });
  });
  await page.getByRole("link", { name: "Reprocess messages" }).click();
  const dialog = page.getByRole("dialog");
  const run = dialog.getByRole("button", { name: "Reprocess now" });
  await expect(run).toBeDisabled();
  await dialog.getByRole("combobox", { name: "Account", exact: true }).selectOption(id("e0"));
  await expect(dialog).toContainText("spend OpenAI credit");
  await expect(dialog.getByRole("option", { name: "Mailbox message IDs" })).toHaveCount(0);
  const count = dialog.getByRole("spinbutton");
  await expect(count).toHaveValue("10");
  await count.fill("21");
  await expect(run).toBeDisabled();
  await count.fill("10");
  expect(runs).toEqual([]);
  await run.click();
  await expect(dialog.getByRole("heading", { name: "Reprocessing results" })).toBeVisible();
  const request = { accountId: id("e0"), channel: "sms", limit: 10 };
  expect(runs).toEqual([request]);
  await expect(dialog.locator("ol > li")).toHaveCount(4);
  await expect(dialog).toContainText("New OpenAI call · sample-model · low · synthetic_v1");
  await dialog.getByText("Settings used").click();
  await expect(dialog.getByText(/automatic \(account\)/)).toBeVisible();
  await dialog.getByText("Saved message and previous results").click();
  await expect(dialog.getByText(/Saved here/)).toBeVisible();
  expect(await dialog.evaluate((el) => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
  await dialog.getByRole("button", { name: "Review next page" }).click();
  await expect(dialog).toContainText("Next 10 received");
  expect(runs).toHaveLength(1);
  await run.click();
  await expect(dialog.getByRole("button", { name: "Done" })).toBeVisible();
  expect(runs).toEqual([request, { ...request, pageToken: "next" }]);
  await dialog.getByRole("button", { name: "Done" }).click();
  await expect(dialog).toHaveCount(0);
});

test("only incoming messages can be selected and an uncertain result never retries", async ({
  page,
}) => {
  await open(page, conversations + visit);
  const runs: unknown[] = [];
  await page.route("**/api/messages/reprocess", async (route) => {
    runs.push(route.request().postDataJSON());
    await route.abort();
  });
  const reprocess = messages(page).getByRole("button", { name: "Reprocess", exact: true });
  await expect(reprocess).toHaveCount(1);
  await reprocess.click();
  const dialog = page.getByRole("dialog");
  const check = dialog.getByRole("checkbox", { name: /Waterfront walk/ });
  await expect(check).toBeChecked();
  const run = dialog.getByRole("button", { name: "Reprocess now" });
  await check.uncheck();
  await expect(run).toBeDisabled();
  await check.check();
  const messageId = page.url().split("/").at(-1);
  expect(runs).toEqual([]);
  await run.click();
  await expect(dialog.getByRole("alert")).toContainText("Check Activity");
  await expect(run).toHaveCount(0);
  expect(runs).toEqual([{ channel: "email", accountId: id("e1"), messageIds: [messageId] }]);
  await dialog.getByRole("button", { name: "Done" }).click();
  await expect(page).toHaveURL(new RegExp(visit + "$"));
});

test("mailbox IDs stay in the confirmed request and never enter the address", async ({ page }) => {
  await open(page, "/#/messages/reprocess");
  const dialog = page.getByRole("dialog");
  const runs: unknown[] = [];
  await page.route("**/api/messages/reprocess", async (route) => {
    runs.push(route.request().postDataJSON());
    await route.fulfill({
      json: {
        channel: "email",
        selected: 0,
        failed: 0,
        skipped: 0,
        actions: 0,
        modelCalls: 0,
        created: 0,
        pendingReview: 0,
        items: [],
      },
    });
  });
  await dialog.getByRole("combobox", { name: "Account", exact: true }).selectOption(id("e1"));
  await dialog.getByRole("combobox", { name: "Choose messages" }).selectOption("mailbox");
  const ids = dialog.getByRole("textbox");
  const run = dialog.getByRole("button", { name: "Reprocess now" });
  await ids.fill("example-one\nexample-one");
  await expect(run).toBeDisabled();
  await ids.fill("example-one\nexample-two");
  expect(page.url()).not.toContain("example-one");
  expect(runs).toEqual([]);
  await run.click();
  await expect(dialog).toContainText("0 selected");
  expect(runs).toEqual([
    { channel: "email", accountId: id("e1"), remoteIds: ["example-one", "example-two"] },
  ]);
});

test("somebody with only a mailbox reads, answers and organizes email without a phone", async ({
  page,
}) => {
  const { writes } = await open(page, "/#/today");
  await page.getByRole("button", { name: "Messages, 1 waiting for you" }).click();
  const linked = page.getByRole("button", { name: "Linked only" });
  await expect(linked).toHaveAttribute("aria-pressed", "true");
  await expect(rows(page)).toHaveCount(1);
  await expect(rows(page)).toContainText("Waterfront walk");
  await linked.click();
  await expect(rows(page)).toHaveCount(4);
  await expect(rows(page).first()).toContainText("Email · Google · demo@example.invalid");
  await expect(page.locator("main")).not.toContainText(/phone|service number/);
  await rows(page)
    .getByRole("link", { name: /^Waterfront walk/ })
    .click();
  await expect(page).toHaveURL("/#/messages/view/" + visit);
  const conversation = region(page, "Conversation");
  await expect(conversation).toContainText("Could we start at 6 pm instead?");
  await expect(conversation.getByText("1 new")).toBeVisible();
  // Reading changes nothing, here or in the mailbox.
  expect(writes).toEqual([]);
  await conversation.getByRole("button", { name: "Mark as read" }).click();
  await expect(conversation.getByText("1 new")).toHaveCount(0);
  const asked = messages(page).last();
  await asked.getByText("Change it in the mailbox").click();
  // What is read here is still unread there, until the user says so.
  await expect(asked.getByRole("button", { name: "Mark read there" })).toBeVisible();
  await asked.getByRole("button", { name: "Add star" }).click();
  await expect(asked.getByRole("button", { name: "Remove star" })).toBeVisible();
  expect(writes).toEqual([
    { method: "PATCH", path: "/api/messages/threads/" + visit, body: { read: true } },
    {
      method: "PATCH",
      path: expect.stringMatching(/^\/api\/messages\/[^/]+\/mailbox$/),
      body: { starred: true },
    },
  ]);

  await asked.getByRole("button", { name: "Reply" }).click();
  const dialog = page.getByRole("dialog", { name: "Reply by email" });
  await expect(dialog.getByLabel("Your message")).toBeFocused();
  await expect(dialog).toContainText("From Email · Google · demo@example.invalid");
  await dialog.getByLabel("Your message").fill("Six is fine, see you there.");
  await dialog.getByRole("button", { name: "Review email" }).click();
  // The answer goes to its writer alone, and the page shows everything that they will get.
  await expect(final(page).locator("dl > div")).toHaveText([
    "Fromdemo@example.invalid",
    "Torobin@example.invalid",
    "SubjectRe: Waterfront walk",
  ]);
  await expect(final(page).getByRole("blockquote")).toHaveText("Six is fine, see you there.");
  await expect(final(page)).toContainText("The original message follows your words.");
  expect(writes.at(-1)).toMatchObject({ body: { preview: true } });
  await expect(messages(page)).toHaveCount(2);
  await dialog.getByRole("button", { name: "Send now" }).click();
  await expect(dialog).toHaveCount(0);
  await expect(messages(page).last()).toContainText("Six is fine, see you there.");
  expect(writes.at(-1)).toMatchObject({
    path: expect.stringMatching(/^\/api\/messages\/[^/]+\/reply$/),
    body: { preview: false, approval: expect.any(String), text: "Six is fine, see you there." },
  });
  // Nobody can say yet that it arrived.
  await expect(messages(page).last()).not.toContainText("Delivered");
  expect(page.url()).not.toMatch(/example.invalid|Six/);
  expect(await page.evaluate(() => JSON.stringify([localStorage, sessionStorage]))).not.toMatch(
    /example.invalid|Six is/,
  );
});

test("a reply to everybody names each reader and leaves the writer out", async ({ page }) => {
  const { writes } = await open(page, conversations + visit);
  await messages(page).last().getByRole("button", { name: "Reply" }).click();
  const dialog = page.getByRole("dialog", { name: "Reply by email" });
  await dialog.getByRole("checkbox", { name: /^Reply to everybody/ }).check();
  await dialog.getByRole("checkbox", { name: /^Add the original message below/ }).uncheck();
  await dialog.getByLabel("Bcc (optional)").fill("archive@example.invalid");
  await dialog.getByLabel("Your message").fill("Six it is.");
  await dialog.getByRole("button", { name: "Review email" }).click();
  await expect(final(page).locator("dl > div")).toHaveText([
    "Fromdemo@example.invalid",
    "Torobin@example.invalid",
    "Cclee@example.invalid",
    "Bccarchive@example.invalid",
    "SubjectRe: Waterfront walk",
  ]);
  await expect(final(page)).not.toContainText("The original message follows");
  // Whoever changes a word reviews the email again.
  await dialog.getByRole("button", { name: "Edit" }).click();
  await expect(dialog.getByLabel("Your message")).toHaveValue("Six it is.");
  await expect(dialog.getByLabel("Bcc (optional)")).toHaveValue("archive@example.invalid");
  await dialog.getByRole("button", { name: "Cancel" }).click();
  expect(writes.filter(({ body }) => !(body as { preview: boolean }).preview)).toEqual([]);
});

test("the new time that an email asks for waits for one tap", async ({ page }) => {
  const demo = await open(page, conversations + visit);
  const asked = messages(page).last();
  await expect(asked).toContainText("OpenAI suggests a change to");
  await expect(asked).toContainText(/From Thu, Dec 17, \d.+ to Thu, Dec 17, \d/);
  const before = await demo.event("walk");
  const apply = asked.getByRole("button", { name: "Apply change" });
  // Somebody changes the event after the page showed it, so the user looks again.
  await demo.describeEvent("walk", "Meet at the clock.");
  await apply.click();
  await expect(asked.getByRole("alert")).toContainText("review the latest version");
  expect((await demo.event("walk")).startUtc).toBe(before.startUtc);
  await apply.click();
  await expect(asked).toContainText("You changed");
  await expect(apply).toHaveCount(0);
  await expect(region(page, "Conversation").getByText("Needs review")).toHaveCount(0);
  const after = await demo.event("walk");
  expect(Date.parse(after.startUtc!) - Date.parse(before.startUtc!)).toBe(3_600_000);
  expect(after.description).toBe("Meet at the clock.");
  // Each step says who decided it.
  await asked.getByText(/^What DayByDay did/).click();
  await expect(asked.locator(".message-steps > li").last()).toContainText(/You said yes.+ by you$/);
});

test("what an email would add is shown whole, and it is added only once", async ({ page }) => {
  const demo = await open(page, conversations + museum);
  const text = messages(page);
  await expect(text).toContainText("OpenAI suggests a new event. Nothing is added until you say");
  await expect(text.locator(".message-change > div")).toHaveText([
    "TitleMuseum visit",
    /^WhenSun, Dec 20, \d/,
    "WhereCity museum",
    "DescriptionShow the ticket at the door.",
  ]);
  const visits = async () =>
    (await demo.events("2026-12-20", "2026-12-21")).filter(({ title }) => title === "Museum visit");
  expect(await visits()).toEqual([]);
  await text.getByRole("button", { name: "Add event" }).click();
  await expect(text).toContainText("You added");
  await expect(text.getByRole("button", { name: "Add event" })).toHaveCount(0);
  expect(await visits()).toHaveLength(1);
  // The conversation leads to the event, and the event back to the conversation.
  await text.getByRole("link", { name: /^Event: Museum visit/ }).click();
  await expect(page.getByRole("heading", { name: "Museum visit" })).toBeVisible();
  await expect(rows(page)).toHaveCount(1);
  await expect(rows(page)).toContainText("Your reservation");
  await rows(page)
    .getByRole("link", { name: /^Your reservation/ })
    .click();
  await expect(page).toHaveURL("/#/messages/view/" + museum);
});

test("a file of an email is fetched only when the user wants it", async ({ page }) => {
  await open(page, conversations + museum);
  const text = messages(page);
  const files: string[] = [];
  page.on("request", (request) => {
    if (request.url().includes("/files/")) files.push(request.url());
  });
  await expect(text.getByRole("list", { name: "Files" })).toContainText("ticket.txt");
  expect(files).toEqual([]);
  const download = page.waitForEvent("download");
  await text.getByRole("button", { name: "Download ticket.txt" }).click();
  expect((await download).suggestedFilename()).toBe("ticket.txt");
  expect(files).toHaveLength(1);

  // It goes along with the email that somebody else gets, unless the user leaves it out.
  await text.getByRole("button", { name: "Forward" }).click();
  const dialog = page.getByRole("dialog", { name: "Forward an email" });
  await dialog.getByLabel("To", { exact: true }).fill("lee@example.invalid");
  await dialog.getByRole("button", { name: "Review email" }).click();
  await expect(final(page).getByRole("list", { name: "Files" })).toContainText("ticket.txt");
  await expect(final(page)).toContainText("Fwd: Your reservation");
  await dialog.getByRole("button", { name: "Edit" }).click();
  await dialog.getByRole("checkbox", { name: /^Send the original files with it/ }).uncheck();
  await dialog.getByRole("button", { name: "Review email" }).click();
  await expect(final(page).getByRole("list", { name: "Files" })).toHaveCount(0);
});

test("an email that nobody sorts says why it was left alone", async ({ page }) => {
  await open(page, conversations + news);
  const text = messages(page);
  await expect(text).toContainText("Mailing list");
  await text.getByText(/^What DayByDay did/).click();
  await expect(text.locator(".message-steps > li")).toHaveCount(1);
  await expect(text.locator(".message-steps")).toContainText(/mailing list/i);
  await expect(text.locator(".message-steps")).not.toContainText("OpenAI");
  await expect(text.locator(".message-effect")).toHaveCount(0);
});

test("a mailbox that can do less offers nothing that would fail", async ({ page }) => {
  await open(page, conversations + frames);
  await expect(region(page, "Conversation")).toContainText(
    "Email · Postbox · studio@example.invalid",
  );
  await expect(messages(page)).toContainText("Hello Kim, are the frames ready?");
  await expect(page.getByText("Change it in the mailbox")).toHaveCount(0);
  // The answer to a message that the user wrote goes to the same people, from the same mailbox.
  await messages(page).getByRole("button", { name: "Reply" }).click();
  const dialog = page.getByRole("dialog", { name: "Reply by email" });
  await dialog.getByLabel("Your message").fill("I come on Friday.");
  await dialog.getByRole("button", { name: "Review email" }).click();
  await expect(final(page).locator("dl > div")).toHaveText([
    "Fromstudio@example.invalid",
    "Tokim@example.invalid",
    "SubjectRe: Frames for the show",
  ]);
});

test("a new email asks from which mailbox, and an event keeps its conversation", async ({
  page,
}) => {
  const { writes } = await open(page, "/#/calendar/view/walk");
  const section = region(page, "Messages");
  await section.getByRole("button", { name: "Write an email" }).click();
  await expect(page).toHaveURL(/#\/calendar\/view\/walk\/messages\/email$/);
  const dialog = page.getByRole("dialog", { name: "Write an email" });
  const from = dialog.getByLabel("From", { exact: true });
  await expect(from).toHaveValue("");
  await dialog.getByLabel("To", { exact: true }).fill("kim@example.invalid, lee@example.invalid");
  await dialog.getByLabel("Subject", { exact: true }).fill("Sample schedule");
  await dialog.getByLabel("Your message").fill("Meet at 3.");
  await dialog.getByRole("button", { name: "Review email" }).click();
  // Nobody chooses a mailbox for the user.
  await expect(from).toBeFocused();
  expect(writes).toEqual([]);
  await from.selectOption("Email · Postbox · studio@example.invalid");
  await dialog.getByLabel("Attach files (optional)").setInputFiles({
    name: "plan.txt",
    mimeType: "text/plain",
    buffer: Buffer.from("Sample plan"),
  });
  await dialog.getByRole("button", { name: "Save draft" }).click();
  await expect(dialog).toHaveCount(0);
  await expect(section.getByRole("list", { name: "Conversations" })).toContainText(
    "Sample schedule",
  );
  expect(writes).toMatchObject([
    {
      method: "POST",
      path: "/api/messages/drafts",
      body: {
        email: {
          to: ["kim@example.invalid", "lee@example.invalid"],
          subject: "Sample schedule",
          accountId: id("e2"),
          itemKind: "event",
          itemId: "walk",
          attachments: [{ fileName: "plan.txt", contentType: "text/plain" }],
        },
      },
    },
  ]);

  await page.goto("/#/messages");
  await page.getByRole("link", { name: "Drafts · 1" }).click();
  await page.getByRole("link", { name: /^Sample schedule/ }).click();
  const draft = page.getByRole("dialog", { name: "Email draft" });
  await expect(final(page)).toContainText("plan.txt");
  await draft.getByRole("button", { name: "Edit" }).click();
  await draft.getByLabel("Your message").fill("Meet at 4.");
  await draft.getByLabel("Cc (optional)", { exact: true }).fill("robin@example.invalid");
  await draft.getByRole("button", { name: "Save and review" }).click();
  await expect(final(page).getByRole("blockquote")).toHaveText("Meet at 4.");
  await expect(final(page)).toContainText("robin@example.invalid");
  await expect(final(page)).toContainText("plan.txt");
  expect(writes.at(-1)).toMatchObject({ method: "PUT", body: { email: { version: 1 } } });
  await draft.getByRole("button", { name: "Send now" }).click();
  await expect(draft).toHaveCount(0);
  await expect(messages(page)).toHaveCount(1);
  await expect(messages(page)).toContainText("Meet at 4.");
  await page.goto("/#/messages/drafts");
  await expect(region(page, "Drafts")).toContainText("There are no drafts.");
});

// Another tab or an assistant gives a draft other words.
const rewrite = (page: Page, draft: string, version: number, body: string) =>
  page.evaluate(
    async ([id, email]) => {
      await fetch("/api/messages/drafts/" + id, { method: "PUT", body: JSON.stringify({ email }) });
    },
    [draft, { version, body, to: ["robin@example.invalid"] }] as const,
  );

test("a draft that changed in another place is read again before it can go out", async ({
  page,
}) => {
  const { writes } = await open(page, conversations + visit);
  await messages(page).last().getByRole("button", { name: "Reply" }).click();
  const reply = page.getByRole("dialog", { name: "Reply by email" });
  await reply.getByLabel("Your message").fill("Six is fine.");
  await reply.getByRole("button", { name: "Save draft" }).click();
  await expect(reply).toHaveCount(0);
  await messages(page).last().getByRole("button", { name: "Review draft" }).click();
  const draft = page.getByRole("dialog", { name: "Email draft" });
  const words = final(page).getByRole("blockquote");
  await expect(words).toHaveText("Six is fine.");
  const saved = page.url().split("/").at(-1)!;
  await rewrite(page, saved, 1, "Seven is better.");
  await draft.getByRole("button", { name: "Send now" }).click();
  // Nothing went out. The present words and the reason stand together, and only they can be sent now.
  await expect(words).toHaveText("Seven is better.");
  await expect(draft.getByRole("alert")).toContainText("Nothing was sent. Read it again");
  await expect(draft.getByRole("button", { name: "Send now" })).toBeEnabled();
  await expect(messages(page).filter({ hasText: "Draft for" })).toHaveCount(1);

  // What the user is writing never gives way to the words of somebody else.
  await draft.getByRole("button", { name: "Edit" }).click();
  await draft.getByLabel("Your message").fill("Half past six?");
  await rewrite(page, saved, 2, "Eight.");
  const save = draft.getByRole("button", { name: "Save and review" });
  await save.click();
  await expect(draft.getByRole("alert").last()).toContainText("changed in another place");
  await expect(draft.getByLabel("Your message")).toHaveValue("Half past six?");
  await expect(save).toBeDisabled();
  await draft.getByRole("button", { name: "Cancel" }).click();
  await expect(words).toHaveText("Eight.");
  await draft.getByRole("button", { name: "Delete draft" }).click();
  await draft.getByRole("button", { name: "Delete the draft" }).click();
  await expect(draft).toHaveCount(0);
  await expect(messages(page)).toHaveCount(2);
  expect(writes.at(-1)).toMatchObject({ method: "DELETE", path: "/api/messages/drafts/" + saved });
});

test("a failed refresh takes nothing away from somebody who writes", async ({ page }) => {
  await page.clock.install({ time: new Date(today + "T19:00:00Z") });
  await demoServer(page, today, { email: true });
  await page.goto(conversations + visit);
  await messages(page).last().getByRole("button", { name: "Reply" }).click();
  const dialog = page.getByRole("dialog", { name: "Reply by email" });
  await dialog.getByLabel("Your message").fill("Six is fine, and I bring the");
  const down = (route: Route) => route.fulfill({ status: 503 });
  await page.route("**/api/messages", down);
  await page.route("**/api/messages/threads/**", down);
  await page.clock.fastForward(61_000);
  await expect(page.getByText("Could not refresh.").first()).toBeAttached();
  await expect(dialog.getByLabel("Your message")).toHaveValue("Six is fine, and I bring the");
  await page.unroute("**/api/messages", down);
  await page.unroute("**/api/messages/threads/**", down);
  await page.clock.fastForward(61_000);
  await expect(page.getByText("Could not refresh.")).toHaveCount(0);
  await expect(dialog.getByLabel("Your message")).toHaveValue("Six is fine, and I bring the");
});

test("an email that nobody confirmed is never offered to be sent again", async ({ page }) => {
  await open(page, conversations + visit);
  await page.route("**/api/messages/*/reply", (route) =>
    route.request().postDataJSON().preview
      ? route.fallback()
      : route.fulfill({ status: 502, json: { errorCode: "email_send_unconfirmed" } }),
  );
  await messages(page).last().getByRole("button", { name: "Reply" }).click();
  const dialog = page.getByRole("dialog", { name: "Reply by email" });
  await dialog.getByLabel("Your message").fill("Six is fine.");
  await dialog.getByRole("button", { name: "Review email" }).click();
  await dialog.getByRole("button", { name: "Send now" }).click();
  await expect(dialog.getByRole("alert").last()).toContainText("Look at this conversation");
  for (const name of ["Send now", "Edit"])
    await expect(dialog.getByRole("button", { name })).toHaveCount(0);
});

test("one inbox holds both channels, and the filters tell them apart", async ({ page }) => {
  await open(page, "/#/messages", { messages: true });
  const linked = page.getByRole("button", { name: "Linked only" });
  await expect(rows(page)).toHaveCount(4);
  await expect(rows(page).filter({ hasText: "Parcel Co" })).toHaveCount(1);
  await expect(region(page, "Messages to review")).toHaveCount(0);
  await linked.click();
  const reviews = region(page, "Messages to review");
  await expect(reviews).toBeVisible();
  await reviews.getByRole("link", { name: "Reprocess" }).click();
  const replay = page.getByRole("dialog", { name: "Reprocess messages" });
  await expect(replay.getByRole("combobox", { name: "Account" })).toHaveValue(id("e0"));
  await expect(replay.getByRole("textbox")).toHaveValue(page.url().split("/").at(-1)!);
  await replay.getByRole("button", { name: "Cancel" }).click();
  await expect(reviews).toBeVisible();
  await expect(rows(page)).toHaveCount(8);
  // The newest comes first, whatever way it came.
  const times = await rows(page)
    .locator(".meta time")
    .evaluateAll((all) => all.map((time) => time.getAttribute("datetime")!));
  expect(times).toEqual(times.toSorted().toReversed());
  await page.getByRole("button", { name: "Filters" }).click();
  const channel = page.getByRole("combobox", { name: "Channel" });
  const account = page.getByRole("combobox", { name: "Account" });
  await channel.selectOption("SMS");
  await expect(rows(page)).toHaveCount(4);
  await expect(page.getByRole("list", { name: "Conversations" })).not.toContainText("Email ·");
  await expect(account.getByRole("option")).toHaveCount(2);
  await channel.selectOption("Email");
  await expect(rows(page)).toHaveCount(4);
  // The list of people belongs to the phone.
  await expect(page.getByRole("combobox", { name: "Person" })).toHaveCount(0);
  await account.selectOption("Email · Postbox · studio@example.invalid");
  await expect(rows(page)).toHaveCount(1);
  await expect(rows(page)).toContainText("Frames for the show");
  await account.selectOption("All accounts");
  await page.getByRole("button", { name: "Needs review", exact: true }).click();
  await expect(rows(page)).toHaveCount(2);
  await page.getByRole("combobox", { name: "Status" }).selectOption("Closed");
  await expect(page.getByText("No conversation matches these filters.")).toBeVisible();

  // The same words find a text and an email, and they never stand in the address.
  await page.reload();
  await expect(linked).toHaveAttribute("aria-pressed", "true");
  const asked = page.waitForRequest((request) => !!request.headers()["daybyday-search"]);
  await page.getByLabel("Search messages").fill("instead?");
  expect((await asked).url()).not.toContain("instead");
  await expect(rows(page)).toHaveCount(1);
  await page.getByLabel("Search messages").fill("robin@example.invalid");
  await expect(rows(page)).toContainText("Waterfront walk");
  await page.getByLabel("Search messages").fill("life drawing");
  await expect(rows(page)).toContainText("Sam Guest");
});

test("a conversation is closed, opened again and deleted without touching the mailbox", async ({
  page,
}) => {
  const { writes } = await open(page, conversations + news);
  const conversation = region(page, "Conversation");
  await conversation.getByRole("button", { name: "Close conversation" }).click();
  const close = page.getByRole("dialog", { name: "Close conversation" });
  await expect(close.getByRole("button", { name: "Cancel" })).toBeFocused();
  await close.getByRole("button", { name: "Close conversation" }).click();
  await expect(conversation.getByText("Closed", { exact: true })).toBeVisible();
  await conversation.getByRole("button", { name: "Open again" }).click();
  await expect(conversation.getByText("Closed", { exact: true })).toHaveCount(0);
  await conversation.getByRole("button", { name: "Delete here" }).click();
  const remove = page.getByRole("dialog", { name: "Delete the copy here" });
  await expect(remove).toContainText("Your mailbox keeps the email");
  await remove.getByRole("button", { name: "Delete the copy" }).click();
  await expect(page).toHaveURL("/#/messages");
  await page.getByRole("button", { name: "Linked only" }).click();
  await expect(rows(page)).toHaveCount(3);
  expect(writes.map(({ method, path }) => method + " " + path)).toEqual([
    "PATCH /api/messages/threads/" + news,
    "PATCH /api/messages/threads/" + news,
    "DELETE /api/messages/threads/" + news,
  ]);
});

test("a blocked address reaches nobody until the settings allow it again", async ({ page }) => {
  const { writes } = await open(page, conversations + visit);
  const conversation = region(page, "Conversation");
  await conversation.getByRole("button", { name: "Block" }).click();
  await expect(page).toHaveURL(`/#/messages/view/${visit}/block/${robin}`);
  const block = page.getByRole("dialog", { name: "Block Robin Guest" });
  await expect(block.getByRole("button", { name: "Cancel" })).toBeFocused();
  await block.getByRole("button", { name: "Block", exact: true }).click();
  await expect(conversation.getByText("Blocked", { exact: true })).toBeVisible();
  // An answer to them shows why it cannot go out.
  await messages(page).last().getByRole("button", { name: "Reply" }).click();
  const dialog = page.getByRole("dialog", { name: "Reply by email" });
  await dialog.getByLabel("Your message").fill("Hello?");
  await dialog.getByRole("button", { name: "Review email" }).click();
  await expect(final(page).getByRole("alert")).toContainText(/blocked/);
  await expect(dialog.getByRole("button", { name: "Send now" })).toBeDisabled();

  await page.goto("/#/settings/messages");
  const people = region(page, "Blocked people");
  await expect(people.getByRole("listitem")).toContainText("Email · robin@example.invalid");
  await people.getByRole("button", { name: "Unblock Robin Guest" }).click();
  await expect(people).toHaveCount(0);
  expect(writes.filter(({ path }) => path.endsWith("/block"))).toEqual([
    { method: "POST", path: `/api/messages/people/${robin}/block`, body: { blocked: true } },
    { method: "POST", path: `/api/messages/people/${robin}/block`, body: { blocked: false } },
  ]);
});

test("a reminder can go to one of several mailboxes, without a phone", async ({ page }) => {
  const { writes } = await open(page, "/#/calendar/view/sketch");
  const section = region(page, "Messages");
  await expect(section.getByRole("button", { name: /^Remind me/ })).toHaveText([
    "Remind me by email at demo@example.invalid",
    "Remind me by email at studio@example.invalid",
  ]);
  await section
    .getByRole("button", { name: "Remind me by email at studio@example.invalid" })
    .click();
  await expect(section.getByRole("status")).toContainText("An email goes to your own address");
  await expect(section.getByRole("button", { name: /^Remind me/ })).toHaveCount(0);
  await section.getByLabel("When to send the email").selectOption("15 minutes before");
  await expect
    .poll(() => writes.at(-1)?.body)
    .toEqual({ enabled: true, leadMinutes: 15, channel: "email", accountId: id("e2") });
  await section.getByRole("button", { name: "Turn off the email" }).click();
  await expect(section.getByRole("button", { name: /^Remind me/ })).toHaveCount(2);
});

test("after a disconnection the history stays and nothing can be sent", async ({ page }) => {
  await open(page, "/#/messages");
  // The server says for each mailbox what it can do, and the page follows that alone.
  const status = await page.evaluate(async () => (await fetch("/api/messages")).json());
  for (const account of status.accounts)
    Object.assign(account, {
      ...{ connected: false, problem: "disconnected" },
      blocked: account.can.map((name: string) => ({ name, reason: "disconnected" })),
      can: [],
    });
  await page.route("**/api/messages", (route) => route.fulfill({ json: status }));
  await page.reload();
  await expect(page.getByRole("status").filter({ hasText: "Nothing is connected" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Write an email" })).toHaveCount(0);
  await rows(page)
    .getByRole("link", { name: /^Waterfront walk/ })
    .click();
  await expect(messages(page)).toHaveCount(2);
  for (const name of ["Reply", "Forward"])
    await expect(messages(page).getByRole("button", { name })).toHaveCount(0);
  await expect(page.getByText("Change it in the mailbox")).toHaveCount(0);
  await page.goto("/#/settings/messages");
  const mailbox = region(page, "demo@example.invalid");
  await expect(mailbox).toContainText("Not connected");
  await expect(mailbox).toContainText("You can still read what is saved");
  // Only what works without the mailbox is offered.
  await expect(mailbox.getByRole("button")).toHaveText(["Delete what is saved here"]);
});

for (const [width, scheme] of [
  [320, "dark"],
  [768, "light"],
  [1280, "dark"],
] as const)
  test(`every page about email fits ${width} px`, async ({ page }, info) => {
    await page.setViewportSize({ width, height: 800 });
    await page.emulateMedia({ colorScheme: scheme });
    await open(page, "/#/messages", { messages: true });
    async function fits(name: string) {
      expect(await overflow(page), name).toBeLessThanOrEqual(0);
      const small = await page
        .locator("main :is(button, select, a.message-chip), dialog[open] :is(button, select)")
        .evaluateAll((controls) =>
          controls
            .filter((control) => control.checkVisibility() && !control.closest("nav"))
            .map((control) => ({ box: control.getBoundingClientRect(), text: control.textContent }))
            .filter(({ box }) => box.height > 0 && (box.height < 24 || box.right > innerWidth + 1))
            .map(({ text, box }) => `${text?.trim()} ${Math.round(box.height)}`),
        );
      expect(small, name).toEqual([]);
      await page.screenshot({ path: info.outputPath(`${name}-${width}.png`), fullPage: true });
    }
    for (const [name, address, heading] of [
      ["inbox", "/#/messages", "Messages to review"],
      ["change", conversations + visit, "Waterfront walk"],
      ["offer", conversations + museum, "Your reservation"],
      ["newsletter", conversations + news, "New charcoal in the shop"],
      ["drafts", "/#/messages/drafts", "Drafts"],
      ["accounts", "/#/settings/messages", "Message accounts"],
      ["keep", `/#/settings/messages/keep/${id("e2")}`, "Save new email"],
      ["import", `/#/settings/messages/import/${id("e1")}`, "Copy earlier email"],
      ["ai", "/#/settings/messages/ai", "AI for Messages"],
      ["ai-account", `/#/settings/messages/ai/${id("e1")}`, "Used today"],
      ["activity", "/#/settings/messages/activity", "Recent failures"],
      ["record", "/#/calendar/view/walk", "Messages · 1"],
      ["compose", "/#/messages/new", "Write an email"],
    ]) {
      await page.goto(address);
      if (address === "/#/messages") {
        await expect(page.getByRole("button", { name: "Linked only" })).toHaveAttribute(
          "aria-pressed",
          "true",
        );
        await fits(name + "-linked");
        await page.getByRole("button", { name: "Linked only" }).click();
      }
      await expect(page.getByRole("heading", { name: heading, exact: true })).toBeVisible();
      await fits(name);
    }
  });
