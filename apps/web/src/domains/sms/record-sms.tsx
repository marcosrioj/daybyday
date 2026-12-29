import { useState, type FormEvent } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { BellOff, BellRing, Link2, MessageSquarePlus, MessageSquareText } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type {
  Entry,
  SmsItem,
  SmsParticipant,
  SmsStatus,
  SmsThreadSummary,
} from "../../shared/types/contracts";
import { Dialog, State } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import { ListPagination, lastPage, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { RouteLink } from "../../shared/ui/route-link";
import { SectionTitle } from "../../shared/ui/section-title";
import { recordRoute } from "../planning/record-route";
import { leadChoices, leadText } from "./lead";
import { MessageField, SmsDraftReview } from "./sms-draft";
import { LinkConversations } from "./sms-linking";
import { LanguageField } from "./sms-people";
import { onlySends, reasonText, reminderReason } from "./sms-text";
import { firstOf, itemKey, itemsOf, itemTitle, ThreadRow } from "./thread-row";
import { smsOn, smsSettingsPath, useSms } from "./use-sms";

const step = "sms";

// Where a message to this person about this record goes. The server goes on in the open conversation that began with the
// record, else in one that the user linked to it. The others that have begun are what the user can choose instead of a new
// conversation.
function useConversations(item: SmsItem, participantId: string) {
  const { api } = useSession();
  const params = { participantId, kind: "guest", offset: 0, limit: 50 } as const;
  const { data } = useQuery({
    queryKey: ["sms", "threads", params],
    queryFn: ({ signal }) => api.smsThreads(params, signal),
    enabled: !!participantId,
  });
  const open = (participantId ? (data?.items ?? []) : []).filter(({ state }) => state === "open");
  const begun = open.filter(({ introducedUtc }) => introducedUtc);
  const key = itemKey(item);
  const here =
    open.find((thread) => {
      const first = firstOf(thread);
      return first && itemKey(first) === key;
    }) ?? begun.find((thread) => itemsOf(thread).some((known) => itemKey(known) === key));
  return { here: here?.introducedUtc ? here : undefined, others: here ? [] : begun };
}

const cut = 40;

// What a conversation is about, or its last words when somebody wrote about no task or event.
function subject(thread: SmsThreadSummary) {
  const [first, ...more] = itemsOf(thread);
  if (first) return itemTitle(first) + (more.length > 0 ? ` and ${more.length} more` : "");
  const words = thread.lastText ?? "";
  return `“${words.length > cut ? words.slice(0, cut).trimEnd() + "…" : words}”`;
}

// Why nothing goes to a person, next to their name.
const refusal = ({ suppressed, declined, blocked }: SmsParticipant) =>
  suppressed ? " (opted out)" : declined ? " (wants no texts)" : blocked ? " (blocked)" : "";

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
  const [threadId, setThreadId] = useState("");
  const [draft, setDraft] = useState<{ id: string; participantId: string }>();
  const participants = status.participants.filter((person) => !onlySends(person));
  const known = participants.find(({ id }) => id === participantId);
  const { here, others } = useConversations(item, known?.id ?? "");
  const chosen = others.find(({ id }) => id === threadId);
  const goesOn = !!(here ?? chosen);
  function review(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    // The same number brings the same person, so another try after a failure adds nobody twice.
    const to = known
      ? { participantId: known.id }
      : { number, language, name: name.trim() || null };
    void write(
      async () => {
        // Once the record is linked, the server goes on in that conversation.
        if (chosen) await api.linkSmsThread(chosen.id, item.itemKind, item.itemId, true);
        return api.createSmsDraft({
          itemKind: item.itemKind,
          itemId: item.itemId,
          text,
          includeTitle: includeTitle && !goesOn,
          ...to,
        });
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
        title={"Message to " + (person?.label ?? (name.trim() || "a new number"))}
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
          <Field label="To" description="Type a new number, or choose somebody from your list.">
            <select
              value={known ? participantId : ""}
              disabled={busy}
              onChange={(event) => {
                setParticipantId(event.target.value);
                setThreadId("");
              }}
            >
              <option value="">A new number</option>
              {participants.map((person) => (
                <option key={person.id} value={person.id}>
                  {person.label + refusal(person)}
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
                description="Only you see this name. Without one, the number stands for the person."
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
        {known && others.length > 0 && (
          <Field
            label="Conversation"
            description={`A new one tells the person what it is about. Another one goes on where you stopped, and this ${item.itemKind} is linked to it.`}
          >
            <select
              value={chosen ? threadId : ""}
              disabled={busy}
              onChange={(event) => setThreadId(event.target.value)}
            >
              <option value="">A new one, about this {item.itemKind}</option>
              {others.map((thread) => (
                <option key={thread.id} value={thread.id}>
                  Go on: {subject(thread)}
                </option>
              ))}
            </select>
          </Field>
        )}
        {chosen && (
          <p role="status">
            Your message goes on there, and this {item.itemKind} is linked to that conversation.
          </p>
        )}
        {known && here && (
          <p role="status">
            You already text {known.label} about this {item.itemKind}. Your message goes on in that
            conversation.
          </p>
        )}
        <MessageField
          label="Your message"
          description={
            goesOn
              ? "Your first and last name are put in front. A message never changes a date or a time."
              : known?.consented
                ? "Your name, the date and time and how to confirm are added. The first message can go without words of your own."
                : "Say why you write. Your first and last name are added, and in the first message to a number also how to stop."
          }
          value={text}
          change={setText}
          disabled={busy}
          required={goesOn || !known?.consented}
        />
        {!goesOn && (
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
                “{item.title}”. The person and their carrier can read it. Later messages never
                repeat it.
              </small>
            </span>
          </label>
        )}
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
  const [open, action] = route?.tail ?? [];
  const [offset, setOffset] = useState(0);
  const preference = usePageSize("texts");
  const results = usePageTarget((next) => setOffset(next - 1));
  const query = useQuery({
    queryKey: ["sms", "item", record.kind, record.id],
    queryFn: ({ signal }) => api.smsItem(record.kind, record.id!, signal),
    refetchInterval: 30_000,
  });
  // Those that began with this record and those that the user linked to it.
  const params = {
    itemKind: record.kind,
    itemId: record.id!,
    offset: offset * preference.size,
    limit: preference.size,
  };
  const list = useQuery({
    queryKey: ["sms", "threads", params],
    queryFn: ({ signal }) => api.smsThreads(params, signal),
    refetchInterval: 30_000,
    placeholderData: keepPreviousData,
  });
  const item = query.data;
  const threads = list.data?.items ?? [];
  const total = Number(list.data?.total ?? 0);
  if (list.isSuccess && offset > lastPage(total, preference.size))
    setOffset(lastPage(total, preference.size));
  const writes = !!status.phone && (status.features.participants || status.participants.length > 0);
  const close = () => route && navigate(route.root, true);
  return (
    <section
      className="stack sms-texts"
      aria-label="Text messages"
      ref={results.target}
      tabIndex={-1}
    >
      <SectionTitle icon={MessageSquareText} tone="cyan" title="Text messages" count={total} />
      <State
        pending={query.isPending || list.isPending}
        error={query.isError || list.isError}
        retry={() => Promise.all([query.refetch(), list.refetch()])}
      >
        {item && (
          <>
            <Reminder item={item} ownTimes={record.kind === "task" && !!record.reminders?.length} />
            {threads.length > 0 && (
              <ul
                className="sms-list"
                aria-label="Conversations"
                aria-busy={list.isPlaceholderData}
              >
                {threads.map((thread) => (
                  <ThreadRow key={thread.id} thread={thread} here={itemKey(item)} />
                ))}
              </ul>
            )}
            <ListPagination
              label="Conversation pages"
              page={offset + 1}
              count={threads.length}
              total={total}
              preference={preference}
              change={results.navigate}
            />
            <div className="actions">
              {writes && route && (
                <button onClick={() => navigate([...route.root, step])}>
                  <MessageSquarePlus aria-hidden />
                  Text a person
                </button>
              )}
              {status.participants.length > 0 && route && (
                <button onClick={() => navigate([...route.root, step, "link"])}>
                  <Link2 aria-hidden />
                  Link a conversation
                </button>
              )}
              <RouteLink page="settings" path={smsSettingsPath} className="record-link">
                {status.phone ? "SMS settings" : "Connect your phone"}
              </RouteLink>
            </div>
            {open === step && !action && writes && (
              <Compose item={item} status={status} close={close} />
            )}
            {open === step && action === "link" && <LinkConversations item={item} close={close} />}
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
