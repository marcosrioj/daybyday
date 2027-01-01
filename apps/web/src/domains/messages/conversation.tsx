import { useInfiniteQuery } from "@tanstack/react-query";
import {
  Archive,
  ArchiveRestore,
  ArrowLeft,
  Ban,
  CheckCheck,
  History,
  Link2,
  MailOpen,
  Pencil,
  Trash2,
  UserRoundCheck,
} from "lucide-react";
import type { ReactNode } from "react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { parseRoute, useRoute, visit } from "../../shared/lib/route";
import type {
  Message,
  MessagePerson,
  MessageStatus,
  MessageThread,
} from "../../shared/types/contracts";
import { Dialog, State } from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { SmsDraftReview } from "../sms/sms-draft";
import { SmsMissing } from "../sms/sms-others";
import { BlockDialog, PersonForm } from "../sms/sms-people";
import { SmsReply } from "../sms/sms-reply";
import { useAccountName } from "./accounts";
import { EmailComposer } from "./email-composer";
import { MessageDelivery } from "./message-delivery";
import { MessageReplay } from "./message-replay";
import { MessageItem } from "./message-item";
import { LinkItems } from "./message-linking";
import { SettingsLink } from "./message-outcomes";
import { reasonText } from "./message-text";
import { firstOf, ItemChips, itemsOf, itemTitle, personOf, threadName } from "./thread-row";
import { after, threadPath } from "./use-messages";

function Confirm({
  title,
  action,
  busy,
  run,
  close,
  children,
}: {
  title: string;
  action: string;
  busy: boolean;
  run: () => void;
  close: () => void;
  children: ReactNode;
}) {
  return (
    <Dialog title={title} close={close}>
      <p>{children}</p>
      <div className="actions mt-5">
        <button data-focus onClick={close}>
          Cancel
        </button>
        <button className="danger" disabled={busy} onClick={run}>
          {action}
        </button>
      </div>
    </Dialog>
  );
}

function Thread({
  thread,
  messages,
  status,
  earlier,
}: {
  thread: MessageThread;
  messages: Message[];
  status: MessageStatus;
  earlier: ReactNode;
}) {
  const { path, navigate } = useRoute();
  const { stamp } = useLocale();
  const { api, write, busy, error } = useWrite();
  const nameOf = useAccountName();
  const { thread: about, number } = thread;
  const email = about.channel === "email";
  const root = threadPath(about.id);
  const [step, target] = after(root, path);
  const close = () => navigate(root, true);
  const guest = about.kind === "guest";
  const person = about.participant || (guest ? "a removed person" : "your phone");
  const account = status.accounts.find((item) => item.account.id === about.account?.id);
  // What the user keeps about somebody whom they text. Nobody that was removed from the list can be named.
  const contact = status.sms?.participants.find(({ id }) => id === about.participantId);
  const { people } = about;
  const blocked = people.filter((item) => item.blocked);
  const problem = !email && blocked.length ? "person_blocked" : thread.problem;
  const first = firstOf(about);
  // The reminders of one task or event belong to it alone.
  const linkable = guest || !first;
  const chosen = messages.find((message) => message.id === target);
  const here = () => {
    const now = parseRoute(location.hash);
    return now.page === "messages" && now.path[1] === about.id ? after(root, now.path) : undefined;
  };
  // What a dialog asked is done only while that dialog is open.
  function confirm(asked: string, action: () => Promise<unknown>, done?: () => void) {
    if (busy || here()?.[0] !== asked) return;
    close();
    void write(action, done);
  }
  const unblock = (item: MessagePerson) => () =>
    void write(() => api.blockMessagePerson(item.id, false));
  const block = (item: MessagePerson) => () => navigate([...root, "block", item.id]);
  const asked = people.find(({ id }) => id === target);
  return (
    <>
      <section className="panel stack" aria-label="Conversation">
        <div className="between">
          <div>
            <h2>{threadName(about)}</h2>
            {email && <p>{personOf(about)}</p>}
            <small>
              {number && number !== about.participant && `${number} · `}
              {about.account ? nameOf(about.account) : "The phone of this conversation is gone"}
            </small>
          </div>
          <div className="actions">
            {about.confirmedUtc && (
              <span className="badge green">Confirmed {stamp(about.confirmedUtc)}</span>
            )}
            {Number(about.unread) > 0 && (
              <span className="badge blue">{Number(about.unread)} new</span>
            )}
            {about.needsReview && <span className="badge amber">Needs review</span>}
            {blocked.length > 0 && <span className="badge red">Blocked</span>}
            {about.state === "closed" && <span className="badge">Closed</span>}
          </div>
        </div>
        <ItemChips items={itemsOf(about)} all>
          {linkable && (
            <button className="message-add" onClick={() => navigate([...root, "link"])}>
              <Link2 aria-hidden />
              Link a task or event
            </button>
          )}
          {contact && !contact.name && (
            <button className="message-add" onClick={() => navigate([...root, "person"])}>
              <Pencil aria-hidden />
              Add a name
            </button>
          )}
        </ItemChips>
        <div className="actions">
          {Number(about.unread) > 0 && (
            <button
              disabled={busy}
              onClick={() => void write(() => api.changeMessageThread(about.id, { read: true }))}
            >
              <MailOpen aria-hidden />
              Mark as read
            </button>
          )}
          {about.needsReview && (
            <button
              disabled={busy}
              onClick={() =>
                void write(() => api.changeMessageThread(about.id, { reviewed: true }))
              }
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
        {earlier}
        {messages.length ? (
          <ol className="message-thread" aria-label="Messages">
            {messages.map((message) => (
              <MessageItem
                key={message.id}
                message={message}
                thread={about}
                account={account}
                person={person}
                open={(next) => navigate([...root, next, message.id])}
              />
            ))}
          </ol>
        ) : (
          <p>There is no message here.</p>
        )}
        {email && problem && (
          <div>
            <p>{reasonText(problem, "email")}</p>
            <SettingsLink reason={problem} channel="email" accountId={about.account?.id} />
          </div>
        )}
        <div className="actions">
          {about.state === "open" ? (
            <button disabled={busy} onClick={() => navigate([...root, "close"])}>
              <Archive aria-hidden />
              Close conversation
            </button>
          ) : (
            email && (
              <button
                disabled={busy}
                onClick={() =>
                  void write(() => api.changeMessageThread(about.id, { closed: false }))
                }
              >
                <ArchiveRestore aria-hidden />
                Open again
              </button>
            )
          )}
          {people.map((item) => {
            // One person is meant by the page. Several need their names.
            const whom = people.length > 1 ? " " + item.name : "";
            return item.blocked ? (
              <button key={item.id} disabled={busy} onClick={unblock(item)}>
                <UserRoundCheck aria-hidden />
                Unblock{whom}
              </button>
            ) : (
              <button key={item.id} disabled={busy} onClick={block(item)}>
                <Ban aria-hidden />
                Block{whom}
              </button>
            );
          })}
          {email && (
            <button
              className="danger"
              disabled={busy}
              onClick={() => navigate([...root, "delete"])}
            >
              <Trash2 aria-hidden />
              Delete here
            </button>
          )}
        </div>
      </section>
      {guest &&
        !email &&
        (problem ? (
          <section className="panel stack" aria-label="Write a message">
            <h2>Write to {person}</h2>
            <p>{reasonText(problem)}</p>
            <SmsMissing problem={problem} participantId={about.participantId} />
          </section>
        ) : (
          <SmsReply threadId={about.id} person={person} />
        ))}
      {step === "link" && linkable && <LinkItems thread={about} close={close} />}
      {step === "person" && contact && <PersonForm person={contact} close={close} />}
      {step === "block" && asked && !asked.blocked && (
        <BlockDialog
          name={asked.name}
          channel={about.channel}
          busy={busy}
          close={close}
          block={() => confirm("block", () => api.blockMessagePerson(asked.id, true))}
        />
      )}
      {step === "reprocess" && chosen?.direction === "in" && account && (
        <MessageReplay
          key={chosen.id}
          accounts={[account]}
          initialId={chosen.id}
          messages={messages.filter((message) => message.direction === "in")}
          close={close}
        />
      )}
      {step === "delivery" && chosen?.direction === "out" && (
        <MessageDelivery key={chosen.id} message={chosen} close={close} />
      )}
      {step === "draft" &&
        chosen?.state === "draft" &&
        (email ? (
          <EmailComposer
            key={chosen.id}
            mode="draft"
            id={chosen.id}
            status={status}
            account={account}
            links={itemsOf(about)}
            close={close}
          />
        ) : (
          <Dialog title={"Draft for " + person} close={close}>
            <SmsDraftReview
              key={chosen.id}
              id={chosen.id}
              participantId={about.participantId}
              done={close}
            />
          </Dialog>
        ))}
      {(step === "reply" || step === "forward") && chosen?.email && (
        <EmailComposer
          key={step + chosen.id}
          mode={step}
          parent={chosen}
          status={status}
          account={account}
          links={itemsOf(about)}
          close={close}
        />
      )}
      {step === "close" && about.state === "open" && (
        <Confirm
          title="Close conversation"
          action="Close conversation"
          busy={busy}
          close={close}
          run={() => confirm("close", () => api.changeMessageThread(about.id, { closed: true }))}
        >
          Messages that wait are cancelled.{" "}
          {email
            ? "You can still read the conversation. The next email in it opens it again."
            : "You can still read the conversation, but it cannot be opened again. A later text starts a new one."}
        </Confirm>
      )}
      {step === "delete" && email && (
        <Confirm
          title="Delete the copy here"
          action="Delete the copy"
          busy={busy}
          close={close}
          run={() =>
            confirm(
              "delete",
              () => api.deleteMessageThread(about.id),
              // The reader can be somewhere else by now.
              () => here() && visit("messages", [], true),
            )
          }
        >
          Everything that DayByDay saved of this conversation is deleted, with its drafts, and
          messages that wait are cancelled. Your mailbox keeps the email, and your tasks and events
          stay. The next email in this conversation begins it here again.
        </Confirm>
      )}
    </>
  );
}

// The messages with somebody, and the tasks and events that they are about. Opening it changes nothing, here or in a
// mailbox: its owner says what is read.
export function Conversation({ id, status }: { id: string; status: MessageStatus }) {
  const { api } = useSession();
  const query = useInfiniteQuery({
    queryKey: ["messages", "thread", id],
    queryFn: ({ signal, pageParam }) => api.messageThread(id, signal, pageParam),
    initialPageParam: 0,
    getNextPageParam: (last, pages) =>
      last.hasEarlier ? pages.reduce((count, page) => count + page.messages.length, 0) : undefined,
    refetchInterval: 10_000,
  });
  const pages = query.data?.pages ?? [];
  // A message that arrives between two pages moves the others by one, so the same one can be on both.
  const messages = new Map(
    pages.toReversed().flatMap((page) => page.messages.map((message) => [message.id, message])),
  );
  return (
    <div className="stack">
      <RouteLink page="messages" path={[]} back className="record-link">
        <ArrowLeft aria-hidden />
        Back to Messages
      </RouteLink>
      <State
        pending={query.isPending}
        error={query.isError}
        retry={query.refetch}
        keep={!!pages.length}
      >
        {pages[0] && (
          <Thread
            thread={pages[0]}
            messages={[...messages.values()]}
            status={status}
            earlier={
              query.hasNextPage && (
                <div className="actions">
                  <button disabled={query.isFetching} onClick={() => void query.fetchNextPage()}>
                    <History aria-hidden />
                    Show earlier messages
                  </button>
                </div>
              )
            }
          />
        )}
      </State>
    </div>
  );
}
