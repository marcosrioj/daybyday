import { expect, test, type Page } from "@playwright/test";
import { demoServer } from "./demo-server";

const today = "2026-12-17";
const sam = "00000000-0000-4000-8000-0000000000a1";
const lee = "00000000-0000-4000-8000-0000000000a2";
const question = "00000000-0000-4000-8000-0000000000b1";
// Somebody who wrote about nothing in the planner, and a company whose text would change an event.
const stranger = "00000000-0000-4000-8000-0000000000b3";
const parcel = "00000000-0000-4000-8000-0000000000b4";
const strangers = "00000000-0000-4000-8000-0000000000a3";
const settings = "/#/settings/messages/sms";
// What OpenAI may do with the texts of this phone.
const ai = "/#/settings/messages/ai/00000000-0000-4000-8000-0000000000e0";

async function open(page: Page, address: string, messages = true) {
  await page.clock.setFixedTime(new Date(today + "T19:00:00Z"));
  const server = await demoServer(page, today, { messages });
  await page.goto(address);
  return server;
}
const region = (page: Page, name: string) => page.getByRole("region", { name, exact: true });
// The card of one person, or of the user's own phone, in a list of conversations.
const card = (page: Page, person: string) =>
  page
    .getByRole("list", { name: "Conversations" })
    .getByRole("listitem")
    .filter({ has: page.getByRole("link", { name: new RegExp("^" + person) }) });
const overflow = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);

test("text messages stay out of sight where the installation has none", async ({ page }) => {
  await open(page, "/#/calendar/view/sketch", false);
  await expect(page.getByRole("heading", { name: "Life drawing class" })).toBeVisible();
  await expect(region(page, "Messages")).toHaveCount(0);
  await expect(page.getByRole("button", { name: /^Messages/ })).toHaveCount(0);
  await page.goto("/#/settings/integrations");
  const card = region(page, "SMS");
  await expect(card).toContainText("not set up on this host");
  await card.getByRole("link", { name: "About text messages" }).click();
  await expect(region(page, "Text messages")).toContainText("turned off on this installation");
  for (const name of ["Your phone", "People", "Simulation"])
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
    path: "/api/messages/sms/settings",
    body: {
      reminders: true,
      commands: false,
      forwarding: false,
      previews: false,
      paused: false,
    },
  });
  // Neither the number nor the code is in the address or stays in the browser.
  expect(page.url()).not.toMatch(/0177|246810/);
  expect(await page.evaluate(() => JSON.stringify([localStorage, sessionStorage]))).not.toMatch(
    /0177|246810/,
  );
});

test("a number is enough to text someone, and the user answers for it once", async ({ page }) => {
  const { writes } = await open(page, "/#/calendar/view/walk");
  const texts = region(page, "Messages");
  await texts.getByRole("button", { name: "Text a person" }).click();
  await expect(page).toHaveURL(/#\/calendar\/view\/walk\/messages\/text$/);
  const compose = page.getByRole("dialog", { name: "Text a person" });
  await expect(compose.getByLabel("To", { exact: true })).toHaveValue("");
  await expect(compose.getByLabel("Mobile number")).toBeFocused();
  await compose.getByLabel("Your message").fill("Is the walk open to everyone?");
  await compose.getByRole("button", { name: "Review message" }).click();
  // Nothing goes anywhere without a number.
  await expect(compose.getByLabel("Mobile number")).toBeFocused();
  await compose.getByLabel("Mobile number").fill("604 555 0188");
  await compose.getByRole("button", { name: "Review message" }).click();

  const review = page.getByRole("dialog", { name: "Message to +1 604-555-0188" });
  const send = review.getByRole("button", { name: "Send now" });
  await expect(review.getByRole("alert")).toContainText("This person did not agree to messages");
  await expect(send).toBeDisabled();
  // The message names its writer and never DayByDay, and it says how to stop. It is the same before and after.
  const words = review.getByRole("blockquote").filter({ hasText: "Is the walk open" });
  const exact = "Dana Rivers: Is the walk open to everyone? Reply STOP to opt out.";
  await expect(words).toHaveText(exact);
  await expect(review.getByRole("figure", { name: "Words you accept" })).toContainText(
    "I text people on my own responsibility",
  );
  const save = review.getByRole("button", { name: "Save and continue" });
  await expect(save).toBeDisabled();
  await review.getByRole("checkbox", { name: /^I take this responsibility/ }).check();
  await save.click();
  await expect(send).toBeEnabled();
  await expect(review.getByRole("alert")).toHaveCount(0);
  await expect(review.getByRole("figure", { name: "Words you accept" })).toHaveCount(0);
  await expect(words).toHaveText(exact);
  expect(writes).toMatchObject([
    {
      method: "POST",
      path: "/api/messages/drafts",
      body: {
        sms: {
          number: "604 555 0188",
          language: "en",
          name: null,
          text: "Is the walk open to everyone?",
        },
      },
    },
    {
      method: "PUT",
      path: "/api/messages/sms/settings",
      body: { responsibility: true, noticeVersion: "2026-12-29", senderName: "Dana Rivers" },
    },
  ]);
  await send.click();
  await expect(review).toHaveCount(0);

  // The next number asks for nothing more.
  await texts.getByRole("button", { name: "Text a person" }).click();
  await compose.getByLabel("Mobile number").fill("+1 604 555 0189");
  await compose.getByLabel("Name (optional)").fill("Kim Example");
  await compose.getByLabel("Your message").fill("Is there parking?");
  await compose.getByRole("button", { name: "Review message" }).click();
  const other = page.getByRole("dialog", { name: "Message to Kim Example" });
  await expect(other.getByRole("button", { name: "Send now" })).toBeEnabled();
  await expect(other.getByRole("checkbox")).toHaveCount(0);
  await other.getByRole("button", { name: "Delete draft" }).click();
  await expect(other).toHaveCount(0);

  // Without words of the user there is nothing to say, and after two messages the person has to answer first.
  await texts.getByRole("button", { name: "Text a person" }).click();
  await compose.getByLabel("To", { exact: true }).selectOption("+1 604-555-0188");
  await expect(compose.getByLabel("Mobile number")).toHaveCount(0);
  await compose.getByRole("button", { name: "Review message" }).click();
  await expect(compose.getByLabel("Your message")).toBeFocused();
  await compose.getByLabel("Your message").fill("Just asking again");
  await compose.getByRole("button", { name: "Review message" }).click();
  // Only the first message to a phone says how to stop.
  await expect(review.getByRole("blockquote")).toHaveText("Dana Rivers: Just asking again");
  await send.click();
  await expect(review).toHaveCount(0);
  await texts.getByRole("link", { name: /^\+1 604-555-0188/ }).click();
  await expect(region(page, "Write a message")).toContainText("Wait for their answer.");
  await expect(page.getByLabel("Your message")).toHaveCount(0);
});

test("a message to another person needs the first and last name of its writer", async ({
  page,
}) => {
  const { writes } = await open(page, settings);
  const choices = region(page, "What you receive");
  const name = choices.getByLabel("Your first and last name");
  const save = choices.getByRole("button", { name: "Save choices" });
  await expect(name).toHaveValue("Dana Rivers");
  await name.fill("Dana");
  await expect(choices.getByText("Write your first and your last name.")).toBeVisible();
  await expect(save).toBeDisabled();
  // Without messages to other people no name is needed.
  await name.fill("");
  await save.click();
  await expect.poll(() => writes.at(-1)?.body).toMatchObject({ senderName: "" });

  // It is asked beside the message, together with the responsibility.
  await page.goto("/#/calendar/view/walk/messages/text");
  const compose = page.getByRole("dialog", { name: "Text a person" });
  await compose.getByLabel("Mobile number").fill("604 555 0188");
  await compose.getByLabel("Your message").fill("Hello");
  await compose.getByRole("button", { name: "Review message" }).click();
  const review = page.getByRole("dialog", { name: "Message to +1 604-555-0188" });
  await expect(review.getByRole("alert")).toContainText("your first and last name");
  await review.getByLabel("Your first and last name").fill("Dana");
  await expect(review.getByRole("button", { name: "Save and continue" })).toBeDisabled();
  await review.getByLabel("Your first and last name").fill("Dana Rivers");
  await review.getByRole("checkbox", { name: /^I take this responsibility/ }).check();
  await review.getByRole("button", { name: "Save and continue" }).click();
  await expect(review.getByRole("button", { name: "Send now" })).toBeEnabled();
  await expect(review.getByRole("blockquote")).toContainText("Dana Rivers: Hello.");
  expect(writes.at(-1)?.body).toMatchObject({ senderName: "Dana Rivers", responsibility: true });

  // The settings show since when, and end it.
  await page.goto(settings);
  const taken = choices.getByRole("checkbox", { name: /^I take this responsibility/ });
  await expect(taken).toBeChecked();
  await expect(choices).toContainText(/Since .+ Without it, only people who agreed in writing/);
  await taken.uncheck();
  await save.click();
  await expect.poll(() => writes.at(-1)?.body).toMatchObject({ responsibility: false });
  const row = region(page, "People").getByRole("listitem").filter({ hasText: "+1 604-555-0188" });
  await expect(row).toContainText("No consent yet");
});

test("a consent in writing is recorded beside the message that needs it", async ({ page }) => {
  const { writes } = await open(page, "/#/calendar/view/walk/messages/text");
  const compose = page.getByRole("dialog", { name: "Text a person" });
  await compose.getByLabel("To", { exact: true }).selectOption("Lee Sample");
  await compose.getByLabel("Your message").fill("Bring a hat");
  await compose.getByRole("button", { name: "Review message" }).click();
  const review = page.getByRole("dialog", { name: "Message to Lee Sample" });
  await review.getByRole("button", { name: "Record their consent" }).click();
  const consent = page.getByRole("dialog", { name: "Consent of Lee Sample" });
  const words = consent.getByRole("figure", { name: "Words to agree to" });
  await expect(words.getByText(/^J’accepte que Dana Rivers/)).toHaveAttribute("lang", "fr-CA");
  await expect(consent.getByText("There is no record yet.")).toBeVisible();
  const save = consent.getByRole("button", { name: "Save record" });
  await expect(save).toBeDisabled();
  await consent.getByLabel("How").selectOption("email");
  // Someone who agrees does it in writing.
  await expect(consent.getByRole("option", { name: /In person/ })).toHaveCount(0);
  await consent.getByLabel("Where the record is").fill("Email of December 17");
  await consent.getByRole("checkbox", { name: /agreed to these words/ }).check();
  await save.click();
  await expect(consent).toHaveCount(0);
  expect(writes.at(-1)?.body).toMatchObject({
    granted: true,
    method: "email",
    evidence: "Email of December 17",
    noticeVersion: "2026-12-29",
  });
  // Somebody who agreed reads about the appointment, and the user had to answer for nothing.
  await expect(review.getByRole("button", { name: "Send now" })).toBeEnabled();
  await expect(review.getByRole("blockquote")).toContainText(
    "Dana Rivers: your appointment. Bring a hat.",
  );
  expect(writes.filter(({ path }) => path === "/api/messages/sms/settings")).toEqual([]);
});

test("a look at the records ends no consent, and a spoken withdrawal counts", async ({ page }) => {
  const { writes } = await open(page, `${settings}/people/${sam}/consent`);
  const consent = page.getByRole("dialog", { name: "Consent of Sam Guest" });
  await expect(consent.getByText("Workshop form, folder 12")).toBeVisible();
  await expect(consent.getByRole("button", { name: "Save record" })).toBeDisabled();
  await expect(consent.getByLabel("How")).toHaveCount(0);
  expect(writes).toEqual([]);
  await consent.getByLabel("What happened").selectOption("They want no more texts");
  await consent.getByLabel("How").selectOption("In person or on the phone");
  await consent.getByRole("button", { name: "Save record" }).click();
  const row = region(page, "People").getByRole("listitem").filter({ hasText: "Sam Guest" });
  await expect(row).toContainText("Wants no texts");
  await expect(row).toContainText("Ended in person or on the phone");
  expect(writes.at(-1)?.body).toMatchObject({ granted: false, method: "spoken" });

  // Whoever said no is not texted on anybody's responsibility either.
  await page.goto("/#/messages/view/" + question);
  const write = region(page, "Write a message");
  await expect(write).toContainText("Only their own new agreement in writing counts now.");
  await expect(write.getByRole("checkbox")).toHaveCount(0);
  await write.getByRole("button", { name: "Record their consent" }).click();
  await expect(consent.getByRole("status")).toContainText("Only their own new agreement");
});

test("a person without a name gets one later and can leave the list", async ({ page }) => {
  const { writes } = await open(page, "/#/calendar/view/walk/messages/text");
  const compose = page.getByRole("dialog", { name: "Text a person" });
  await compose.getByLabel("Mobile number").fill("(514) 555-0133");
  await compose.getByLabel("Language of the messages").selectOption("fr");
  await compose.getByLabel("Your message").fill("Bonjour");
  await compose.getByRole("button", { name: "Review message" }).click();
  await page.getByRole("button", { name: "Keep as draft" }).click();
  await page.goto(settings);
  const people = region(page, "People");
  // Nobody is registered here.
  await expect(people.getByRole("button", { name: /^Add/ })).toHaveCount(0);
  const row = people.getByRole("listitem").filter({ hasText: "0133" });
  await expect(row.getByRole("heading", { name: "+1 514-555-0133" })).toBeVisible();
  await expect(row).toContainText("French");
  await row.getByRole("button", { name: "Edit +1 514-555-0133" }).click();
  const form = page.getByRole("dialog", { name: "Edit +1 514-555-0133" });
  await expect(form.getByLabel("Name (optional)")).toBeFocused();
  await form.getByLabel("Name (optional)").fill("Kim Example");
  await form.getByRole("button", { name: "Save" }).click();
  expect(writes.at(-1)?.body).toMatchObject({ name: "Kim Example", language: "fr", number: null });
  await expect(row).toContainText("Kim Example");
  await expect(row).toContainText("+1 ••• ••• 0133 · French");
  await row.getByRole("button", { name: "Remove Kim Example" }).click();
  const remove = page.getByRole("dialog", { name: "Remove Kim Example" });
  await expect(remove).toContainText("a STOP still holds");
  await remove.getByRole("button", { name: "Remove person" }).click();
  await expect(people.getByRole("listitem")).toHaveCount(4);
});

test("an invitation goes out only after its exact words are approved", async ({ page }) => {
  const { writes } = await open(page, "/#/calendar/view/walk");
  const texts = region(page, "Messages");
  await texts.getByRole("button", { name: "Text a person" }).click();
  const compose = page.getByRole("dialog", { name: "Text a person" });
  await compose.getByLabel("To", { exact: true }).selectOption(sam);
  await compose.getByLabel("Your message").fill("Bring a hat");
  await compose.getByRole("button", { name: "Review message" }).click();
  const review = page.getByRole("dialog", { name: "Message to Sam Guest" });
  await expect(review.getByRole("blockquote")).toHaveText(
    "Dana Rivers: your appointment. Bring a hat. Reply CONFIRM, or write your question.",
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
  const texts = region(page, "Messages");
  await texts.getByRole("button", { name: "Remind me by text" }).click();
  await expect(texts.getByRole("status")).toContainText("A text goes to your phone");
  await texts.getByLabel("When").selectOption("15 minutes before");
  await expect
    .poll(() => writes.at(-1)?.body)
    .toEqual({ enabled: true, leadMinutes: 15, channel: "sms", accountId: null });
  await texts.getByRole("button", { name: "Turn off" }).click();
  await expect(texts.getByRole("button", { name: "Remind me by text" })).toBeEnabled();
});

test("messages are found by words, person and state, and opening one changes nothing", async ({
  page,
}) => {
  const { writes } = await open(page, "/#/messages");
  await expect(page.getByRole("button", { name: "Messages, 2 waiting for you" })).toBeVisible();
  const guest = card(page, "Sam Guest");
  const own = card(page, "Your phone");
  await expect(guest).toContainText("Could we do 3 pm?");
  await expect(guest.getByRole("link", { name: /^Event: Life drawing class/ })).toBeVisible();
  await expect(own.getByRole("link", { name: /^Task: Plan the weekend/ })).toBeVisible();

  const asked = page.waitForRequest((request) => !!request.headers()["daybyday-search"]);
  await page.getByLabel("Search messages").fill("3 pm?");
  const search = await asked;
  expect(search.url()).not.toContain("3");
  expect(search.headers()["daybyday-search"]).toBe("3%20pm%3F");
  await expect(own).toHaveCount(0);
  await expect(guest).toBeVisible();
  expect(page.url()).toMatch(/#\/messages$/);
  // A task or an event that is only linked finds the conversation too.
  await page.getByLabel("Search messages").fill("supplies");
  await expect(own).toHaveCount(0);
  await expect(guest).toBeVisible();
  await page.getByLabel("Search messages").fill("");
  await expect(own).toBeVisible();
  await page.getByRole("button", { name: "Unread" }).click();
  await expect(own).toHaveCount(0);
  await page.getByRole("button", { name: "Unread" }).click();
  await page.getByRole("button", { name: "Filters" }).click();
  await page.getByRole("combobox", { name: "Person" }).selectOption("Lee Sample");
  await expect(page.getByText("No conversation matches these filters.")).toBeVisible();
  await page.getByRole("combobox", { name: "Person" }).selectOption("Everyone");

  await guest.getByRole("link", { name: /^Sam Guest/ }).focus();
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
    { method: "PATCH", path: "/api/messages/threads/" + question, body: { read: true } },
  ]);
  await conversation.getByRole("link", { name: /^Event: Life drawing class/ }).click();
  await expect(page.getByRole("heading", { name: "Life drawing class" })).toBeVisible();
});

test("a conversation leads to every task and event that is linked to it", async ({ page }) => {
  const { writes } = await open(page, "/#/messages/view/" + question);
  const conversation = region(page, "Conversation");
  const about = conversation.getByRole("list", { name: "Tasks and events" });
  await expect(about.getByRole("listitem")).toHaveText([
    /Life drawing class/,
    /Pick up drawing supplies/,
  ]);
  await conversation.getByRole("button", { name: "Link a task or event" }).click();
  await expect(page).toHaveURL(new RegExp(`#/messages/view/${question}/link$`));
  const dialog = page.getByRole("dialog", { name: "Link tasks and events" });
  await expect(dialog.getByLabel("Search tasks and events")).toBeFocused();
  // The one with which the conversation began stays.
  const first = dialog.getByRole("checkbox", { name: /^Event: Life drawing class/ });
  await expect(first).toBeChecked();
  await expect(first).toBeDisabled();

  // A check acts at once, and no row moves under a finger.
  const order = () => dialog.locator("label").allInnerTexts();
  await expect(dialog.getByRole("region", { name: "Next events" })).toContainText("Waterfront");
  const before = await order();
  const walk = dialog.getByRole("checkbox", { name: /^Event: Waterfront walk/ });
  await walk.check();
  await dialog.getByRole("checkbox", { name: /^Task: Pick up drawing supplies/ }).uncheck();
  await expect.poll(() => writes.length).toBe(2);
  const path = `/api/messages/threads/${question}/items/`;
  expect(writes).toEqual([
    { method: "PUT", path: path + "event/walk", body: { linked: true } },
    { method: "PUT", path: path + "task/supplies", body: { linked: false } },
  ]);
  expect(await order()).toEqual(before);

  // An appointment that is over is found as well.
  const earlier = page.waitForRequest((request) =>
    request.url().includes("types=events&from=2026-10-16"),
  );
  await dialog.getByLabel("Search tasks and events").fill("open studio");
  await earlier;
  await dialog
    .getByRole("region", { name: "Events" })
    .getByRole("checkbox", { name: /^Event: Open studio/ })
    .check();
  await dialog.getByLabel("Search tasks and events").fill("no such thing");
  await expect(dialog.getByRole("status")).toHaveText("No task or event matches.");
  // What was found with words is still there without them.
  await dialog.getByLabel("Search tasks and events").fill("");
  await expect(
    dialog.getByRole("region", { name: "Linked" }).getByRole("checkbox", { name: /Open studio/ }),
  ).toBeChecked();
  await dialog.getByRole("button", { name: "Done" }).click();
  await expect(dialog).toHaveCount(0);
  await expect(about.getByRole("listitem")).toHaveText([
    /Life drawing class/,
    /Waterfront walk/,
    /Open studio/,
  ]);
  // Nothing was written to the person.
  expect(writes).toHaveLength(3);

  await about.getByRole("link", { name: /^Event: Waterfront walk/ }).click();
  await expect(page.getByRole("heading", { name: "Waterfront walk" })).toBeVisible();
  const row = card(page, "Sam Guest");
  await expect(row.getByRole("list", { name: "Also about" }).getByRole("listitem")).toHaveText([
    /Life drawing class/,
    /Open studio/,
  ]);
  // The reminders to the user's own phone stay with their record.
  await page.goto("/#/messages/view/00000000-0000-4000-8000-0000000000b2");
  await expect(conversation.getByRole("link", { name: /^Task: Plan the weekend/ })).toBeVisible();
  await expect(conversation.getByRole("button", { name: "Link a task or event" })).toHaveCount(0);
});

test("a task or an event is linked to conversations from its own page", async ({ page }) => {
  const { writes } = await open(page, "/#/calendar/task/view/demo/museum");
  const texts = region(page, "Messages");
  await texts.getByRole("button", { name: "Link a conversation" }).click();
  await expect(page).toHaveURL(/#\/calendar\/task\/view\/demo\/museum\/messages\/link$/);
  const dialog = page.getByRole("dialog", { name: "Link conversations" });
  const guest = dialog.getByRole("checkbox", { name: /^Sam Guest/ });
  await expect(guest).not.toBeChecked();
  // Only conversations with other people can be linked, also when they are about nothing yet.
  await expect(dialog.getByRole("checkbox")).toHaveCount(3);
  await expect(dialog).toContainText("About Life drawing class, Pick up drawing supplies");
  await expect(dialog).toContainText("About no task or event yet.");
  const asked = page.waitForRequest((request) => !!request.headers()["daybyday-search"]);
  await dialog.getByLabel("Search conversations").fill("nobody");
  expect((await asked).url()).not.toContain("nobody");
  await expect(dialog.getByRole("status")).toHaveText("No conversation matches.");
  await dialog.getByLabel("Search conversations").fill("3 pm");
  await guest.check();
  await expect.poll(() => writes.length).toBe(1);
  expect(writes[0]).toEqual({
    method: "PUT",
    path: `/api/messages/threads/${question}/items/task/museum`,
    body: { linked: true },
  });
  await dialog.getByRole("button", { name: "Done" }).click();
  await expect(card(page, "Sam Guest")).toContainText("Also about");
  await expect(texts.getByRole("heading", { name: "Messages · 1" })).toBeVisible();

  // The same dialog takes it away again.
  await texts.getByRole("button", { name: "Link a conversation" }).click();
  await expect(guest).toBeChecked();
  await guest.uncheck();
  await page.keyboard.press("Escape");
  await expect(dialog).toHaveCount(0);
  await expect(card(page, "Sam Guest")).toHaveCount(0);
  await expect(texts.getByRole("button", { name: "Link a conversation" })).toBeFocused();
  // The event with which it began keeps it.
  await page.goto("/#/calendar/view/sketch/messages/link");
  await expect(guest).toBeChecked();
  await expect(guest).toBeDisabled();
  await expect(dialog).toContainText("The conversation began with this event.");
});

test("a link that the server refuses is not shown as made", async ({ page }) => {
  await open(page, `/#/messages/view/${question}/link`);
  await page.route("**/items/event/walk", (route) =>
    route.fulfill({ status: 409, json: { errorCode: "message_link_limit" } }),
  );
  const dialog = page.getByRole("dialog", { name: "Link tasks and events" });
  const walk = dialog.getByRole("checkbox", { name: /^Event: Waterfront walk/ });
  await walk.click();
  await expect(dialog.getByRole("alert")).toContainText("Unlink one of them first");
  await expect(walk).not.toBeChecked();
  await dialog.getByRole("checkbox", { name: /^Event: Book club/ }).check();
  await expect(dialog.getByRole("alert")).toHaveCount(0);
  await expect(dialog.getByRole("checkbox", { name: /^Event: Book club/ })).toBeChecked();
});

test("a deleted event stays named in its conversation and leads nowhere", async ({ page }) => {
  const demo = await open(page, "/#/messages");
  await demo.deleteEvent("sketch");
  await page.getByRole("button", { name: "Refresh messages" }).click();
  const guest = card(page, "Sam Guest");
  await expect(guest).toContainText(/Life drawing class\s*Deleted/);
  await expect(guest.getByRole("link", { name: /Life drawing class/ })).toHaveCount(0);
  await expect(guest.getByRole("link", { name: /^Task: Pick up drawing supplies/ })).toBeVisible();
  // What is deleted cannot be unlinked, so the dialog leaves it out.
  await page.goto(`/#/messages/view/${question}/link`);
  const dialog = page.getByRole("dialog", { name: "Link tasks and events" });
  await expect(dialog.getByRole("checkbox", { name: /drawing supplies/ })).toBeChecked();
  await expect(dialog.getByRole("checkbox", { name: /Life drawing class/ })).toHaveCount(0);
});

test("the conversations of an event come five at a time, and more when the user wants", async ({
  page,
}) => {
  const demo = await open(page, "/#/calendar/view/show");
  const texts = region(page, "Messages");
  const rows = texts.getByRole("list", { name: "Conversations" }).getByRole("listitem");
  const pages = texts.getByRole("navigation", { name: "Conversation pages" });
  await expect(texts.getByRole("button", { name: "Text a person" })).toBeVisible();
  await expect(rows).toHaveCount(0);
  await demo.text("event", "show", ["Kim Sample", "Alex Sample", "Robin Sample", "Jo Sample"]);
  await demo.text("event", "show", ["Max Sample"]);
  await page.reload();
  await expect(rows).toHaveCount(5);
  await expect(pages).toHaveCount(0);

  await demo.text("event", "show", ["Ash Sample"]);
  await page.reload();
  await expect(rows).toHaveCount(5);
  await expect(texts.getByRole("heading", { name: "Messages · 6" })).toBeVisible();
  await expect(pages.getByRole("status")).toHaveText("Page 1 of 2");
  await expect(pages.getByLabel("Rows per page")).toHaveValue("5");
  await pages.getByRole("button", { name: "Next" }).click();
  await expect(rows).toHaveCount(1);
  await expect(pages).toContainText("6–6 of 6");
  await expect(texts).toBeFocused();

  await pages.getByLabel("Rows per page").selectOption("10");
  await expect(rows).toHaveCount(6);
  await expect(pages.getByRole("status")).toHaveText("Page 1 of 1");
  // The browser keeps the number for every task and event, and not for the page of all messages.
  await page.reload();
  await expect(rows).toHaveCount(6);
  await expect(pages.getByLabel("Rows per page")).toHaveValue("10");
  await expect(pages.getByLabel("Rows per page").getByRole("option")).toHaveText([
    "5",
    "10",
    "25",
    "50",
  ]);
  await page.goto("/#/messages");
  await expect(
    page.getByRole("navigation", { name: "Conversation pages" }).getByLabel("Rows per page"),
  ).toHaveValue("25");
});

test("a message goes on in another conversation with the same person", async ({ page }) => {
  const { writes } = await open(page, "/#/calendar/view/walk/messages/text");
  const compose = page.getByRole("dialog", { name: "Text a person" });
  await compose.getByLabel("To", { exact: true }).selectOption("Sam Guest");
  const where = compose.getByLabel("Conversation", { exact: true });
  await expect(where.getByRole("option")).toHaveText([
    "A new one, about this event",
    "Go on: Life drawing class and 1 more",
  ]);
  const title = compose.getByRole("checkbox", { name: /^Show the title/ });
  await expect(title).toBeVisible();
  await where.selectOption("Go on: Life drawing class and 1 more");
  await expect(compose.getByRole("status")).toContainText("is linked to that conversation");
  await expect(title).toHaveCount(0);
  await compose.getByRole("button", { name: "Review message" }).click();
  // Later messages have only the words of the user, so there have to be some.
  await expect(compose.getByLabel("Your message")).toBeFocused();
  await compose.getByLabel("Your message").fill("We could walk there");
  await compose.getByRole("button", { name: "Review message" }).click();
  const review = page.getByRole("dialog", { name: "Message to Sam Guest" });
  await expect(review.getByRole("blockquote")).toHaveText("Dana Rivers: We could walk there");
  expect(writes).toMatchObject([
    {
      method: "PUT",
      path: `/api/messages/threads/${question}/items/event/walk`,
      body: { linked: true },
    },
    {
      method: "POST",
      path: "/api/messages/drafts",
      body: { sms: { itemId: "walk", participantId: sam } },
    },
  ]);
  await review.getByRole("button", { name: "Send now" }).click();
  await expect(review).toHaveCount(0);
  await card(page, "Sam Guest")
    .getByRole("link", { name: /^Sam Guest/ })
    .click();
  await expect(page).toHaveURL(new RegExp(`#/messages/view/${question}$`));

  // The next one goes on there by itself.
  await page.goto("/#/calendar/view/walk/messages/text");
  await compose.getByLabel("To", { exact: true }).selectOption("Sam Guest");
  await expect(compose.getByRole("status")).toContainText("goes on in that conversation");
  await expect(where).toHaveCount(0);
  await expect(title).toHaveCount(0);
  await compose.getByLabel("To", { exact: true }).selectOption("Lee Sample");
  await expect(compose.getByRole("status")).toHaveCount(0);
  await expect(title).toBeVisible();
});

test("an answer that is no longer what the writer saw is not sent", async ({ page }) => {
  await open(page, "/#/messages/view/" + question);
  const write = region(page, "Write a message");
  await write.getByLabel("Your message").fill("Yes, 3 pm works for me");
  await write.getByRole("button", { name: "Review message" }).click();
  await expect(write.getByRole("blockquote")).toHaveText("Dana Rivers: Yes, 3 pm works for me");
  // Another tab changes the name that starts every message.
  await page.evaluate(async () => {
    const { phone } = await (await fetch("/api/messages/sms")).json();
    await fetch("/api/messages/sms/settings", {
      method: "PUT",
      body: JSON.stringify({ ...phone, senderName: "Another Name", responsibility: false }),
    });
  });
  await write.getByRole("button", { name: "Send now" }).click();
  await expect(write.getByRole("alert")).toContainText("Nothing was sent. Read it again");
  await expect(write.getByLabel("Your message")).toHaveValue("Yes, 3 pm works for me");
  await write.getByRole("button", { name: "Review message" }).click();
  await expect(write.getByRole("blockquote")).toContainText("Another Name: Yes, 3 pm works");
  await write.getByRole("button", { name: "Send now" }).click();
  const messages = page.getByRole("list", { name: "Messages" });
  await expect(messages.getByRole("listitem").last()).toContainText("Another Name: Yes, 3 pm");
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

test("a message that belongs to no conversation waits for its owner", async ({ page }) => {
  await open(page, "/#/messages");
  await page.getByRole("button", { name: "Linked only" }).click();
  const reviews = region(page, "Messages to review");
  await expect(reviews.getByRole("listitem")).toContainText("From your phone");
  await expect(reviews).toContainText("Nothing was left that it could answer.");
  await reviews.getByRole("button", { name: "Mark as reviewed" }).click();
  await expect(reviews).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Messages, 2 waiting for you" })).toBeVisible();
});

// Texts the service number from the simulation, as the user's own phone unless somebody new writes.
async function simulate(page: Page, text: string, number?: string) {
  const simulation = region(page, "Simulation");
  await simulation
    .getByLabel("Write from")
    .selectOption(number ? "Somebody new" : { label: "Your phone (+1 ••• ••• 0142)" });
  if (number) await simulation.getByLabel("Their number or name").fill(number);
  await simulation.getByLabel("Text message").fill(text);
  await simulation.getByRole("button", { name: "Text the service number" }).click();
  await expect(simulation.getByLabel("Text message")).toHaveValue("");
}

test("replies need no code, and OpenAI reads them only for whoever wants that", async ({
  page,
}) => {
  const { writes } = await open(page, settings);
  await simulate(page, "Yes, 3 pm works");
  await simulate(page, "DONE");
  await page.goto("/#/messages/view/" + question);
  const messages = page.getByRole("list", { name: "Messages" }).getByRole("listitem");
  const answer = messages.filter({ hasText: "From your phone to the service number" });
  await expect(answer).toContainText("Yes, 3 pm works");
  await expect(answer).toContainText("Understood by OpenAI");
  await expect(messages.last()).toContainText("Dana Rivers: Yes, 3 pm works");
  await expect(messages.last()).toContainText("From the service number to Sam Guest");
  await page.goto("/#/messages");
  await expect(card(page, "Your phone")).toContainText("DONE");

  await page.goto(settings);
  await region(page, "What you receive").getByRole("link", { name: "AI for this phone" }).click();
  const choices = page.getByRole("form", { name: "AI choices" });
  const reading = choices.getByLabel("Understand replies", { exact: true });
  const sorting = choices.getByLabel("Sort messages", { exact: true });
  await expect(reading).toHaveValue("on");
  await expect(sorting).toHaveValue("on");
  await expect(choices).toContainText("DayByDay adds no phone number");
  await expect(choices.getByText("Held back")).toHaveCount(0);
  // Nothing is added from a text that nobody reads.
  await reading.selectOption("off");
  await choices.getByRole("button", { name: "Save AI choices" }).click();
  await expect(sorting).toHaveValue("on");
  await expect(choices.getByText("Held back").filter({ visible: true }).first()).toBeVisible();
  expect(writes.at(-1)).toMatchObject({
    path: "/api/messages/settings/ai",
    body: { channel: "sms", replies: false, sorting: true, allowed: true },
  });
  // Nobody waits any more and it answers no reminder, so it goes nowhere.
  await page.goto(settings);
  await simulate(page, "Is it raining?");
  await page.goto("/#/messages");
  await page.getByRole("button", { name: "Linked only" }).click();
  const review = region(page, "Messages to review").getByRole("listitem").first();
  await expect(review).toContainText("Is it raining?");
  await expect(review).toContainText("From your phone");
  await expect(review).toContainText("It is not certain");

  // Whoever turns it on where an admin did not set it up learns why nothing happens.
  const present = await page.evaluate(async () =>
    (await fetch("/api/messages/settings/ai")).json(),
  );
  for (const scope of present.scopes) scope.problem = "openai_model_required";
  await page.route("**/api/messages/settings/ai", (route) => route.fulfill({ json: present }));
  await page.goto(ai);
  await page.reload();
  await expect(choices).toContainText("openai_model_required");
});

test("a text of anybody shows, and its writer gets a name and an answer", async ({ page }) => {
  const { writes } = await open(page, "/#/messages");
  await page.getByRole("button", { name: "Linked only" }).click();
  const row = card(page, "\\+1 778-555-0163");
  await expect(row).toContainText("Hi, is this still the number of the drawing studio?");
  await expect(row).toContainText("1 new");
  await expect(row).not.toContainText("Needs review");
  await expect(row.getByRole("list")).toHaveCount(0);
  await row.getByRole("link").click();
  const conversation = region(page, "Conversation");
  await conversation.getByRole("button", { name: "Add a name" }).click();
  await expect(page).toHaveURL(new RegExp(`#/messages/view/${stranger}/person$`));
  const form = page.getByRole("dialog", { name: "Edit +1 778-555-0163" });
  await form.getByLabel("Name (optional)").fill("Robin Guest");
  await form.getByRole("button", { name: "Save" }).click();
  await expect(conversation.getByRole("heading", { name: "Robin Guest" })).toBeVisible();
  await expect(conversation.getByText(/^\+1 778-555-0163 · SMS · /)).toBeVisible();
  await expect(conversation.getByRole("button", { name: "Add a name" })).toHaveCount(0);

  // Whoever wrote first gets an answer without a consent and without anybody's responsibility.
  const write = region(page, "Write a message");
  await write.getByLabel("Your message").fill("Yes, it is");
  await write.getByRole("button", { name: "Review message" }).click();
  await expect(write.getByRole("blockquote")).toHaveText(
    "Dana Rivers: Yes, it is. Reply STOP to opt out.",
  );
  await write.getByRole("button", { name: "Send now" }).click();
  const messages = page.getByRole("list", { name: "Messages" }).getByRole("listitem");
  await expect(messages).toHaveCount(2);

  // It can be linked by hand, and every link of such a conversation can go again.
  await conversation.getByRole("button", { name: "Link a task or event" }).click();
  const link = page.getByRole("dialog", { name: "Link tasks and events" });
  const sketch = link.getByRole("checkbox", { name: /^Event: Life drawing class/ });
  await sketch.check();
  await expect(sketch).toBeEnabled();
  await link.getByRole("button", { name: "Done" }).click();
  await conversation.getByRole("link", { name: /^Event: Life drawing class/ }).click();
  await expect(card(page, "Robin Guest")).toContainText("Dana Rivers: Yes, it is.");
  expect(writes.map(({ method, path }) => method + " " + path)).toEqual([
    `PUT /api/messages/people/${strangers}`,
    "POST /api/messages/preview",
    `POST /api/messages/threads/${stranger}/reply`,
    `PUT /api/messages/threads/${stranger}/items/event/sketch`,
  ]);

  // A message about the event can go on there, although the conversation did not begin with one.
  await page.goto("/#/calendar/view/walk/messages/text");
  const compose = page.getByRole("dialog", { name: "Text a person" });
  await compose.getByLabel("To", { exact: true }).selectOption("Robin Guest");
  await expect(compose.getByLabel("Conversation", { exact: true }).getByRole("option")).toHaveText([
    "A new one, about this event",
    "Go on: Life drawing class",
  ]);
  // A company that only sends is nobody to write to.
  await expect(compose.getByRole("option", { name: "Parcel Co" })).toHaveCount(0);
});

test("a change that a text brings waits for one tap", async ({ page }) => {
  const demo = await open(page, "/#/messages/view/" + parcel);
  const conversation = region(page, "Conversation");
  const text = conversation.getByRole("list", { name: "Messages" }).getByRole("listitem");
  await expect(text).toContainText("OpenAI suggests a change to");
  await expect(text).toContainText(/From Fri, Dec 18\s+to Fri, Dec 18, \d/);
  await expect(text).toContainText("The driver asks whether to leave it at the back door.");
  await expect(region(page, "Write a message")).toContainText("This sender takes no answers.");
  const apply = text.getByRole("button", { name: "Apply change" });
  // Somebody changes the event after the page showed it, so the user looks again.
  await demo.describeEvent("delivery", "Ring twice.");
  await apply.click();
  await expect(text.getByRole("alert")).toContainText("review the latest version");
  expect((await demo.event("delivery")).startUtc).toBeNull();
  await apply.click();
  await expect(text).toContainText("You changed");
  await expect(apply).toHaveCount(0);
  await expect(conversation.getByText("Needs review")).toHaveCount(0);
  const { startUtc, description } = await demo.event("delivery");
  expect(startUtc).not.toBeNull();
  expect(description).toBe("Ring twice.\nThe driver asks whether to leave it at the back door.");
  expect(demo.writes.map(({ path, body }) => ({ path, body }))).toEqual([
    {
      path: expect.stringMatching(/^\/api\/messages\/[^/]+\/suggestion$/),
      body: { apply: true, version: expect.any(String) },
    },
    {
      path: expect.stringMatching(/^\/api\/messages\/[^/]+\/suggestion$/),
      body: { apply: true, version: expect.any(String) },
    },
  ]);
  await text.getByRole("link", { name: /^Event: Art supply delivery/ }).click();
  await expect(page.getByRole("heading", { name: "Art supply delivery" })).toBeVisible();
  await expect(card(page, "Parcel Co")).toBeVisible();
});

test("a suggestion is dismissed, also after its event was deleted", async ({ page }) => {
  const demo = await open(page, "/#/messages/view/" + parcel);
  const text = page.getByRole("list", { name: "Messages" }).getByRole("listitem");
  await expect(text.getByRole("button", { name: "Apply change" })).toBeVisible();
  await demo.deleteEvent("delivery");
  await page.reload();
  await expect(text).toContainText("Deleted event");
  await expect(text.getByRole("button", { name: "Apply change" })).toHaveCount(0);
  await text.getByRole("button", { name: "Dismiss" }).click();
  await expect(text).toContainText("You dismissed a change to");
  expect(demo.writes.at(-1)?.body).toEqual({ apply: false, version: null });
  await expect(region(page, "Conversation").getByText("Needs review")).toHaveCount(0);
});

test("OpenAI makes a task of a text only for whoever allows it", async ({ page }) => {
  const { writes } = await open(page, settings);
  await simulate(page, "Call the plumber about the tap", "604 555 0177");
  await page.goto("/#/messages");
  const row = card(page, "\\+1 604-555-0177");
  await expect(row.getByRole("link", { name: /^Task: Call the plumber/ })).toBeVisible();
  await row.getByRole("link", { name: /^\+1 604-555-0177/ }).click();
  await expect(page.getByRole("list", { name: "Messages" })).toContainText("OpenAI added");

  // The user's own text is a note when nobody waits for an answer. It goes to nobody.
  await page.goto("/#/messages/view/" + question);
  await page.getByRole("button", { name: "Mark as reviewed" }).click();
  await page.goto(settings);
  await simulate(page, "Buy milk");
  await simulate(page, "What a day");
  await page.goto("/#/messages");
  const notes = card(page, "Your notes");
  await expect(notes).toContainText("What a day");
  await expect(notes).toContainText("Needs review");
  await notes.getByRole("link", { name: /^Your notes/ }).click();
  const conversation = region(page, "Conversation");
  await expect(conversation).toContainText("OpenAI found no task and no event in it.");
  await expect(conversation.getByRole("button", { name: "Block" })).toHaveCount(0);
  await expect(region(page, "Write a message")).toHaveCount(0);
  await conversation
    .getByRole("list", { name: "Tasks and events" })
    .getByRole("link", { name: /^Task: Buy milk/ })
    .click();
  await expect(page.getByRole("heading", { name: "Buy milk" })).toBeVisible();
  await expect(card(page, "Your notes")).toBeVisible();

  await page.goto(ai);
  const choices = page.getByRole("form", { name: "AI choices" });
  await choices.getByLabel("Sort messages", { exact: true }).selectOption("off");
  await choices.getByRole("button", { name: "Save AI choices" }).click();
  await expect.poll(() => writes.at(-1)?.body).toMatchObject({ replies: true, sorting: false });
  await page.goto(settings);
  await simulate(page, "Pay the plumber", "604 555 0178");
  await page.goto("/#/messages");
  await page.getByRole("button", { name: "Linked only" }).click();
  const shown = card(page, "\\+1 604-555-0178");
  await expect(shown).toContainText("Pay the plumber");
  await expect(shown.getByRole("list")).toHaveCount(0);
});

test("whoever is blocked reaches nobody until the user allows it again", async ({ page }) => {
  const { writes } = await open(page, `/#/messages/view/${stranger}/block/${strangers}`);
  const block = page.getByRole("dialog", { name: "Block +1 778-555-0163" });
  await expect(block.getByRole("button", { name: "Cancel" })).toBeFocused();
  await expect(block).toContainText("They are not told.");
  await block.getByRole("button", { name: "Block", exact: true }).click();
  const conversation = region(page, "Conversation");
  await expect(conversation.getByText("Blocked", { exact: true })).toBeVisible();
  await expect(conversation.getByText("1 new")).toHaveCount(0);
  await expect(region(page, "Write a message")).toContainText("You blocked this person.");
  expect(writes).toEqual([
    {
      method: "POST",
      path: `/api/messages/people/${strangers}/block`,
      body: { blocked: true },
    },
  ]);

  await page.goto(settings);
  const person = region(page, "People")
    .getByRole("listitem")
    .filter({ hasText: "+1 778-555-0163" });
  await expect(person).toContainText("Blocked");
  await simulate(page, "Are you there?", "778 555 0163");
  await page.goto("/#/messages");
  await page.getByRole("button", { name: "Linked only" }).click();
  await expect(card(page, "\\+1 778-555-0163")).toHaveCount(1);
  await expect(page.getByText("Are you there?")).toHaveCount(0);
  await page.goto(settings);
  await person.getByRole("button", { name: "Unblock +1 778-555-0163" }).click();
  await expect(person).not.toContainText("Blocked");
  await simulate(page, "Hello again", "778 555 0163");
  await page.goto("/#/messages");
  await page.getByRole("button", { name: "Linked only" }).click();
  // The earlier conversation stays closed, and the new text starts another one.
  await expect(card(page, "\\+1 778-555-0163")).toHaveCount(2);
  await expect(card(page, "\\+1 778-555-0163").first()).toContainText("Hello again");

  // The list of people blocks as well, and a company that only sends needs no consent.
  await page.goto(settings);
  const company = region(page, "People").getByRole("listitem").filter({ hasText: "Parcel Co" });
  await expect(company).toContainText("Only sends");
  await expect(company.getByRole("button", { name: "Consent of Parcel Co" })).toHaveCount(0);
  await company.getByRole("button", { name: "Block Parcel Co" }).click();
  await page
    .getByRole("dialog", { name: "Block Parcel Co" })
    .getByRole("button", { name: "Block", exact: true })
    .click();
  await expect(company).toContainText("Blocked");
});

test("STOP ends messages to a person, and nobody else can undo it", async ({ page }) => {
  await open(page, settings);
  const simulation = region(page, "Simulation");
  await simulation.getByLabel("Write from").selectOption(sam);
  await simulation.getByLabel("Text message").fill("STOP");
  await simulation.getByRole("button", { name: "Text the service number" }).click();
  const row = region(page, "People").getByRole("listitem").filter({ hasText: "Sam Guest" });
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
  for (const secret of ["Could we do 3 pm", "Sam Guest", "0142", "0163", "+16045550100", "604-555"])
    expect(text).not.toContain(secret);

  await state.getByRole("button", { name: "Stop every message" }).click();
  await expect(state.getByRole("alert")).toContainText("Every message is stopped");
  expect(writes.at(-1)).toMatchObject({
    path: "/api/admin/variables/ENV_SMS_STOP",
    body: { value: "1" },
  });
  await state.getByRole("button", { name: "Resume messages" }).click();
  await expect(state.getByRole("alert")).toHaveCount(0);

  await page
    .getByRole("navigation", { name: "SMS sections" })
    .getByRole("button", { name: "Costs" })
    .click();
  await expect(region(page, "Costs")).toBeFocused();
  await expect(page).toHaveURL(/#\/admin\/sms$/);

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
    async function fits(name: string) {
      expect(await overflow(page), name).toBeLessThanOrEqual(0);
      // Nothing that a finger has to hit is smaller than the app allows, apart from links inside a sentence.
      const small = await page
        .locator(
          "main :is(button, select, a.message-chip), dialog[open] :is(button, select, .message-choice)",
        )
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
      ["settings", settings, "People"],
      ["ai", ai, "Used today"],
      ["consent", `${settings}/people/${lee}/consent`, "Consent of Lee Sample"],
      ["person", `${settings}/people/${lee}`, "Edit Lee Sample"],
      ["messages", "/#/messages", "Messages to review"],
      ["conversation", "/#/messages/view/" + question, "Write to Sam Guest"],
      ["suggestion", "/#/messages/view/" + parcel, "Write to Parcel Co"],
      ["stranger", "/#/messages/view/" + stranger, "Write to +1 778-555-0163"],
      ["block", `/#/messages/view/${stranger}/block/${strangers}`, "Block +1 778-555-0163"],
      ["link", `/#/messages/view/${question}/link`, "Link tasks and events"],
      ["record", "/#/calendar/view/sketch", "Messages · 1"],
      ["conversations", "/#/calendar/view/sketch/messages/link", "Link conversations"],
      ["admin", "/#/admin/sms", "Costs"],
      ["compose", "/#/calendar/view/sketch/messages/text", "Text a person"],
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
    // The review with everything that a first message still needs.
    await page.getByLabel("Mobile number").fill("604 555 0188");
    await page.getByLabel("Your message").fill("Hello");
    await page.getByRole("button", { name: "Review message" }).click();
    await expect(page.getByRole("button", { name: "Save and continue" })).toBeVisible();
    await fits("review");
  });
