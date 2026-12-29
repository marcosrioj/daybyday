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
import { reasonText, reminderReason } from "./sms-text";
import { smsOn, smsSettingsPath, useSms } from "./use-sms";

const step = "sms";

// Writes to one person about this record. It is saved as a draft first, so that what the writer approves is exactly what
// goes out.
function Compose({ item, status, close }: { item: SmsItem; status: SmsStatus; close: () => void }) {
  const { api, write, busy, error } = useWrite();
  const [participantId, setParticipantId] = useState(status.participants[0]?.id ?? "");
  const [text, setText] = useState("");
  const [includeTitle, setIncludeTitle] = useState(false);
  const [draft, setDraft] = useState<string>();
  const person = status.participants.find(({ id }) => id === participantId);
  function review(event: FormEvent) {
    event.preventDefault();
    if (busy || !person) return;
    void write(
      () =>
        api.createSmsDraft({
          itemKind: item.itemKind,
          itemId: item.itemId,
          participantId: person.id,
          text,
          includeTitle,
        }),
      ({ id }) => setDraft(id),
      false,
    );
  }
  if (draft)
    return (
      <Dialog key="review" title={"Message to " + (person?.name ?? "a person")} close={close}>
        <SmsDraftReview id={draft} done={close} />
      </Dialog>
    );
  return (
    <Dialog key="write" title="Text a person" close={close}>
      <form className="stack field-form" onSubmit={review} autoComplete="off">
        <Field
          label="Person"
          description="Only people on your list can be chosen. Each of them agreed in writing to messages from you."
        >
          <select
            data-focus
            value={participantId}
            disabled={busy}
            onChange={(event) => setParticipantId(event.target.value)}
          >
            {status.participants.map(({ id, name, consented, suppressed }) => (
              <option key={id} value={id}>
                {name}
                {suppressed ? " (opted out)" : consented ? "" : " (no consent yet)"}
              </option>
            ))}
          </select>
        </Field>
        <MessageField
          label="Your message"
          description="DayByDay adds your name, the date and time, how to confirm or ask, and how to stop. The first message can go without words of your own."
          value={text}
          change={setText}
          disabled={busy}
        />
        <label className="check">
          <input
            type="checkbox"
            checked={includeTitle}
            disabled={busy}
            onChange={(event) => setIncludeTitle(event.target.checked)}
          />
          <span>
            Show the title in the invitation
            <small>
              “{item.title}”. The person and their carrier can read it. Later messages never repeat
              it.
            </small>
          </span>
        </label>
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          <button className="primary" type="submit" disabled={busy || !person}>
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
  const people = status.participants.length > 0;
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
              {people && status.phone && route && (
                <button onClick={() => navigate([...route.root, step])}>
                  <MessageSquarePlus aria-hidden />
                  Text a person
                </button>
              )}
              <RouteLink page="settings" path={smsSettingsPath} className="record-link">
                {!status.phone
                  ? "Connect your phone"
                  : people
                    ? "SMS settings"
                    : "Add people you can text"}
              </RouteLink>
            </div>
            {composing && people && status.phone && route && (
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
