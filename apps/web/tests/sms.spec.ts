import { expect, test, type Page } from "@playwright/test";
import { demoServer } from "./demo-server";

const today = "2026-12-17";
const sam = "00000000-0000-4000-8000-0000000000a1";
const lee = "00000000-0000-4000-8000-0000000000a2";
const question = "00000000-0000-4000-8000-0000000000b1";
const settings = "/#/settings/integrations/sms";

async function open(page: Page, address: string, messages = true) {
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  const server = await demoServer(page, today, { messages });
  await page.goto(address);
  return server;
}
const region = (page: Page, name: string) => page.getByRole("region", { name, exact: true });
const overflow = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);

test("text messages stay out of sight where the installation has none", async ({ page }) => {
  await open(page, "/#/calendar/view/sketch", false);
  await expect(page.getByRole("heading", { name: "Life drawing class" })).toBeVisible();
  await expect(region(page, "Text messages")).toHaveCount(0);
  await expect(page.getByRole("button", { name: /^Messages/ })).toHaveCount(0);
  await page.goto("/#/settings/integrations");
  const card = region(page, "SMS");
  await expect(card).toContainText("not set up on this host");
  await card.getByRole("link", { name: "About text messages" }).click();
  await expect(region(page, "Text messages")).toContainText("turned off on this installation");
  for (const name of ["Your phone", "People you text", "Simulation"])
    await expect(region(page, name)).toHaveCount(0);
  await expect(page.getByRole("textbox")).toHaveCount(0);
});

test("a code proves the phone, and every choice starts off", async ({ page }) => {
  const { writes } = await open(page, settings);
  const phone = region(page, "Your phone");
  await phone.getByRole("button", { name: "Disconnect" }).click();
  const review = page.getByRole("dialog", { name: "Disconnect your phone" });
  await expect(review.getByRole("button", { name: "Cancel" })).toBeFocused();
  await review.getByRole("button", { name: "Disconnect phone" }).click();
  await expect(phone.getByText("Not connected", { exact: true })).toBeVisible();
  await expect(region(page, "What you receive")).toHaveCount(0);

  const send = phone.getByRole("button", { name: "Text me a code" });
  await phone.getByLabel("Your mobile number").fill("+1 604 555 2368");
  await expect(send).toBeDisabled();
  await phone.getByRole("checkbox", { name: /check that this phone is mine/ }).check();
  await send.click();
  await expect(phone.getByRole("alert")).toContainText("Canadian mobile number");
  await phone.getByLabel("Your mobile number").fill("+1 604 555 0177");
  await send.click();

  await expect(phone.getByRole("status")).toContainText("+1 ••• ••• 0177");
  await phone.getByLabel("Code").fill("111111");
  await phone.getByRole("button", { name: "Check the code" }).click();
  await expect(phone.getByRole("alert")).toContainText("You have 4 more tries.");
  await expect(phone.getByLabel("Code")).toHaveValue("");
  await phone.getByLabel("Code").fill("246810");
  await phone.getByRole("button", { name: "Check the code" }).click();
  await expect(phone.getByText("Connected", { exact: true })).toBeVisible();

  const choices = region(page, "What you receive");
  for (const box of await choices.getByRole("checkbox").all()) await expect(box).not.toBeChecked();
  await choices.getByRole("checkbox", { name: /^Text me reminders/ }).check();
  await choices.getByRole("button", { name: "Save choices" }).click();
  await expect(choices.getByRole("button", { name: "Save choices" })).toBeDisabled();
  expect(writes.at(-1)).toMatchObject({
    method: "PUT",
    path: "/api/sms/settings",
    body: { reminders: true, commands: false, forwarding: false, previews: false, paused: false },
  });
  // Neither the number nor the code is in the address or stays in the browser.
  expect(page.url()).not.toMatch(/0177|246810/);
  expect(await page.evaluate(() => JSON.stringify([localStorage, sessionStorage]))).not.toMatch(
    /0177|246810/,
  );
});

test("a person is added and agrees in writing before anything goes to them", async ({ page }) => {
  const { writes } = await open(page, settings);
  const people = region(page, "People you text");
  await people.getByRole("button", { name: "Add a person" }).click();
  const form = page.getByRole("dialog", { name: "Add a person" });
  await expect(form.getByLabel("Name")).toBeFocused();
  await form.getByLabel("Name").fill("Ana Sample");
  await form.getByLabel("Mobile number").fill("(514) 555-0133");
  await form.getByLabel("Language of the messages").selectOption("fr");
  await form.getByRole("button", { name: "Save" }).click();
  await expect(form).toHaveCount(0);
  const row = people.getByRole("listitem").filter({ hasText: "Ana Sample" });
  await expect(row).toContainText("No consent yet");
  await expect(row).toContainText("+1 ••• ••• 0133 · French");

  await row.getByRole("button", { name: "Consent of Ana Sample" }).click();
  const consent = page.getByRole("dialog", { name: "Consent of Ana Sample" });
  const words = consent.getByRole("figure", { name: "Words to agree to" });
  await expect(words.getByText(/^J’accepte que Studio Four/)).toHaveAttribute("lang", "fr-CA");
  await expect(consent.getByText("There is no record yet.")).toBeVisible();
  const save = consent.getByRole("button", { name: "Save record" });
  await expect(save).toBeDisabled();
  await consent.getByLabel("How").selectOption("email");
  // Someone who agrees does it in writing.
  await expect(consent.getByRole("option", { name: /In person/ })).toHaveCount(0);
  await consent.getByLabel("Where the record is").fill("Email of December 17");
  await consent.getByRole("checkbox", { name: /agreed to these words/ }).check();
  await save.click();
  await expect(row.getByText("Agreed", { exact: true })).toBeVisible();
  expect(writes.at(-1)?.body).toMatchObject({
    granted: true,
    method: "email",
    evidence: "Email of December 17",
    noticeVersion: "2026-12-28",
  });
});

test("a look at the records ends no consent, and a spoken withdrawal counts", async ({ page }) => {
  const { writes } = await open(page, `${settings}/people/${sam}/consent`);
  const consent = page.getByRole("dialog", { name: "Consent of Sam Guest" });
  await expect(consent.getByText("Workshop form, folder 12")).toBeVisible();
  await expect(consent.getByRole("button", { name: "Save record" })).toBeDisabled();
  await expect(consent.getByLabel("How")).toHaveCount(0);
  expect(writes).toEqual([]);
  await consent.getByLabel("What happened").selectOption("They no longer agree");
  await consent.getByLabel("How").selectOption("In person or on the phone");
  await consent.getByRole("button", { name: "Save record" }).click();
  const row = region(page, "People you text")
    .getByRole("listitem")
    .filter({ hasText: "Sam Guest" });
  await expect(row).toContainText("No consent yet");
  expect(writes.at(-1)?.body).toMatchObject({ granted: false, method: "spoken" });
});

test("an invitation goes out only after its exact words are approved", async ({ page }) => {
  const { writes } = await open(page, "/#/calendar/view/walk");
  const texts = region(page, "Text messages");
  await texts.getByRole("button", { name: "Text a person" }).click();
  await expect(page).toHaveURL(/#\/calendar\/view\/walk\/sms$/);
  const compose = page.getByRole("dialog", { name: "Text a person" });
  // A person who did not agree gets nothing, whatever the writer does.
  await compose.getByLabel("Person", { exact: true }).selectOption(lee);
  await compose.getByRole("button", { name: "Review message" }).click();
  const refused = page.getByRole("dialog", { name: "Message to Lee Sample" });
  await expect(refused).toContainText("There is no written consent on record.");
  await expect(refused.getByRole("button", { name: "Send now" })).toBeDisabled();
  await refused.getByRole("button", { name: "Delete draft" }).click();
  await expect(refused).toHaveCount(0);

  await texts.getByRole("button", { name: "Text a person" }).click();
  await compose.getByLabel("Person", { exact: true }).selectOption(sam);
  await compose.getByLabel("Your message").fill("Bring a hat");
  await compose.getByRole("button", { name: "Review message" }).click();
  const review = page.getByRole("dialog", { name: "Message to Sam Guest" });
  await expect(review.getByRole("blockquote")).toHaveText(
    /^Studio Four via DayByDay: your appointment\. Bring a hat\. .* Reply STOP to opt out/,
  );
  await expect(review).toContainText("To +1 ••• ••• 0120");
  await expect(review).toContainText(/\d segments? · about US\$0\.0\d+/);
  expect(writes.filter(({ path }) => path.endsWith("/send"))).toEqual([]);

  await review.getByRole("button", { name: "Edit" }).click();
  await review.getByLabel("Your message").fill("Bring a hat and water");
  await review.getByRole("button", { name: "Review message" }).click();
  await expect(review.getByRole("blockquote")).toContainText("Bring a hat and water.");
  await review.getByRole("button", { name: "Send now" }).click();
  await expect(page.getByText(/^Pending\. DayByDay has not given it/)).toBeVisible();
  await expect(review).toHaveCount(0);
  await expect(page).toHaveURL(/#\/calendar\/view\/walk$/);
  await expect(texts.getByRole("listitem")).toContainText("Bring a hat and water");
  expect(writes.filter(({ path }) => path.endsWith("/send"))).toHaveLength(1);
});

test("a reminder follows one event and can be turned off", async ({ page }) => {
  const { writes } = await open(page, "/#/calendar/view/sketch");
  const texts = region(page, "Text messages");
  await texts.getByRole("button", { name: "Remind me by text" }).click();
  await expect(texts.getByRole("status")).toContainText("A text goes to your phone");
  await texts.getByLabel("When").selectOption("15 minutes before");
  await expect.poll(() => writes.at(-1)?.body).toEqual({ enabled: true, leadMinutes: 15 });
  await texts.getByRole("button", { name: "Turn off" }).click();
  await expect(texts.getByRole("button", { name: "Remind me by text" })).toBeEnabled();
});

test("messages are found by words, person and state, and opening one changes nothing", async ({
  page,
}) => {
  const { writes } = await open(page, "/#/messages");
  await expect(page.getByRole("button", { name: "Messages, 2 waiting for you" })).toBeVisible();
  const event = region(page, "Life drawing class");
  const task = region(page, "Plan the weekend");
  await expect(event).toContainText("Could we do 3 pm?");
  await expect(task).toContainText("Your phone");

  const asked = page.waitForRequest((request) => !!request.headers()["daybyday-search"]);
  await page.getByLabel("Search messages").fill("3 pm?");
  const search = await asked;
  expect(search.url()).not.toContain("3");
  expect(search.headers()["daybyday-search"]).toBe("3%20pm%3F");
  await expect(task).toHaveCount(0);
  await expect(event).toBeVisible();
  expect(page.url()).toMatch(/#\/messages$/);
  await page.getByLabel("Search messages").fill("");
  await expect(task).toBeVisible();
  await page.getByRole("button", { name: "Unread" }).click();
  await expect(task).toHaveCount(0);
  await page.getByRole("button", { name: "Unread" }).click();
  await page.getByRole("button", { name: "Filters" }).click();
  await page.getByRole("combobox", { name: "Person" }).selectOption("Lee Sample");
  await expect(page.getByText("No conversation matches these filters.")).toBeVisible();
  await page.getByRole("combobox", { name: "Person" }).selectOption("Everyone");

  await event.getByRole("link", { name: /^Sam Guest/ }).focus();
  await page.keyboard.press("Enter");
  const conversation = region(page, "Conversation");
  await expect(conversation.getByRole("list", { name: "Messages" })).toContainText(
    "From Sam Guest to the service number",
  );
  // The words of another person are text, also when they look like markup or an instruction.
  await expect(conversation.getByText("1 new")).toBeVisible();
  expect(writes).toEqual([]);
  await conversation.getByRole("button", { name: "Mark as read" }).click();
  await expect(conversation.getByText("1 new")).toHaveCount(0);
  expect(writes).toEqual([
    { method: "PATCH", path: "/api/sms/threads/" + question, body: { read: true } },
  ]);
  await conversation.getByRole("link", { name: "Open the event" }).click();
  await expect(page.getByRole("heading", { name: "Life drawing class" })).toBeVisible();
});

test("an answer that is no longer what the writer saw is not sent", async ({ page }) => {
  await open(page, "/#/messages/view/" + question);
  const write = region(page, "Write a message");
  await write.getByLabel("Your message").fill("Yes, 3 pm works for me");
  await write.getByRole("button", { name: "Review message" }).click();
  await expect(write.getByRole("blockquote")).toContainText("Studio Four: Yes, 3 pm works for me.");
  // Another tab changes the name that starts every message.
  await page.evaluate(async () => {
    const { phone } = await (await fetch("/api/sms")).json();
    await fetch("/api/sms/settings", {
      method: "PUT",
      body: JSON.stringify({ ...phone, senderName: "Another name" }),
    });
  });
  await write.getByRole("button", { name: "Send now" }).click();
  await expect(write.getByRole("alert")).toContainText("Nothing was sent. Read it again");
  await expect(write.getByLabel("Your message")).toHaveValue("Yes, 3 pm works for me");
  await write.getByRole("button", { name: "Review message" }).click();
  await expect(write.getByRole("blockquote")).toContainText("Another name: Yes, 3 pm works");
  await write.getByRole("button", { name: "Send now" }).click();
  const messages = page.getByRole("list", { name: "Messages" });
  await expect(messages.getByRole("listitem").last()).toContainText("Another name: Yes, 3 pm");
  await expect(messages.getByRole("listitem").last()).toContainText("Pending");
});

test("the delivery tells each step and never that a message was read", async ({ page }) => {
  await open(page, "/#/messages/view/" + question);
  const messages = page.getByRole("list", { name: "Messages" }).getByRole("listitem");
  await messages.first().getByRole("button", { name: "Delivery" }).click();
  const delivery = page.getByRole("dialog", { name: "Delivery" });
  await expect(delivery).toContainText("Nobody can tell whether it was read.");
  await expect(delivery.getByRole("listitem")).toHaveText([
    /^Accepted by the provider/,
    /^Given to the carrier/,
    /^Delivered to the phone/,
  ]);
  await expect(delivery).toContainText("+1 ••• ••• 0120");
  await page.keyboard.press("Escape");
  await expect(delivery).toHaveCount(0);
  // The notice to the owner's phone is a delivery of its own.
  await messages.last().getByRole("button", { name: "Delivery" }).click();
  await expect(delivery).toContainText("+1 ••• ••• 0142");
  await expect(delivery.getByRole("listitem")).toHaveCount(2);
});

test("a message without a code waits for its owner and joins no conversation", async ({ page }) => {
  await open(page, "/#/messages");
  const reviews = region(page, "Messages to review");
  await expect(reviews.getByRole("listitem")).toContainText("From Sam Guest");
  await expect(reviews).toContainText("It had no code");
  await reviews.getByRole("button", { name: "Mark as reviewed" }).click();
  await expect(reviews).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Messages, 1 waiting for you" })).toBeVisible();
});

test("STOP ends messages to a person, and nobody else can undo it", async ({ page }) => {
  await open(page, settings);
  const simulation = region(page, "Simulation");
  await simulation.getByLabel("Write from").selectOption(sam);
  await simulation.getByLabel("Text message").fill("STOP");
  await simulation.getByRole("button", { name: "Text the service number" }).click();
  const row = region(page, "People you text")
    .getByRole("listitem")
    .filter({ hasText: "Sam Guest" });
  await expect(row).toContainText("Opted out");
  await row.getByRole("button", { name: "Consent of Sam Guest" }).click();
  const consent = page.getByRole("dialog", { name: "Consent of Sam Guest" });
  await expect(consent.getByRole("alert")).toContainText("text START to the service number");
  await expect(consent.getByRole("option", { name: "They agreed in writing" })).toBeDisabled();
  await page.goto("/#/messages/view/" + question);
  await expect(region(page, "Write a message")).toContainText("This phone opted out by text.");
  await expect(page.getByLabel("Your message")).toHaveCount(0);
});

test("an admin stops every message and sees no text, person or whole number", async ({ page }) => {
  const { writes } = await open(page, "/#/admin/sms");
  const state = region(page, "Text messages");
  await expect(region(page, "Readiness for live messages")).toContainText("7 of 10");
  await expect(page.getByText("https://mcp.example.invalid/api/sms/inbound")).toBeVisible();
  const text = await page.locator("main").innerText();
  for (const secret of ["Could we do 3 pm", "Sam Guest", "0142", "+16045550100"])
    expect(text).not.toContain(secret);

  await state.getByRole("button", { name: "Stop every message" }).click();
  await expect(state.getByRole("alert")).toContainText("Every message is stopped");
  expect(writes.at(-1)).toMatchObject({
    path: "/api/admin/variables/ENV_SMS_STOP",
    body: { value: "1" },
  });
  await state.getByRole("button", { name: "Resume messages" }).click();
  await expect(state.getByRole("alert")).toHaveCount(0);

  const numbers = region(page, "Service numbers");
  await numbers.getByRole("button", { name: "Add number" }).click();
  const add = page.getByRole("dialog", { name: "Add a service number" });
  await add.getByLabel("Kind").selectOption("Twilio");
  await add.getByLabel("Label").fill("Second number");
  await add.getByLabel("Number", { exact: true }).fill("+16045550111");
  await add.getByLabel("Number ID").fill("PN" + "0".repeat(32));
  await add.getByLabel("Messaging service ID").fill("MG" + "0".repeat(32));
  await add.getByRole("button", { name: "Add number" }).click();
  const second = numbers.getByRole("listitem").filter({ hasText: "Second number" });
  await expect(second).toContainText("+1 ••• ••• 0111");
  await second.getByRole("button", { name: "Edit Second number" }).click();
  const edit = page.getByRole("dialog", { name: "Edit Second number" });
  await edit.getByLabel("Registration").selectOption("Approved");
  await edit.getByRole("button", { name: "Save" }).click();
  // An approval without its proof is not saved.
  await expect(edit.getByLabel("Proof")).toBeFocused();
  await edit.getByLabel("Proof").fill("Case 42, December 17");
  await edit.getByRole("button", { name: "Save" }).click();
  await expect(second).toContainText("Case 42, December 17");

  await numbers.getByRole("button", { name: "End the assignment of Studio number" }).click();
  await page
    .getByRole("dialog", { name: "End the assignment of Studio number" })
    .getByRole("button", { name: "End assignment" })
    .click();
  await expect(numbers.getByRole("listitem").first()).toContainText("Nobody. It rests until");
  await expect(numbers.getByRole("button", { name: "Assign Studio number" })).toBeDisabled();
});

for (const [width, scheme] of [
  [320, "dark"],
  [768, "light"],
  [1280, "dark"],
] as const)
  test(`every page about text messages fits ${width} px`, async ({ page }, info) => {
    await page.setViewportSize({ width, height: 800 });
    await page.emulateMedia({ colorScheme: scheme });
    await open(page, settings);
    for (const [name, address, heading] of [
      ["settings", settings, "People you text"],
      ["consent", `${settings}/people/${lee}/consent`, "Consent of Lee Sample"],
      ["messages", "/#/messages", "Messages to review"],
      ["conversation", "/#/messages/view/" + question, "Write to Sam Guest"],
      ["record", "/#/calendar/view/sketch", "Text messages"],
      ["compose", "/#/calendar/view/sketch/sms", "Text a person"],
      ["admin", "/#/admin/sms", "Costs"],
    ]) {
      await page.goto(address);
      await expect(page.getByRole("heading", { name: heading, exact: true })).toBeVisible();
      expect(await overflow(page), name).toBeLessThanOrEqual(0);
      // Nothing that a finger has to hit is smaller than the app allows, apart from links inside a sentence.
      const small = await page
        .locator("main :is(button, select, a.sms-row), dialog[open] :is(button, select)")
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
  });
