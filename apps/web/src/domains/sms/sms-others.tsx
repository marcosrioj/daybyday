import { useState, type FormEvent } from "react";
import { ScrollText } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import type { SmsPhone, SmsSettings, SmsStatus } from "../../shared/types/contracts";
import { Field } from "../../shared/ui/form-fields";
import { noticeVersion, responsibilityNotice } from "./sms-notice";
import { ConsentDialog } from "./sms-people";
import { useSms } from "./use-sms";

// What a request to save the settings of a phone holds before anything is changed.
export function settingsOf(phone: SmsPhone): SmsSettings {
  const { zone, quietFrom, quietTo, dayTime, senderName, reminders, commands } = phone;
  const { forwarding, previews, reading, sorting, paused } = phone;
  return {
    version: phone.version,
    leadMinutes: Number(phone.leadMinutes),
    noticeVersion,
    responsibility: !!phone.responsibleSinceUtc,
    ...{ zone, quietFrom, quietTo, dayTime, senderName },
    ...{ reminders, commands, forwarding, previews, reading, sorting, paused },
  };
}

// The server refuses anything less, because the person who gets a message has to know who writes.
export const isFullName = (name: string) =>
  name.split(/\s+/).filter((word) => /\p{L}/u.test(word)).length > 1;

export function SenderField({
  value,
  change,
  disabled,
  focus,
}: {
  value: string;
  change: (value: string) => void;
  disabled: boolean;
  focus?: boolean;
}) {
  const half = !!value.trim() && !isFullName(value);
  return (
    <div>
      <Field
        label="Your first and last name"
        description="Every message to another person starts with it, because the message is yours. The name DayByDay is never in one."
      >
        <input
          data-focus={focus || undefined}
          autoComplete="name"
          maxLength={40}
          value={value}
          disabled={disabled}
          aria-invalid={half || undefined}
          onChange={(event) => change(event.target.value)}
        />
      </Field>
      {half && <small role="status">Write your first and your last name.</small>}
    </div>
  );
}

// The user answers for texting people who did not agree. It is asked once for a service number, and the record keeps the
// date and the version of these words.
export function ResponsibilityField({
  checked,
  since,
  change,
  disabled,
}: {
  checked: boolean;
  since?: string | null;
  change: (value: boolean) => void;
  disabled: boolean;
}) {
  const { stamp } = useLocale();
  return (
    <>
      <figure className="sms-notice" aria-label="Words you accept">
        <figcaption>
          To text people who did not agree, you accept these words once. DayByDay records when:
        </figcaption>
        <blockquote>{responsibilityNotice}</blockquote>
      </figure>
      <label className="check">
        <input
          type="checkbox"
          checked={checked}
          disabled={disabled}
          onChange={(event) => change(event.target.checked)}
        />
        <span>
          I take this responsibility
          <small>
            {since
              ? `Since ${stamp(since)}. Without it, only people who agreed in writing get your messages.`
              : "It holds for every number you text, until you end it in the SMS settings."}
          </small>
        </span>
      </label>
    </>
  );
}

function Missing({
  problem,
  participantId,
  status,
  phone,
}: {
  problem: string;
  participantId: string;
  status: SmsStatus;
  phone: SmsPhone;
}) {
  const { api, write, busy, error } = useWrite();
  const [senderName, setSenderName] = useState(phone.senderName);
  const [accepted, setAccepted] = useState(false);
  const [recording, setRecording] = useState(false);
  const person = status.participants.find(({ id }) => id === participantId);
  const named = problem !== "no_sender";
  // Without the name the server does not say yet that the consent is missing as well, so both are asked at once.
  const alone = !!person && !person.consented && !person.declined && !person.suppressed;
  const asked = alone && status.features.responsibility && !phone.responsibleSinceUtc;
  function save(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    void write(() =>
      api.saveSmsSettings({
        ...settingsOf(phone),
        senderName,
        responsibility: accepted || !!phone.responsibleSinceUtc,
      }),
    );
  }
  return (
    <>
      <form
        className="stack field-form"
        onSubmit={save}
        autoComplete="off"
        aria-label="What is missing"
      >
        {!named && <SenderField value={senderName} change={setSenderName} disabled={busy} />}
        {asked && <ResponsibilityField checked={accepted} change={setAccepted} disabled={busy} />}
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          {(!named || asked) && (
            <button
              className="primary"
              type="submit"
              disabled={busy || (named ? !accepted : !isFullName(senderName))}
            >
              Save and continue
            </button>
          )}
          {named && person && !person.consented && (
            <button type="button" disabled={busy} onClick={() => setRecording(true)}>
              <ScrollText aria-hidden />
              Record their consent
            </button>
          )}
        </div>
      </form>
      {recording && person && (
        <ConsentDialog person={person} status={status} close={() => setRecording(false)} />
      )}
    </>
  );
}

const fixable = new Set(["no_sender", "no_consent", "declined"]);

// What a message to another person still needs from the user. It is asked beside the message, and once, so that nobody has
// to register a person or look for a setting before they write.
export function SmsMissing({
  problem,
  participantId,
}: {
  problem?: string | null;
  participantId?: string | null;
}) {
  const { data: status } = useSms();
  return problem && participantId && status?.phone && fixable.has(problem) ? (
    <Missing
      key={problem + status.phone.version}
      problem={problem}
      participantId={participantId}
      status={status}
      phone={status.phone}
    />
  ) : null;
}
