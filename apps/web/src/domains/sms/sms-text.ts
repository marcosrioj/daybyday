import { ApiFailure, message } from "../../platform/api";

// The words for what the server tells with a stable code. A code without words here is shown as a general sentence, and
// never as the text of a provider.

// A company that writes under a name or a short number takes no answers. Nothing of what it sends from is masked.
export const onlySends = ({ maskedNumber }: { maskedNumber: string }) =>
  !/^[+•]/.test(maskedNumber);

type Outcome = { label: string; tone: string; detail: string };

// How far a message came. Sent is not delivered, and nobody can know whether a text message was read.
const outcomes = new Map<string, Outcome>([
  ["draft", { label: "Draft", tone: "", detail: "Nothing was sent. It waits for your approval." }],
  [
    "pending",
    { label: "Pending", tone: "amber", detail: "DayByDay has not given it to the provider yet." },
  ],
  [
    "accepted",
    {
      label: "Accepted",
      tone: "blue",
      detail: "The provider took it. The carrier does not have it yet.",
    },
  ],
  [
    "sent",
    {
      label: "Sent",
      tone: "blue",
      detail: "The carrier has it. Nothing says yet that it reached the phone.",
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
  ["failed", { label: "Failed", tone: "red", detail: "It did not reach the phone." }],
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
    },
  ],
  ["cancelled", { label: "Cancelled", tone: "", detail: "It was not sent." }],
  ["received", { label: "Received", tone: "", detail: "It arrived at the service number." }],
]);

export const outcomeOf = (state: string): Outcome =>
  outcomes.get(state) ?? { label: "Unknown", tone: "amber", detail: "Refresh the page." };

const sentences = new Map([
  // Why a message waits.
  ["held", "This installation holds its messages after a restore, until an admin releases them."],
  ["stopped", "Text messages are stopped on this installation for now."],
  ["catching_up", "DayByDay first reads the messages that it could have missed."],
  ["not_enabled", "This installation has not turned this kind of message on."],
  ["number_not_ready", "The service number is not ready to send."],
  ["paused", "You paused the texts to your phone."],
  ["quiet_hours", "It waits for the end of the quiet hours."],
  ["daily_limit", "The daily limit is reached. The day of the limits ends at midnight UTC."],
  ["budget", "The text message budget of this month is spent."],
  ["retrying", "The provider was busy and took nothing, so DayByDay tries again."],
  // Why it was not sent, or did not arrive.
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
  ["account_disabled", "The account is disabled."],
  ["phone_changed", "The phone was replaced or disconnected."],
  ["participant_removed", "The person was removed from your list."],
  ["person_blocked", "You blocked this person."],
  ["sends_only", "This sender takes no answers."],
  ["number_changed", "The service number changed."],
  ["mode_changed", "Text messages were turned off or changed to another mode."],
  ["item_changed", "The task or event changed after the message was written."],
  ["item_removed", "The task or event no longer exists."],
  ["closed", "The conversation is closed, or the appointment is over."],
  ["too_late", "It would have come too late to be useful."],
  ["no_answer", "The provider did not answer."],
  ["replaced", "A newer message took its place."],
  ["restored", "It was waiting when this installation was restored from a copy."],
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
  // Why a message that arrived did nothing.
  ["file", "It carried a picture or a file, which DayByDay neither opens nor keeps."],
  ["unclear", "It is not certain what it answers."],
  [
    "several",
    "Several reminders came within an hour, and this word does not say which one it answers.",
  ],
  ["nothing_waits", "Nothing was left that it could answer."],
  ["reading_limit", "OpenAI already read the most texts that it reads for one person in a day."],
  ["nothing_to_add", "OpenAI found no task and no event in it."],
  ["task_limit", "You have as many tasks as DayByDay keeps, so none was added."],
  ["event_limit", "You have as many events as DayByDay keeps, so none was added."],
  [
    "list_full",
    "Too many people wrote to you, so DayByDay did not keep who this one is from. Remove or block some in the SMS settings.",
  ],
  ["commands_off", "Acting by reply is off in your settings."],
  ["needs_sign_in", "This needs a decision in DayByDay, for example a task that repeats."],
  ["opt_out", "This person opted out."],
  ["opt_in", "This person texted START. Record a new consent before you write again."],
  // Why nothing can be written or turned on now.
  ["disabled", "Text messages are turned off on this installation."],
  ["no_key", "Create your encryption key first. It protects your messages and numbers."],
  ["no_number", "You have no service number yet. An admin assigns one."],
  ["no_phone", "Connect your own phone first."],
  ["no_sender", "Messages to other people start with your first and last name. Write it first."],
  ["no_verification", "The check of phone numbers is not set up on this installation."],
  ["choose_occurrence", "Open one date of this repeating event to use text messages with it."],
  ["country", "This number cannot receive messages from this installation."],
  ["too_long", "The message is too long. Shorten it."],
  ["own_conversation", "These are the texts between DayByDay and your own phone."],
  ["completed", "It is already completed."],
  ["no_time", "It has no date, so there is no time for a reminder."],
  ["announced", "You already got the reminder for this time."],
  ["past", "It is too late for this reminder."],
]);

// OpenAI has the same problems with a text message as with an email.
export const reasonText = (code: string) =>
  sentences.get(code) ??
  (code.startsWith("openai_")
    ? "It was not understood. " + message(new ApiFailure(0, code))
    : "Something keeps this back.");

// A reminder that falls in the quiet hours is moved or dropped, which is not the same as a message that waits.
export const reminderReason = (code: string) =>
  code === "quiet_hours"
    ? "It falls in your quiet hours, and afterwards it would be too late."
    : reasonText(code);

// What a message was for, seen by the owner of the conversation.
const kinds = new Map([
  ["reminder", "Reminder"],
  ["invitation", "First message"],
  ["text", "Message"],
  ["reply", "Answer from your phone"],
  ["notification", "Notice"],
  ["opt_out", "Opt-out"],
  ["opt_in", "Opt-in"],
  ["help", "Help"],
  ["done", "Task completed by text"],
  ["snooze", "Reminder snoozed"],
  ["confirm", "Appointment confirmed"],
  ["answer", "Message to you"],
  ["note", "Note to DayByDay"],
  ["result", "What your text did"],
  ["unmatched", "Without an effect"],
]);

export const kindText = (kind: string) => kinds.get(kind) ?? "Message";

const methods = new Map([
  ["web", "in DayByDay"],
  ["form", "on a form"],
  ["email", "by email"],
  ["message", "by written message"],
  ["reply", "by text to the service number"],
  ["spoken", "in person or on the phone"],
]);

export const methodText = (method: string) => methods.get(method) ?? "in writing";

const steps = new Map([
  ["accepted", "Accepted by the provider"],
  ["queued", "Queued at the provider"],
  ["sending", "Being given to the carrier"],
  ["sent", "Given to the carrier"],
  ["delivered", "Delivered to the phone"],
  ["undelivered", "Not delivered"],
  ["failed", "Failed"],
  ["canceled", "Cancelled at the provider"],
  ["rejected", "Refused by the provider"],
]);

export const stepText = (status: string) => steps.get(status) ?? "Another state";

const origins = new Map([
  ["request", "answer to our request"],
  ["callback", "report of the provider"],
  ["check", "looked up by DayByDay"],
]);

export const originText = (source: string) => origins.get(source) ?? "";
