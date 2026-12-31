import { useState, type FormEvent, type ReactNode } from "react";
import { Bot, Download, MessagesSquare, Plug, RefreshCw, Save, Trash2, X } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type { MessageAccountStatus, MessageStatus } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import { RouteLink } from "../../shared/ui/route-link";
import { can, mailboxesOf } from "../messages/accounts";
import { ProblemCard } from "../messages/problem-card";
import { useMessages } from "../messages/use-messages";
import { SmsCard } from "../sms/sms-card";
import { BlockedPeople } from "./blocked-people";
import { MailboxImport } from "./mailbox-import";
import { MessageRetention } from "./message-retention";
import { stillReviewing } from "./settings-route";
import { useIntegrations } from "./use-integrations";

// The words of Keeping are what the user agrees to. Other words need another version here and in MessageNotices.Keeping on
// the server, which refuses an answer to an earlier text.
const noticeVersion = "2026-12-31";

function Keeping({ days }: { days: number }) {
  return (
    <div className="message-notice">
      <p>
        <strong>What is saved.</strong> The text, subject, people and times of each email, the names
        of its files, what DayByDay did with it, and its links to your tasks and events. Everything
        that somebody wrote is encrypted with your key. The files stay in your mailbox.
      </p>
      <p>
        <strong>What is left out.</strong> Spam, email in Promotions, Social and Forums, and email
        that a filter keeps out of your inbox, unless it answers a conversation that is here.
      </p>
      <p>
        <strong>How long.</strong> A conversation is deleted here {days} days after its last change,
        or when you delete it. Incoming email sorted by AI is deleted earlier if the conversation
        has no task or event, after the period you choose in Message settings (7 days by default).
        Your mailbox is not changed by any of this.
      </p>
    </div>
  );
}

type Step = "keep" | "stop" | "import" | "cancel" | "clear";

const steps: Record<Step, { title: string; confirm: string; danger?: boolean }> = {
  keep: { title: "Save new email", confirm: "Agree and save new email" },
  stop: { title: "Stop saving email", confirm: "Stop saving" },
  import: { title: "Copy earlier email", confirm: "Agree and copy" },
  cancel: { title: "Cancel the copy", confirm: "Cancel the copy" },
  clear: { title: "Delete what is saved here", confirm: "Delete it here", danger: true },
};

const icons = { keep: Save, stop: X, import: Download, cancel: X, clear: Trash2 };

// What can be done with this mailbox now. The server looks at it again.
function possible(mailbox: MessageAccountStatus): Step[] {
  const { connected, keptUtc, keptNoticeOld, messages } = mailbox;
  const kept = !!keptUtc;
  const importing = !!mailbox.import && !mailbox.import.finishedUtc;
  const all: [Step, boolean][] = [
    ["keep", can(mailbox, "capture") && (!kept || keptNoticeOld)],
    ["import", can(mailbox, "import") && kept && !keptNoticeOld && !importing],
    ["cancel", importing],
    ["stop", connected && kept],
    ["clear", kept || Number(messages) > 0],
  ];
  return all.filter(([, allowed]) => allowed).map(([step]) => step);
}

function StepDialog({
  step,
  mailbox,
  days,
  close,
}: {
  step: Step;
  mailbox: MessageAccountStatus;
  days: number;
  close: () => void;
}) {
  const { api, write, busy } = useWrite();
  const [since, setSince] = useState("");
  const { id, label } = mailbox.account;
  const { title, confirm, danger } = steps[step];
  const actions: Record<Step, () => Promise<unknown>> = {
    keep: () => api.keepMailbox(id, { keep: true, noticeVersion }),
    stop: () => api.keepMailbox(id, { keep: false }),
    import: () => api.importMailbox(id, { sinceUtc: since + "T00:00:00Z", noticeVersion }),
    cancel: () => api.cancelMailboxImport(id),
    clear: () => api.clearMailbox(id),
  };
  const words: Record<Step, ReactNode> = {
    keep: (
      <>
        <Keeping days={days} />
        <p>
          From now on DayByDay saves the email that arrives in this mailbox and that you send from
          it. Email from before stays out, and OpenAI reads nothing because of this.
        </p>
      </>
    ),
    stop: (
      <p>
        New email is not saved any more, and a copy of earlier email that runs is cancelled. What is
        here stays. If OpenAI sorts this mailbox, it goes on, and DayByDay then keeps only which
        email it was and what came of it.
      </p>
    ),
    import: (
      <>
        <Keeping days={days} />
        <p>
          DayByDay copies what you received and sent since a day, with your drafts. It only reads:
          nothing changes in your mailbox, OpenAI reads none of it, and it adds no task, event or
          notification. A conversation about something in your planner is linked to it.
        </p>
        <Field label="Copy everything since" description="An early day can take several hours.">
          <input
            data-focus
            required
            type="date"
            min="1990-01-01"
            max={new Date().toISOString().slice(0, 10)}
            value={since}
            onChange={(event) => setSince(event.target.value)}
          />
        </Field>
      </>
    ),
    cancel: <p>What was copied stays here. You can start another copy at any time.</p>,
    clear: (
      <p>
        Every conversation of this mailbox is deleted here, with its drafts and links. Messages that
        wait are cancelled, and new email is not saved any more. You cannot take this back. Your
        mailbox keeps all its email, and your tasks and events stay.
      </p>
    ),
  };
  function run(event: FormEvent) {
    event.preventDefault();
    // What a dialog asked is done only while that dialog is open.
    if (busy || !stillReviewing("messages", step, id)) return;
    void write(actions[step], close);
  }
  return (
    <Dialog title={title} close={close}>
      <form className="stack" onSubmit={run} autoComplete="off">
        <strong>{label}</strong>
        {words[step]}
        <div className="actions">
          <button
            type="submit"
            className={danger ? "danger" : "primary"}
            disabled={busy || (step === "import" && !since)}
          >
            {confirm}
          </button>
          <button type="button" data-focus={step !== "import" || undefined} onClick={close}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  );
}

function Mailbox({ mailbox, status }: { mailbox: MessageAccountStatus; status: MessageStatus }) {
  const { path, navigate } = useRoute();
  const { api, write, busy, error } = useWrite();
  const { stamp } = useLocale();
  const { account, connected, keptUtc, checkedUtc, watchedUntilUtc } = mailbox;
  const provider = useIntegrations().data?.find((item) => item.provider === account.provider);
  const service = provider?.name ?? account.provider;
  const current = noticeVersion === status.keepingNotice;
  const offered = possible(mailbox).filter((step) => current || !["keep", "import"].includes(step));
  const step = path[2] === account.id ? offered.find((item) => item === path[1]) : undefined;
  const messages = Number(mailbox.messages);
  const captures = can(mailbox, "capture");
  const results = [
    ["Looked at", mailbox.checked],
    ["Left out by a filter", mailbox.skipped],
    ["Nothing for the planner", mailbox.ignored],
    ["Added tasks and events", mailbox.created],
    ["Not read", mailbox.failed],
  ] as const;
  return (
    <section className="panel stack" aria-label={account.label}>
      <div className="between">
        <div>
          <h2>{account.label}</h2>
          <p>
            {service} · {messages} {messages === 1 ? "message" : "messages"} saved here
          </p>
        </div>
        <span className={connected ? "badge green" : "badge amber"}>
          {connected ? "Connected" : "Not connected"}
        </span>
      </div>
      {!connected && (
        <p>
          You can still read what is saved. Connect the same account again, and DayByDay goes on
          where it stopped. Another account has its own messages and choices.
        </p>
      )}
      {mailbox.problem && mailbox.problem !== "disconnected" && (
        <ProblemCard code={mailbox.problem} />
      )}
      {connected && !captures && !mailbox.problem && (
        <p>DayByDay can write from this mailbox, and cannot save the email that arrives in it.</p>
      )}
      {(captures || keptUtc) && (
        <p>
          {keptUtc
            ? `New email is saved here since ${stamp(keptUtc)}`
            : "Its email is not saved here, so Messages shows only what you write from DayByDay."}
        </p>
      )}
      {mailbox.keptNoticeOld && (
        <p role="alert">
          The words that you agreed to have changed. Read them and agree again to go on.
        </p>
      )}
      {!current && captures && (
        <p role="alert">Refresh the page to read the words that you agree to.</p>
      )}
      <div className="actions">
        {offered.map((key) => {
          const Icon = icons[key];
          return (
            <button
              key={key}
              className={key === "keep" ? "primary" : key === "clear" ? "danger" : undefined}
              disabled={busy}
              onClick={() => navigate(["messages", key, account.id])}
            >
              <Icon aria-hidden />
              {steps[key].title}
            </button>
          );
        })}
        {captures && (keptUtc || checkedUtc) && (
          <button
            disabled={busy}
            onClick={() => void write(() => api.checkMailbox(account.id), undefined, false)}
          >
            <RefreshCw aria-hidden />
            Look for new email
          </button>
        )}
        {connected && (
          <RouteLink page="settings" path={["messages", "ai", account.id]} className="record-link">
            <Bot aria-hidden />
            AI for this mailbox
          </RouteLink>
        )}
      </div>
      {error && <p role="alert">{error}</p>}
      {mailbox.error && <ProblemCard code={mailbox.error} />}
      {checkedUtc && (
        <section className="stack" aria-label="Last look">
          <h3>Last look · {stamp(checkedUtc)}</h3>
          <dl className="data">
            {results.map(([label, value]) => (
              <div key={label}>
                <dt>{label}</dt>
                <dd>{Number(value)}</dd>
              </div>
            ))}
          </dl>
          <ContextHint>
            {watchedUntilUtc
              ? `${service} tells DayByDay at once when email arrives. This holds until ${stamp(watchedUntilUtc)} and is renewed by itself.`
              : "DayByDay looks for new email every few minutes."}
          </ContextHint>
        </section>
      )}
      {mailbox.import && <MailboxImport item={mailbox.import} />}
      {step && (
        <StepDialog
          key={step}
          step={step}
          mailbox={mailbox}
          days={Number(status.keepDays)}
          close={() => navigate(["messages"], true)}
        />
      )}
    </section>
  );
}

// The accounts that carry the messages of the user. Each works without the other, and saving, sorting and writing are
// choices of their own.
export function MessageAccounts() {
  const query = useMessages();
  const status = query.data;
  const mailboxes = mailboxesOf(status?.accounts ?? []);
  return (
    <State pending={query.isPending} error={query.isError} retry={query.refetch} keep={!!status}>
      {status && (
        <>
          <section className="panel stack" aria-label="Message accounts">
            <div>
              <h2>Message accounts</h2>
              <p>
                Email and text messages come together under Messages, and you need only one of them.
                Saving email here is your choice for each mailbox, and it never lets OpenAI read it.
              </p>
            </div>
            {!mailboxes.length && (
              <p>
                No mailbox is connected. Connect an account under Integrations and allow mail there.
              </p>
            )}
            <div className="actions">
              <RouteLink page="settings" path={["integrations"]} className="record-link">
                <Plug aria-hidden />
                Open Integrations
              </RouteLink>
              <RouteLink page="messages" path={[]} className="record-link">
                <MessagesSquare aria-hidden />
                Open Messages
              </RouteLink>
            </div>
          </section>
          <MessageRetention status={status} />
          {mailboxes.map((mailbox) => (
            <Mailbox key={mailbox.account.id} mailbox={mailbox} status={status} />
          ))}
          <SmsCard />
          <BlockedPeople />
        </>
      )}
    </State>
  );
}
