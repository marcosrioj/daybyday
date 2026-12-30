import { BellOff, BellRing } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import type { MessageRecord, MessageStatus, Schema } from "../../shared/types/contracts";
import { Field } from "../../shared/ui/form-fields";
import { leadChoices, leadText } from "../sms/lead";
import { can, mailboxesOf } from "./accounts";
import { reasonText, reminderReason } from "./message-text";
import { smsOn } from "./use-messages";

type Reminder = Schema["MessageReminderDto"];
type Channel = "sms" | "email";

const names = { sms: "text", email: "email" };

// One reminder to the user, on their own phone or in their own mailbox. Its time follows the record, so an edit moves it.
function One({
  item,
  channel,
  reminder,
  problem,
  accountId,
  address,
  ownTimes,
}: {
  item: MessageRecord;
  channel: Channel;
  reminder?: Reminder;
  // Why it cannot be turned on, as a code that has words.
  problem?: string | null;
  // The mailbox that sends an email to itself, with its address when there are several.
  accountId?: string;
  address?: string;
  // The task has reminder times of its own.
  ownTimes: boolean;
}) {
  const { api, write, busy, error } = useWrite();
  const { stamp } = useLocale();
  const name = names[channel];
  const set = (enabled: boolean, leadMinutes: number | null = null) =>
    void write(() =>
      api.setMessageReminder(item.itemKind, item.itemId, {
        enabled,
        leadMinutes,
        channel,
        accountId: reminder?.accountId ?? accountId ?? null,
      }),
    );
  if (!reminder)
    return (
      <div className="stack">
        <div className="actions">
          <button disabled={busy || !!problem} onClick={() => set(true)}>
            <BellRing aria-hidden />
            Remind me by {name}
            {address && ` at ${address}`}
          </button>
          {problem && <span>{reasonText(problem, channel)}</span>}
        </div>
        {error && <p role="alert">{error}</p>}
      </div>
    );
  const lead = Number(reminder.leadMinutes);
  return (
    <div className="stack">
      <p role="status">
        {reminder.dueUtc ? (
          <>
            {channel === "sms" ? "A text goes to your phone" : "An email goes to your own address"}{" "}
            <time dateTime={reminder.dueUtc}>{stamp(reminder.dueUtc)}</time>
            {reminder.snoozedUtc && `, as you asked by ${name}.`}
          </>
        ) : (
          <>
            No {name} is planned.{" "}
            {reminder.reason
              ? reminderReason(reminder.reason, channel)
              : problem
                ? reasonText(problem, channel)
                : ""}
          </>
        )}
      </p>
      <div className="actions">
        {ownTimes ? (
          <span>It goes out at the reminder times of this task.</span>
        ) : (
          <Field
            label={channel === "sms" ? "When" : "When to send the email"}
            description={
              channel === "sms"
                ? "For this record only. The usual time is in your SMS settings."
                : "For this record only. Without a choice it is one hour before."
            }
          >
            <select
              value={reminder.ownLead ? lead : ""}
              disabled={busy}
              onChange={(event) =>
                set(true, event.target.value === "" ? null : Number(event.target.value))
              }
            >
              <option value="">
                {reminder.ownLead ? "As usual" : `As usual: ${leadText(lead)}`}
              </option>
              {leadChoices(lead).map((minutes) => (
                <option key={minutes} value={minutes}>
                  {leadText(minutes)}
                </option>
              ))}
            </select>
          </Field>
        )}
        <button
          aria-label={channel === "sms" ? "Turn off" : "Turn off the email"}
          disabled={busy}
          onClick={() => set(false)}
        >
          <BellOff aria-hidden />
          Turn off
        </button>
      </div>
      {error && <p role="alert">{error}</p>}
    </div>
  );
}

// The reminders of one task or event. A phone and a mailbox each have their own, and either can be on without the other.
export function MessageReminders({
  item,
  status,
  ownTimes,
}: {
  item: MessageRecord;
  status: MessageStatus;
  ownTimes: boolean;
}) {
  const mailboxes = mailboxesOf(status.accounts).filter((mailbox) => can(mailbox, "reminders"));
  const of = (channel: Channel) => item.reminders.find((row) => row.channel === channel);
  const email = of("email");
  // Several mailboxes are a choice, and nobody makes it for the user.
  const offered = email || item.emailProblem ? [undefined] : mailboxes;
  return (
    <>
      {smsOn(status.sms) && (
        <One
          item={item}
          channel="sms"
          reminder={of("sms")}
          problem={item.problem}
          ownTimes={ownTimes}
        />
      )}
      {(email || mailboxes.length > 0) &&
        offered.map((mailbox) => (
          <One
            key={mailbox?.account.id ?? "email"}
            item={item}
            channel="email"
            reminder={email}
            problem={item.emailProblem}
            accountId={mailbox?.account.id}
            address={mailboxes.length > 1 ? mailbox?.account.label : undefined}
            ownTimes={ownTimes}
          />
        ))}
    </>
  );
}
