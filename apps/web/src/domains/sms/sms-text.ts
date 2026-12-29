// The words for what the server tells with a stable code. A code without words here is shown as a general sentence, and
// never as the text of a provider.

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
      detail: "It was held back, because the person did not agree to it.",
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
  ["no_consent", "There is no written consent on record."],
  ["account_disabled", "The account is disabled."],
  ["phone_changed", "The phone was replaced or disconnected."],
  ["participant_removed", "The person was removed from your list."],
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
  ["no_code", "It had no code, so nothing says for certain what it is about."],
  ["wrong_code", "The code fits nothing that this phone may do."],
  ["used_code", "The code was used before."],
  ["expired_code", "The code is too old."],
  ["too_many_codes", "Too many wrong codes came from this phone in an hour."],
  ["commands_off", "Acting by reply is off in your settings."],
  ["needs_sign_in", "This needs a decision in DayByDay, for example a task that repeats."],
  ["opt_out", "This person opted out."],
  ["opt_in", "This person texted START. Record a new consent before you write again."],
  // Why nothing can be written or turned on now.
  ["disabled", "Text messages are turned off on this installation."],
  ["no_key", "Create your encryption key first. It protects your messages and numbers."],
  ["no_number", "You have no service number yet. An admin assigns one."],
  ["no_phone", "Connect your own phone first."],
  ["no_sender", "Write your name for messages to other people in the SMS settings first."],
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

export const reasonText = (code: string) => sentences.get(code) ?? "Something keeps this back.";

// A reminder that falls in the quiet hours is moved or dropped, which is not the same as a message that waits.
export const reminderReason = (code: string) =>
  code === "quiet_hours"
    ? "It falls in your quiet hours, and afterwards it would be too late."
    : reasonText(code);

// What a message was for, seen by the owner of the conversation.
const kinds = new Map([
  ["reminder", "Reminder"],
  ["invitation", "Invitation"],
  ["text", "Message"],
  ["reply", "Answer from your phone"],
  ["notification", "Notice"],
  ["opt_out", "Opt-out"],
  ["opt_in", "Opt-in"],
  ["help", "Help"],
  ["done", "Task completed by text"],
  ["snooze", "Reminder snoozed"],
  ["confirm", "Appointment confirmed"],
  ["ask", "Question"],
  ["unmatched", "Without a conversation"],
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
