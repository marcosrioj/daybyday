import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { BellOff, BellRing, MessageSquarePlus, Smartphone } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type { Entry, SmsItem, SmsStatus } from "../../shared/types/contracts";
import { Dialog, State } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import { RouteLink } from "../../shared/ui/route-link";
import { recordRoute } from "../planning/record-route";
import { leadChoices, leadText } from "./lead";
import { ThreadRow } from "./messages";
import { MessageField, SmsDraftReview } from "./sms-draft";
import { LanguageField } from "./sms-people";
import { personName, reasonText, reminderReason } from "./sms-text";
import { smsOn, smsSettingsPath, useSms } from "./use-sms";

const step = "sms";

// Writes to any person about this record. The number is typed here and nobody has to be registered first: DayByDay keeps it
// with the message. It is saved as a draft, so that what the writer approves is exactly what goes out.
function Compose({ item, status, close }: { item: SmsItem; status: SmsStatus; close: () => void }) {
  const { api, write, busy, error } = useWrite();
  const [participantId, setParticipantId] = useState("");
  const [number, setNumber] = useState("");
  const [name, setName] = useState("");
  const [language, setLanguage] = useState("en");
  const [text, setText] = useState("");
  const [includeTitle, setIncludeTitle] = useState(false);
  const [draft, setDraft] = useState<{ id: string; participantId: string }>();
  const { participants } = status;
  const known = participants.find(({ id }) => id === participantId);
  function review(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    void write(
      async () => {
        // The same number brings the same person, so another try after a failure adds nobody twice.
        const to =
          known?.id ??
          (await api.createSmsParticipant({ number, language, name: name.trim() || null }));
        const { id } = await api.createSmsDraft({
          itemKind: item.itemKind,
          itemId: item.itemId,
          participantId: to,
          text,
          includeTitle,
        });
        return { id, participantId: to };
      },
      setDraft,
      false,
    );
  }
  if (draft) {
    const person = participants.find(({ id }) => id === draft.participantId);
    return (
      <Dialog
        key="review"
        title={"Message to " + (person ? personName(person) : name.trim() || "a new number")}
        close={close}
      >
        <SmsDraftReview id={draft.id} participantId={draft.participantId} done={close} />
      </Dialog>
    );
  }
  return (
    <Dialog key="write" title="Text a person" close={close}>
      <form className="stack field-form" onSubmit={review} autoComplete="off">
        {participants.length > 0 && (
          <Field label="To" description="Type a new number, or choose somebody you texted before.">
            <select
              value={known ? participantId : ""}
              disabled={busy}
              onChange={(event) => setParticipantId(event.target.value)}
            >
              <option value="">A new number</option>
              {participants.map((person) => (
                <option key={person.id} value={person.id}>
                  {personName(person)}
                  {person.suppressed ? " (opted out)" : person.declined ? " (wants no texts)" : ""}
                </option>
              ))}
            </select>
          </Field>
        )}
        {!known && (
          <>
            <div className="grid">
              <Field
                label="Mobile number"
                description="A Canadian mobile number with its area code. DayByDay keeps it, so that an answer finds this conversation and a STOP is respected."
              >
                <input
                  data-focus
                  type="tel"
                  inputMode="tel"
                  required
                  maxLength={32}
                  value={number}
                  disabled={busy}
                  placeholder={status.mode === "simulation" ? "+1 604 555 0120" : "+1"}
                  onChange={(event) => setNumber(event.target.value)}
                />
              </Field>
              <Field
                label="Name (optional)"
                description="Only you see this name. Without one, the end of the number stands for the person."
              >
                <input
                  maxLength={60}
                  value={name}
                  disabled={busy}
                  onChange={(event) => setName(event.target.value)}
                />
              </Field>
            </div>
            <LanguageField value={language} change={setLanguage} disabled={busy} />
          </>
        )}
        <MessageField
          label="Your message"
          description={
            known?.consented
              ? "Your name, the date and time and how to confirm are added. The first message can go without words of your own."
              : "Say why you write. Your first and last name are added, and in the first message to a number also how to stop."
          }
          value={text}
          change={setText}
          disabled={busy}
          required={!known?.consented}
        />
        <label className="check">
          <input
            type="checkbox"
            checked={includeTitle}
            disabled={busy}
            onChange={(event) => setIncludeTitle(event.target.checked)}
          />
          <span>
            Show the title in the first message
            <small>
              “{item.title}”. The person and their carrier can read it. Later messages never repeat
              it.
            </small>
          </span>
        </label>
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          <button className="primary" type="submit" disabled={busy}>
            Review message
          </button>
          <button type="button" disabled={busy} onClick={close}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  );
}

// A reminder on the owner's own phone. Its time follows the record, so an edit moves it.
function Reminder({ item, ownTimes }: { item: SmsItem; ownTimes: boolean }) {
  const { api, write, busy, error } = useWrite();
  const { stamp } = useLocale();
  const { reminder, problem } = item;
  const set = (enabled: boolean, leadMinutes: number | null = null) =>
    void write(() => api.setSmsReminder(item.itemKind, item.itemId, { enabled, leadMinutes }));
  if (!reminder)
    return (
      <div className="stack">
        <div className="actions">
          <button disabled={busy || !!problem} onClick={() => set(true)}>
            <BellRing aria-hidden />
            Remind me by text
          </button>
          {problem && <span>{reasonText(problem)}</span>}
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
            A text goes to your phone{" "}
            <time dateTime={reminder.dueUtc}>{stamp(reminder.dueUtc)}</time>
            {reminder.snoozedUtc ? ", as you asked by text." : "."}
          </>
        ) : (
          <>
            No text is planned.{" "}
            {reminder.reason ? reminderReason(reminder.reason) : problem ? reasonText(problem) : ""}
          </>
        )}
      </p>
      <div className="actions">
        {ownTimes ? (
          <span>It goes out at the reminder times of this task.</span>
        ) : (
          <Field
            label="When"
            description="For this record only. The usual time is in your SMS settings."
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
        <button disabled={busy} onClick={() => set(false)}>
          <BellOff aria-hidden />
          Turn off
        </button>
      </div>
      {error && <p role="alert">{error}</p>}
    </div>
  );
}

function Section({ record, status }: { record: Entry; status: SmsStatus }) {
  const { api } = useSession();
  const { page, path, navigate } = useRoute();
  const route = recordRoute(page, path);
  const composing = route?.tail[0] === step;
  const query = useQuery({
    queryKey: ["sms", "item", record.kind, record.id],
    queryFn: ({ signal }) => api.smsItem(record.kind, record.id!, signal),
    refetchInterval: 30_000,
  });
  const item = query.data;
  const writes = !!status.phone && (status.features.participants || status.participants.length > 0);
  return (
    <section className="stack sms-record" aria-label="Text messages">
      <h3>
        <Smartphone aria-hidden /> Text messages
      </h3>
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        {item && (
          <>
            <Reminder item={item} ownTimes={record.kind === "task" && !!record.reminders?.length} />
            {item.threads.length > 0 && (
              <ul className="sms-list" aria-label="Conversations">
                {item.threads.map((thread) => (
                  <ThreadRow key={thread.id} thread={thread} />
                ))}
              </ul>
            )}
            <div className="actions">
              {writes && route && (
                <button onClick={() => navigate([...route.root, step])}>
                  <MessageSquarePlus aria-hidden />
                  Text a person
                </button>
              )}
              <RouteLink page="settings" path={smsSettingsPath} className="record-link">
                {status.phone ? "SMS settings" : "Connect your phone"}
              </RouteLink>
            </div>
            {composing && writes && route && (
              <Compose item={item} status={status} close={() => navigate(route.root, true)} />
            )}
          </>
        )}
      </State>
    </section>
  );
}

// What text messages can do for one saved task or event. Nothing shows where the installation has none.
export function RecordSms({ record }: { record: Entry }) {
  const { data } = useSms();
  return record.id && data && smsOn(data) ? (
    <Section key={record.id} record={record} status={data} />
  ) : null;
}
