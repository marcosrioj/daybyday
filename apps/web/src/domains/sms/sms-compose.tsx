import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { useSession, useWrite } from "../../providers/session";
import type {
  MessageRecord,
  MessageThreadSummary,
  SmsParticipant,
  SmsStatus,
} from "../../shared/types/contracts";
import { Dialog } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import { firstOf, itemKey, itemsOf, itemTitle } from "../messages/thread-row";
import { MessageField, SmsDraftReview } from "./sms-draft";
import { LanguageField } from "./sms-people";
import { onlySends } from "./sms-text";

// Where a message to this person about this record goes. The server goes on in the open conversation that began with the
// record, else in one that the user linked to it. The others that have begun are what the user can choose instead of a new
// conversation.
function useConversations(item: MessageRecord, participantId: string) {
  const { api } = useSession();
  const params = { participantId, kind: "guest", offset: 0, limit: 50 } as const;
  const { data } = useQuery({
    queryKey: ["messages", "threads", params],
    queryFn: ({ signal }) => api.messageThreads(params, signal),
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
function subject(thread: MessageThreadSummary) {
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
export function SmsCompose({
  item,
  status,
  close,
}: {
  item: MessageRecord;
  status: SmsStatus;
  close: () => void;
}) {
  const { api, write, busy, error } = useWrite();
  const [participantId, setParticipantId] = useState("");
  const [number, setNumber] = useState("");
  const [name, setName] = useState("");
  const [language, setLanguage] = useState("en");
  const [text, setText] = useState("");
  const [includeTitle, setIncludeTitle] = useState(false);
  const [threadId, setThreadId] = useState("");
  const [draft, setDraft] = useState<{ id: string; participantId: string | null }>();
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
        if (chosen) await api.linkMessageThread(chosen.id, item.itemKind, item.itemId, true);
        return api.createMessageDraft({
          sms: {
            itemKind: item.itemKind,
            itemId: item.itemId,
            text,
            includeTitle: includeTitle && !goesOn,
            ...to,
          },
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
