import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  Archive,
  ArrowLeft,
  Ban,
  CheckCheck,
  Link2,
  MailOpen,
  Pencil,
  PencilLine,
  Send,
  Truck,
  UserRoundCheck,
} from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { parseRoute, useRoute } from "../../shared/lib/route";
import type { SmsMessage, SmsPreview, SmsThread } from "../../shared/types/contracts";
import { Dialog, State } from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { SmsDelivery } from "./sms-delivery";
import { announce, MessageField, SmsDraftReview } from "./sms-draft";
import { SmsEffect } from "./sms-effect";
import { LinkItems } from "./sms-linking";
import { SmsMissing } from "./sms-others";
import { BlockDialog, PersonForm } from "./sms-people";
import { SmsPreviewCard } from "./sms-preview";
import { kindText, outcomeOf, reasonText } from "./sms-text";
import { firstOf, ItemChips, itemsOf, itemTitle, personOf } from "./thread-row";
import { after, threadPath, useMoney, useSms } from "./use-sms";

// Which phone a message came from or went to. The notice about what somebody wrote is a message of its own.
function route({ direction, leg }: SmsMessage, person: string) {
  const other = leg === "participant" ? person : "your phone";
  return direction === "in"
    ? `From ${other} to the service number`
    : `From the service number to ${other}`;
}

function Message({
  message,
  person,
  review,
  delivery,
}: {
  message: SmsMessage;
  person: string;
  review: () => void;
  delivery: () => void;
}) {
  const { stamp } = useLocale();
  const money = useMoney();
  const outcome = outcomeOf(message.state);
  const draft = message.state === "draft";
  const segments = Number(message.segments);
  const outward = message.direction === "out" && !draft;
  return (
    <li className="sms-message" data-direction={message.direction} data-leg={message.leg}>
      <div className="between">
        <small>{draft ? `Draft for ${person}` : route(message, person)}</small>
        <span className={("badge " + outcome.tone).trim()} title={outcome.detail}>
          {outcome.label}
        </span>
      </div>
      <p className="sms-text">{message.text || "No words yet"}</p>
      {message.reason && <p className="sms-reason">{reasonText(message.reason)}</p>}
      {message.effect && <SmsEffect message={message} effect={message.effect} />}
      <div className="meta">
        <span>{kindText(message.kind)}</span>
        <time dateTime={message.createdUtc}>{stamp(message.createdUtc)}</time>
        {message.deliveredUtc && <span>Delivered {stamp(message.deliveredUtc)}</span>}
        {segments > 0 && (
          <span>
            {segments} {segments === 1 ? "segment" : "segments"} ·{" "}
            {message.priceMicros == null ? "about " : ""}
            {money(message.priceMicros ?? message.estimateMicros, message.currency)}
          </span>
        )}
        {message.source === "mcp" && <span>By {message.agent || "an assistant"}</span>}
        {message.direction === "in" && message.agent && <span>Understood by {message.agent}</span>}
      </div>
      {(draft || outward) && (
        <div className="actions">
          {draft ? (
            <button onClick={review}>
              <PencilLine aria-hidden />
              Review draft
            </button>
          ) : (
            <button onClick={delivery}>
              <Truck aria-hidden />
              Delivery
            </button>
          )}
        </div>
      )}
    </li>
  );
}

// Writes in a conversation that the other person already knows. The final text is shown before anything goes out.
function ReplyForm({ thread, person }: { thread: SmsThread; person: string }) {
  const { api, write, busy, error } = useWrite();
  const [text, setText] = useState("");
  const [preview, setPreview] = useState<SmsPreview>();
  function review(event: FormEvent) {
    event.preventDefault();
    if (busy || !text.trim()) return;
    void write(
      () => api.previewSms({ threadId: thread.thread.id, text, includeTitle: false }),
      setPreview,
      false,
    );
  }
  function send(approved: SmsPreview) {
    if (busy) return;
    void write(
      async () => {
        try {
          return await api.replySmsThread(thread.thread.id, text, approved.approval);
        } catch (failure) {
          // Something changed meanwhile, so what was approved is not what would go out.
          setPreview(undefined);
          throw failure;
        }
      },
      (result) => {
        setText("");
        setPreview(undefined);
        announce(result);
      },
      false,
    );
  }
  return (
    <section className="panel stack" aria-label="Write a message">
      <h2>Write to {person}</h2>
      {preview ? (
        <>
          <SmsPreviewCard preview={preview} />
          {error && <p role="alert">{error}</p>}
          <div className="actions">
            <button
              className="primary"
              disabled={busy || !!preview.problem}
              onClick={() => send(preview)}
            >
              <Send aria-hidden />
              Send now
            </button>
            <button disabled={busy} onClick={() => setPreview(undefined)}>
              Edit
            </button>
          </div>
          <small>A text message cannot be taken back once it is sent.</small>
        </>
      ) : (
        <form
          className="stack field-form"
          onSubmit={review}
          autoComplete="off"
          data-unsaved={text ? true : undefined}
        >
          <MessageField
            label="Your message"
            description="Your first and last name are put in front. A message never changes a task or an event."
            value={text}
            change={setText}
            disabled={busy}
          />
          {error && <p role="alert">{error}</p>}
          <div className="actions">
            <button className="primary" type="submit" disabled={busy || !text.trim()}>
              Review message
            </button>
          </div>
        </form>
      )}
    </section>
  );
}

function Thread({ thread }: { thread: SmsThread }) {
  const { path, navigate } = useRoute();
  const { stamp } = useLocale();
  const { api, write, busy, error } = useWrite();
  const { data: status } = useSms();
  const { thread: about, messages, number } = thread;
  const root = threadPath(about.id);
  const [step, target] = after(root, path);
  const close = () => navigate(root, true);
  const guest = about.kind === "guest";
  const person = about.participant || (guest ? "a removed person" : "your phone");
  // Nobody that was removed from the list can be named or blocked.
  const sender = status?.participants.find(({ id }) => id === about.participantId);
  const problem = sender?.blocked ? "person_blocked" : thread.problem;
  const first = firstOf(about);
  // The reminders of one task or event belong to it alone.
  const linkable = guest || !first;
  const chosen = messages.find((message) => message.id === target);
  // What a dialog asked is done only while that dialog is open.
  function confirm(asked: string, action: () => Promise<unknown>) {
    const now = parseRoute(location.hash);
    if (busy || now.page !== "messages" || after(root, now.path)[0] !== asked) return;
    close();
    void write(action);
  }
  return (
    <>
      <section className="panel stack" aria-label="Conversation">
        <div className="between">
          <div>
            <h2>{personOf(about)}</h2>
            {number && number !== about.participant && <small>{number}</small>}
          </div>
          <div className="actions">
            {about.confirmedUtc && (
              <span className="badge green">Confirmed {stamp(about.confirmedUtc)}</span>
            )}
            {Number(about.unread) > 0 && (
              <span className="badge blue">{Number(about.unread)} new</span>
            )}
            {about.needsReview && <span className="badge amber">Needs review</span>}
            {sender?.blocked && <span className="badge red">Blocked</span>}
            {about.state === "closed" && <span className="badge">Closed</span>}
          </div>
        </div>
        <ItemChips items={itemsOf(about)} all>
          {linkable && (
            <button className="sms-add" onClick={() => navigate([...root, "link"])}>
              <Link2 aria-hidden />
              Link a task or event
            </button>
          )}
          {sender && !sender.name && (
            <button className="sms-add" onClick={() => navigate([...root, "person"])}>
              <Pencil aria-hidden />
              Add a name
            </button>
          )}
        </ItemChips>
        <div className="actions">
          {Number(about.unread) > 0 && (
            <button
              disabled={busy}
              onClick={() => void write(() => api.changeSmsThread(about.id, { read: true }))}
            >
              <MailOpen aria-hidden />
              Mark as read
            </button>
          )}
          {about.needsReview && (
            <button
              disabled={busy}
              onClick={() => void write(() => api.changeSmsThread(about.id, { reviewed: true }))}
            >
              <CheckCheck aria-hidden />
              Mark as reviewed
            </button>
          )}
        </div>
        {about.confirmedUtc && (
          <p>
            {person} confirmed {first && about.links.length ? `“${itemTitle(first)}” at ` : ""}the
            time that the message had. If you change the time, ask them to confirm again.
          </p>
        )}
        {error && <p role="alert">{error}</p>}
        {thread.hasEarlier && <p role="status">Only the newest messages are shown.</p>}
        {messages.length ? (
          <ol className="sms-thread" aria-label="Messages">
            {messages.map((message) => (
              <Message
                key={message.id}
                message={message}
                person={person}
                review={() => navigate([...root, "draft", message.id])}
                delivery={() => navigate([...root, "delivery", message.id])}
              />
            ))}
          </ol>
        ) : (
          <p>There is no message here.</p>
        )}
        <div className="actions">
          {about.state === "open" && (
            <button disabled={busy} onClick={() => navigate([...root, "close"])}>
              <Archive aria-hidden />
              Close conversation
            </button>
          )}
          {sender?.blocked ? (
            <button
              disabled={busy}
              onClick={() => void write(() => api.blockSmsParticipant(sender.id, false))}
            >
              <UserRoundCheck aria-hidden />
              Unblock
            </button>
          ) : (
            sender && (
              <button disabled={busy} onClick={() => navigate([...root, "block"])}>
                <Ban aria-hidden />
                Block
              </button>
            )
          )}
        </div>
      </section>
      {guest &&
        (problem ? (
          <section className="panel stack" aria-label="Write a message">
            <h2>Write to {person}</h2>
            <p>{reasonText(problem)}</p>
            <SmsMissing problem={problem} participantId={about.participantId} />
          </section>
        ) : (
          <ReplyForm thread={thread} person={person} />
        ))}
      {step === "link" && linkable && <LinkItems thread={about} close={close} />}
      {step === "person" && sender && <PersonForm person={sender} close={close} />}
      {step === "block" && sender && !sender.blocked && (
        <BlockDialog
          name={person}
          busy={busy}
          close={close}
          block={() => confirm("block", () => api.blockSmsParticipant(sender.id, true))}
        />
      )}
      {step === "delivery" && chosen?.direction === "out" && (
        <SmsDelivery key={chosen.id} message={chosen} close={close} />
      )}
      {step === "draft" && chosen?.state === "draft" && (
        <Dialog title={"Draft for " + person} close={close}>
          <SmsDraftReview
            key={chosen.id}
            id={chosen.id}
            participantId={about.participantId}
            done={close}
          />
        </Dialog>
      )}
      {step === "close" && about.state === "open" && (
        <Dialog title="Close conversation" close={close}>
          <p>
            Messages that wait are cancelled. You can still read the conversation, but it cannot be
            opened again. A later text starts a new one.
          </p>
          <div className="actions mt-5">
            <button data-focus onClick={close}>
              Cancel
            </button>
            <button
              className="danger"
              disabled={busy}
              onClick={() =>
                confirm("close", () => api.changeSmsThread(about.id, { closed: true }))
              }
            >
              Close conversation
            </button>
          </div>
        </Dialog>
      )}
    </>
  );
}

// The messages with one person, and the tasks and events that they are about. Opening it changes nothing: its owner says
// what is read.
export function Conversation({ id }: { id: string }) {
  const { api } = useSession();
  const query = useQuery({
    queryKey: ["sms", "thread", id],
    queryFn: ({ signal }) => api.smsThread(id, signal),
    refetchInterval: 10_000,
  });
  return (
    <div className="stack">
      <RouteLink page="messages" path={[]} back className="record-link">
        <ArrowLeft aria-hidden />
        Back to Messages
      </RouteLink>
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        {query.data && <Thread thread={query.data} />}
      </State>
    </div>
  );
}
