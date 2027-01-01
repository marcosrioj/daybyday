import { codeText } from "../../platform/api";
import type { Schema } from "../../shared/types/contracts";

// The words for what the server tells with a stable code. A code without words here is shown as a general sentence, and
// never as the text of a provider.

type State = { label: string; tone: string; detail: string };

// How far a message came. Sent is not delivered, and nobody can know whether a message was read. An email has other words
// where a mail service and a phone company do different things.
const states = new Map<string, State & { email?: string }>([
  ["draft", { label: "Draft", tone: "", detail: "Nothing was sent. It waits for your approval." }],
  [
    "pending",
    {
      label: "Pending",
      tone: "amber",
      detail: "DayByDay has not given it to the provider yet.",
      email: "DayByDay has not given it to your mail service yet.",
    },
  ],
  [
    "accepted",
    {
      label: "Accepted",
      tone: "blue",
      detail: "The provider took it. The carrier does not have it yet.",
      email: "Your mail service took it. Nothing says yet whether it arrived.",
    },
  ],
  [
    "sent",
    {
      label: "Sent",
      tone: "blue",
      detail: "The carrier has it. Nothing says yet that it reached the phone.",
      email: "It is in your sent mail. No mail service says whether an email arrived.",
    },
  ],
  [
    "delivered",
    {
      label: "Delivered",
      tone: "green",
      detail: "The carrier reports that it reached the phone. Nobody can tell whether it was read.",
    },
  ],
  [
    "failed",
    {
      label: "Failed",
      tone: "red",
      detail: "It did not reach the phone.",
      email: "It was not sent, or it came back.",
    },
  ],
  [
    "expired",
    { label: "Expired", tone: "amber", detail: "It could not go out in time, so it was not sent." },
  ],
  [
    "suppressed",
    {
      label: "Suppressed",
      tone: "red",
      detail: "It was held back, because the person opted out or nothing allows it any more.",
    },
  ],
  [
    "unknown",
    {
      label: "Unknown",
      tone: "amber",
      detail:
        "The provider did not confirm it. DayByDay looks it up and never sends it a second time.",
      email:
        "Your mail service did not confirm it. DayByDay looks for it in your sent mail and never sends it a second time.",
    },
  ],
  ["cancelled", { label: "Cancelled", tone: "", detail: "It was not sent." }],
  [
    "received",
    {
      label: "Received",
      tone: "",
      detail: "It arrived at the service number.",
      email: "It arrived in your mailbox.",
    },
  ],
]);

export function stateOf(state: string, channel: string): State {
  const found = states.get(state);
  if (!found) return { label: "Unknown", tone: "amber", detail: "Refresh the page." };
  const { label, tone, detail, email } = found;
  return { label, tone, detail: (channel === "email" && email) || detail };
}

// Reasons that mean the same on every channel.
const sentences = new Map([
  // Why a message waits, or did not go out.
  ["held", "This installation holds its messages after a restore, until an admin releases them."],
  ["not_enabled", "This installation has not turned this kind of message on."],
  ["account_disabled", "The account is disabled."],
  ["participant_removed", "The person was removed from your list."],
  ["person_blocked", "You blocked this person."],
  ["item_changed", "The task or event changed after the message was written."],
  ["item_removed", "The task or event no longer exists."],
  ["closed", "The conversation is closed, or the appointment is over."],
  ["too_late", "It would have come too late to be useful."],
  ["replaced", "A newer message took its place."],
  ["restored", "It was waiting when this installation was restored from a copy."],
  ["retrying", "The provider was busy and took nothing, so DayByDay tries again."],
  ["changed", "Your choices or the message changed meanwhile, so nothing was done with it."],
  [
    "interrupted",
    "DayByDay stopped while it waited for an answer. It does not retry automatically.",
  ],
  ["in_progress", "DayByDay is still processing this arrival."],
  ["already_performed", "This message has already had its effect."],
  ["pending_review", "An offer or suggested change still needs your decision."],
  ["reviewed", "Your earlier decision still stands."],
  ["control", "A text that controls delivery cannot be run again."],
  ["unsafe_request", "The message asks for sensitive information or a suspicious payment."],
  ["no_words", "There are no new words to read."],
  ["unverified", "The mailbox could not verify who wrote this reply."],
  // Why a message that arrived did nothing.
  ["unclear", "It is not certain what it answers."],
  [
    "several",
    "Several reminders came within an hour, and this word does not say which one it answers.",
  ],
  ["nothing_waits", "Nothing was left that it could answer."],
  ["nothing_to_add", "OpenAI found no task and no event in it."],
  ["task_limit", "You have as many tasks as DayByDay keeps, so none was added."],
  ["event_limit", "You have as many events as DayByDay keeps, so none was added."],
  ["already_linked", "It is about something that this conversation is already linked to."],
  ["repeated", "It says the same as an earlier message, so nothing was added again."],
  ["read_only", "The task or event is read-only in the connected account."],
  ["needs_sign_in", "This needs a decision in DayByDay, for example a task that repeats."],
  ["code", "It holds a sign-in code, so OpenAI did not get it."],
  // What the user chose about OpenAI, or did not choose.
  ["not_allowed", "You have not allowed OpenAI for this account."],
  ["new_notice", "What you agreed to earlier does not cover this. Agree to it once."],
  ["needs_replies", "It works only with “Understand replies”."],
  ["needs_sorting", "It works only with “Sort messages”."],
  ["not_kept", "It needs the text of your messages, and you did not choose to save new email."],
  ["commands_off", "Acting by reply is off in your SMS settings."],
  ["actions_off", "An admin has not turned on acting by reply."],
  ["nothing_chosen", "You turned on nothing that OpenAI could do with it."],
  ["sorting_off", "Sorting messages is off for this account."],
  ["creation_off", "It looks like something new, and adding tasks and events is off."],
  ["linking_off", "It is about something you have, and linking is off."],
  ["suggestions_off", "It would change something you have, and suggesting changes is off."],
  ["actions_not_chosen", "It asks to act on a reminder, and you did not choose that."],
  ["relay_not_chosen", "It answers a person, and you did not choose to pass on your words."],
  ["reading_limit", "The most messages that OpenAI reads in a day were reached."],
  // Why nothing can be written or turned on now.
  ["no_key", "Create your encryption key first. It protects your messages and addresses."],
  ["choose_occurrence", "Open one date of this repeating event to use messages with it."],
  ["too_long", "The message is too long. Shorten it."],
  ["completed", "It is already completed."],
  ["no_time", "It has no date, so there is no time for a reminder."],
  ["announced", "You already got the reminder for this time."],
  ["past", "It is too late for this reminder."],
  ["unsupported", "This account cannot do this."],
  ["permission", "The account does not allow it yet. Connect it again and allow it."],
  ["not_set_up", "This is not set up on this installation yet."],
]);

const texts = new Map([
  ["stopped", "Text messages are stopped on this installation for now."],
  ["catching_up", "DayByDay first reads the messages that it could have missed."],
  ["number_not_ready", "The service number is not ready to send."],
  ["paused", "You paused the texts to your phone."],
  ["quiet_hours", "It waits for the end of the quiet hours."],
  ["daily_limit", "The daily limit is reached. The day of the limits ends at midnight UTC."],
  ["budget", "The text message budget of this month is spent."],
  ["opted_out", "This phone opted out by text."],
  [
    "no_consent",
    "This person did not agree to messages, and you did not take the responsibility for them.",
  ],
  [
    "declined",
    "This person wanted no more texts. Only their own new agreement in writing counts now.",
  ],
  [
    "unanswered",
    "This person never agreed to messages and has not answered your last ones. Wait for their answer.",
  ],
  ["no_text", "This person never agreed to messages, so say who you are and why you write."],
  ["phone_changed", "The phone was replaced or disconnected."],
  ["sends_only", "This sender takes no answers."],
  ["number_changed", "The service number changed."],
  ["mode_changed", "Text messages were turned off or changed to another mode."],
  ["no_answer", "The provider did not answer."],
  ["disconnected", "You disconnected your phone."],
  ["reminders_off", "Reminders by text are off in your settings."],
  ["forwarding_off", "Forwarded answers are off in your settings."],
  ["reminder_off", "The reminder of this task or event is off."],
  ["invalid_number", "The number does not exist."],
  ["country_blocked", "The provider does not send to this country."],
  ["not_a_mobile", "The number is a landline or cannot receive texts."],
  ["unreachable", "The phone was off or out of reach."],
  ["sender_invalid", "The provider does not accept the service number."],
  ["blocked", "The phone or its carrier blocks the service number."],
  ["filtered", "The carrier filtered the message."],
  ["unregistered", "The service number is not registered for this kind of message."],
  ["credentials", "The provider refused the access of this installation."],
  ["provider_error", "The provider reported an error."],
  ["file", "It carried a picture or a file, which DayByDay neither opens nor keeps."],
  [
    "list_full",
    "Too many people wrote to you, so DayByDay did not keep who this one is from. Remove or block some in the SMS settings.",
  ],
  ["opt_out", "This person opted out."],
  ["opt_in", "This person texted START. Record a new consent before you write again."],
  ["disabled", "Text messages are turned off on this installation."],
  ["no_number", "You have no service number yet. An admin assigns one."],
  ["no_phone", "Connect your own phone first."],
  ["no_sender", "Messages to other people start with your first and last name. Write it first."],
  ["no_verification", "The check of phone numbers is not set up on this installation."],
  ["country", "This number cannot receive messages from this installation."],
  ["own_conversation", "These are the texts between DayByDay and your own phone."],
]);

const pausedReading = "You paused OpenAI for this account.";
const emails = new Map([
  ["paused", pausedReading],
  [
    "stopped",
    "This installation holds its messages after a restore, until an admin releases them.",
  ],
  ["blocked", "You blocked this person."],
  ["closed", "The conversation is closed, or the appointment is over."],
  ["disconnected", "This account is disconnected. Connect the same one again to go on."],
  ["account_changed", "Another account was connected meanwhile."],
  ["reminder_off", "The reminder of this task or event is off."],
  ["own_conversation", "These are the reminders that DayByDay sends to your own address."],
  ["nothing_to_answer", "Nothing was sent or received here yet, so there is nothing to answer."],
  ["no_recipient", "It has no recipient yet. Add one before you send it."],
  ["no_text", "It has no text of its own, so there was nothing to read."],
  ["draft_gone", "The draft is no longer in your mailbox. It was sent or deleted there."],
  ["draft_changed", "The draft changed in your mailbox, so nothing was sent. Read it again."],
  ["draft_locked", "Your mailbox holds this draft, and DayByDay may not change mail there."],
  ["delayed", "The other mail service has not taken it yet and keeps trying."],
  ["bounce", "It came back. The address may be wrong or the mailbox full."],
  // Why an email was not looked at any further.
  ["automatic", "A system wrote it, so it is never sorted."],
  ["list", "It went to a mailing list, so it is never sorted."],
  ["calendar", "It is a notice of your calendar, which DayByDay copies by itself."],
  ["away", "It is an automatic answer of somebody who is away."],
  ["earlier", "It is from before you chose this, so only a copy is kept."],
  ["missing", "It was no longer in your mailbox."],
  ["spam", "Your mailbox put it in spam."],
  ["trash", "It is in the Trash of your mailbox."],
  ["draft", "It is still a draft in your mailbox."],
  ["known", "It is here already."],
  ["sent_copy", "It is your mailbox's copy of a message that DayByDay sent."],
  ["written_elsewhere", "You wrote it outside DayByDay."],
  ["category", "Your mailbox put it under promotions, social or forums."],
  ["not_in_inbox", "A filter kept it out of your inbox."],
  ["own_address", "You wrote it to yourself."],
]);

// The codes that say something else about a message that arrived than about one that goes out.
const arrivals = new Map([
  ["paused", pausedReading],
  ["bounce", "It says that an email could not be delivered."],
  ["delayed", "It says that an email is late. The other mail service keeps trying."],
]);

// A reason in words. The channel tells an email from a text, because the same code can name another thing there.
export const reasonText = (code: string, channel = "sms", arrived = false) =>
  (arrived ? arrivals.get(code) : undefined) ??
  (channel === "email" ? emails : texts).get(code) ??
  sentences.get(code) ??
  (code.startsWith("openai_")
    ? "It was not understood. " + (codeText(code) ?? "OpenAI gave no usable answer.")
    : (codeText(code) ?? "Something keeps this back."));

// A reminder that falls in the quiet hours is moved or dropped, which is not the same as a message that waits.
export const reminderReason = (code: string, channel = "sms") =>
  code === "quiet_hours"
    ? "It falls in your quiet hours, and afterwards it would be too late."
    : reasonText(code, channel);

// What a message was for, seen by the owner of the conversation.
const kinds = new Map([
  ["reminder", "Reminder"],
  ["invitation", "First message"],
  ["text", "Message"],
  ["reply", "Answer from you"],
  ["forward", "Forwarded message"],
  ["notification", "Notice"],
  ["opt_out", "Opt-out"],
  ["opt_in", "Opt-in"],
  ["help", "Help"],
  ["done", "Task completed by reply"],
  ["snooze", "Reminder snoozed"],
  ["confirm", "Appointment confirmed"],
  ["answer", "Message to you"],
  ["note", "Note to DayByDay"],
  ["result", "What your message did"],
  ["unmatched", "Without an effect"],
]);

export const kindText = (kind: string) => kinds.get(kind) ?? "Message";

// What kind of writer an email has, as its headers say. A person needs no word.
const natures = new Map([
  ["automatic", "Automatic message"],
  ["list", "Mailing list"],
  ["calendar", "Calendar notice"],
  ["away", "Automatic answer"],
  ["bounce", "Delivery problem"],
]);

export const natureText = (nature: string) => natures.get(nature);

const steps = new Map<string, [text: string, email?: string]>([
  ["accepted", ["Accepted by the provider", "Accepted by your mail service"]],
  ["queued", ["Queued at the provider"]],
  ["sending", ["Being given to the carrier"]],
  ["sent", ["Given to the carrier", "Found in your sent mail"]],
  ["delivered", ["Delivered to the phone"]],
  ["undelivered", ["Not delivered"]],
  ["failed", ["Failed"]],
  ["canceled", ["Cancelled at the provider"]],
  ["rejected", ["Refused by the provider", "Refused by your mail service"]],
  ["unknown", ["Not confirmed"]],
]);

export function stepText(status: string, channel: string) {
  const [text, email] = steps.get(status) ?? ["Another state"];
  return (channel === "email" && email) || text;
}

const origins = new Map([
  ["request", "answer to our request"],
  ["callback", "report of the provider"],
  ["check", "looked up by DayByDay"],
]);

export const originText = (source: string) => origins.get(source) ?? "";

type Outcome = Schema["MessageOutcomeDto"];

export const stageText = (stage: string) => stages.get(stage) ?? "Another step";
const stages = new Map([
  ["intake", "Arrival"],
  ["reply", "What it answers"],
  ["sorting", "Tasks and events"],
  ["review", "Your decision"],
]);

const thing = (kind?: string | null) =>
  kind === "task" ? "a task" : kind === "event" ? "an event" : "a task or an event";

// What one step came to. Each says what happened and claims nothing that did not.
const results = new Map<string, (outcome: Pick<Outcome, "itemKind">) => string>([
  ["waiting", () => "It waits for its turn"],
  ["started", () => "OpenAI was asked and has not answered"],
  ["saved", () => "Saved here"],
  ["revalidated", () => "Checked again"],
  ["skipped", () => "Left as it is"],
  ["failed", () => "It could not be read"],
  ["filed", () => "Put in this conversation"],
  ["noted", () => "Kept as a note that goes to nobody"],
  ["unclear", () => "It is not certain what it answers"],
  ["completed", () => "Completed a task"],
  ["snoozed", () => "Snoozed a reminder"],
  ["passed", () => "Passed on your own words"],
  ["drafted", () => "Saved your words as a draft"],
  ["confirmed", () => "Confirmed the appointment"],
  ["ignored", () => "Found nothing for the planner"],
  ["created", ({ itemKind }) => "Added " + thing(itemKind)],
  ["linked", ({ itemKind }) => "Linked it to " + thing(itemKind)],
  ["offered", ({ itemKind }) => `Suggested adding ${thing(itemKind)}. You decide.`],
  ["suggested", ({ itemKind }) => `Suggested a change to ${thing(itemKind)}. You decide.`],
  ["applied", () => "You said yes"],
  ["dismissed", () => "You said no"],
]);

export const resultText = (outcome: Pick<Outcome, "status" | "itemKind">) =>
  results.get(outcome.status)?.(outcome) ?? "Another result";

const actors = new Map([
  ["rule", "by a rule of DayByDay"],
  ["ai", "by OpenAI"],
  ["user", "by you"],
  ["assistant", "by an assistant"],
]);

export const actorText = ({ actor, agent }: Pick<Outcome, "actor" | "agent">) =>
  agent ? "by " + agent : (actors.get(actor) ?? "");

// The reasons that a choice of the user can change, each with the page that has it.
const settings = new Map<string, "ai" | "accounts" | "sms">([
  ...(
    [
      "paused",
      "not_allowed",
      "new_notice",
      "needs_replies",
      "needs_sorting",
      "nothing_chosen",
      "sorting_off",
      "creation_off",
      "linking_off",
      "suggestions_off",
      "actions_not_chosen",
      "relay_not_chosen",
      "message_list_missing",
    ] as const
  ).map((code) => [code, "ai"] as const),
  ["not_kept", "accounts"],
  ["disconnected", "accounts"],
  ["provider_reconnect", "accounts"],
  ["email_disconnected", "accounts"],
  ["commands_off", "sms"],
  ["reminders_off", "sms"],
  ["forwarding_off", "sms"],
  ["no_phone", "sms"],
]);

export const settingFor = (reason: string) => settings.get(reason);
