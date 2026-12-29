import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { BellOff, BellRing, CircleAlert, ExternalLink, Save, TriangleAlert } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { mailLink } from "../../platform/providers";
import { useRoute, visit } from "../../shared/lib/route";
import type { MailSettings as Settings, MailStatus } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { SearchSelect, TimeZoneField } from "../../shared/ui/search-select";
import { useTasks } from "../planning/tasks";
import { mailProblem } from "./mail-problems";
import { stillReviewing } from "./settings-route";

function ProblemCard({ code }: { code: string }) {
  const { navigate } = useRoute();
  const { session } = useSession();
  const problem = mailProblem(code);
  // OpenAI belongs to the installation, so only an admin is offered a way there.
  const action =
    problem.action && "admin" in problem.action && session.role !== "admin"
      ? undefined
      : problem.action;
  const Icon = problem.tone === "amber" ? TriangleAlert : CircleAlert;
  return (
    <div role="alert" className={"problem-card " + problem.tone}>
      <Icon aria-hidden />
      <div>
        <strong>{problem.title}</strong>
        <p>{problem.detail}</p>
        {action &&
          ("href" in action ? (
            <a
              className="provider-link"
              href={action.href}
              target="_blank"
              rel="noopener noreferrer"
            >
              {action.label} <ExternalLink aria-hidden />
            </a>
          ) : (
            <button
              onClick={() =>
                "tab" in action ? navigate([action.tab]) : visit("admin", [action.admin])
              }
            >
              {action.label}
            </button>
          ))}
        <small>
          Code <code>{code}</code>
        </small>
      </div>
    </div>
  );
}

function RecentFailures({ status, time }: { status: MailStatus; time: (value: string) => string }) {
  if (!status.failures.length) return null;
  return (
    <div className="stack">
      <h3>Recent failures</h3>
      <ul className="failure-list" aria-label="Recent failures">
        {status.failures.map((failure) => {
          const link = mailLink(status.provider, status.email, failure.messageId);
          return (
            <li key={failure.messageId + failure.failedUtc}>
              <div>
                <strong>{mailProblem(failure.code).title}</strong>
                <time dateTime={failure.failedUtc}>{time(failure.failedUtc)}</time>
              </div>
              {link && (
                <a className="provider-link" href={link} target="_blank" rel="noopener noreferrer">
                  Open message <ExternalLink aria-hidden />
                </a>
              )}
            </li>
          );
        })}
      </ul>
      <ContextHint>
        Failed messages are not reviewed again. Open one to add a task or event yourself.
      </ContextHint>
    </div>
  );
}

// How new mail becomes tasks and events. The notification channel itself belongs to the installation.
function SortingForm({ status, refreshFailed }: { status: MailStatus; refreshFailed: boolean }) {
  const { api, write, busy, error } = useWrite();
  const tasks = useTasks();
  const [draft, setDraft] = useState<Settings>({
    triageEnabled: status.triageEnabled,
    taskListId: status.taskListId,
    zone: status.zone,
  });
  function save(event: FormEvent) {
    event.preventDefault();
    if (import.meta.env.DEV || refreshFailed) return;
    void write(() => api.saveMailSettings(draft));
  }
  const lists = tasks.data?.lists ?? [];
  return (
    <form className="stack" onSubmit={save} autoComplete="off">
      <label className="check">
        <input
          type="checkbox"
          checked={draft.triageEnabled}
          disabled={busy}
          onChange={(event) => setDraft({ ...draft, triageEnabled: event.target.checked })}
        />
        <span>
          Create tasks and events from relevant email
          <small>
            OpenAI reviews each new inbox message. Promotions, social updates and spam are skipped.
          </small>
        </span>
      </label>
      <div className="grid">
        <SearchSelect
          label="Task list"
          description="New tasks from email go to this list."
          placeholder={tasks.isPending ? "Loading lists…" : "Find a list"}
          options={lists.map((list) => ({ value: list.id, label: list.title }))}
          value={draft.taskListId ?? ""}
          clearLabel="No list"
          disabled={busy}
          onChange={(value) => setDraft({ ...draft, taskListId: value || null })}
        />
        <TimeZoneField
          value={draft.zone}
          disabled={busy}
          onChange={(zone) => setDraft({ ...draft, zone })}
          description="Relative dates and times in email are read in this time zone."
        />
      </div>
      {draft.triageEnabled && !draft.taskListId && (
        <p role="status">Choose a task list to create tasks from email.</p>
      )}
      {error && <p role="alert">{error}</p>}
      <div className="actions">
        <button
          className="primary"
          type="submit"
          disabled={
            busy ||
            refreshFailed ||
            import.meta.env.DEV ||
            (draft.triageEnabled && !draft.taskListId)
          }
        >
          <Save />
          Save mail settings
        </button>
      </div>
    </form>
  );
}

function Notifications({ status }: { status: MailStatus }) {
  const { api, write, busy, error } = useWrite();
  const { intl } = useLocale();
  const { path, navigate } = useRoute();
  const confirming = !import.meta.env.DEV && path.length === 2 && path[1] === "stop";
  const close = () => navigate(["mail"], true);
  const time = (value: string) =>
    intl.formatDate(value, { dateStyle: "medium", timeStyle: "short" });
  function stop() {
    if (!confirming || busy || !stillReviewing("mail", "stop")) return;
    close();
    void write(() => api.stopMailWatch());
  }
  return (
    <section className="panel stack" aria-label="Notifications">
      <div className="between">
        <h2>Notifications</h2>
        <span className={status.watching ? "badge green" : "badge"}>
          {status.watching ? "Receiving" : "Stopped"}
        </span>
      </div>
      <p>
        {status.watching && status.watchExpiresUtc
          ? `Notifications end ${time(status.watchExpiresUtc)} unless renewed. DayByDay renews them when mail arrives in their last three days.`
          : "Start notifications to have new mail reviewed as it arrives."}
      </p>
      {status.lastSyncUtc && (
        <dl className="data">
          <div>
            <dt>Last review</dt>
            <dd>{time(status.lastSyncUtc)}</dd>
          </div>
          <div>
            <dt>Messages reviewed</dt>
            <dd>{status.lastChecked}</dd>
          </div>
          <div>
            <dt>Skipped by filters</dt>
            <dd>{status.lastSkipped}</dd>
          </div>
          <div>
            <dt>Ignored by OpenAI</dt>
            <dd>{status.lastIgnored}</dd>
          </div>
          <div>
            <dt>Records created</dt>
            <dd>{status.lastCreated}</dd>
          </div>
          <div>
            <dt>Failed</dt>
            <dd className={status.lastFailed ? "danger" : undefined}>{status.lastFailed}</dd>
          </div>
        </dl>
      )}
      <ContextHint>
        Your mail provider usually notifies DayByDay within seconds of new mail. The last review
        changes only when new inbox mail arrives.
      </ContextHint>
      {status.lastSyncUtc && (
        <ContextHint>
          Filters skip spam, sent mail, mail from your own address and the Promotions, Social and
          Forums categories before OpenAI sees them. To test sorting, send from another account.
        </ContextHint>
      )}
      {status.lastError && <ProblemCard code={status.lastError} />}
      <RecentFailures status={status} time={time} />
      {error && <p role="alert">{error}</p>}
      {import.meta.env.DEV ? (
        <ContextHint>Start notifications on the installed app.</ContextHint>
      ) : (
        <div className="actions">
          <button
            className="primary"
            disabled={busy || !status.connected || !status.pushConfigured}
            onClick={() => void write(() => api.watchMail())}
          >
            <BellRing />
            {status.watching ? "Renew notifications" : "Start notifications"}
          </button>
          {status.watching && (
            <button className="danger" disabled={busy} onClick={() => navigate(["mail", "stop"])}>
              <BellOff />
              Stop notifications
            </button>
          )}
        </div>
      )}
      {confirming && (
        <Dialog title="Stop notifications" close={close}>
          <p>
            DayByDay will stop receiving new email notifications and will not review messages that
            arrive while stopped. Existing tasks and events remain.
          </p>
          <div className="actions mt-5">
            <button data-focus onClick={close}>
              Cancel
            </button>
            <button className="danger" disabled={busy} onClick={stop}>
              Confirm
            </button>
          </div>
        </Dialog>
      )}
    </section>
  );
}

export function MailSettings() {
  const { api } = useSession();
  const { navigate } = useRoute();
  const status = useQuery({ queryKey: ["mail"], queryFn: ({ signal }) => api.mailStatus(signal) });
  const openai = useQuery({ queryKey: ["openai"], queryFn: ({ signal }) => api.openAi(signal) });
  const current = status.data;
  return (
    <>
      <State pending={status.isPending} error={status.isError} retry={status.refetch} />
      {current && (
        <>
          <section className="panel stack" aria-label="Mailbox">
            <div className="between">
              <div>
                <h2>Mailbox</h2>
                <p>
                  {current.connected
                    ? current.email
                    : "Connect an account that includes mail under Integrations."}
                </p>
              </div>
              <span className={current.connected ? "badge green" : "badge"}>
                {current.connected ? "Connected" : "Not connected"}
              </span>
            </div>
            <p>
              Your assistants use this mailbox with the permissions you give them:{" "}
              <code>mail:read</code> to search and read, <code>mail:write</code> to write drafts and
              manage labels, stars, archive and read status, and <code>mail:send</code> to send,
              reply, forward, move email to Trash and delete drafts. Activity records each change
              with the email it concerns and any linked task or event.
            </p>
            {current.connected && (
              <p role="status">
                {current.canModify
                  ? "Organizing mail is allowed. Email can be moved to Trash but never deleted permanently."
                  : "Organizing mail is not allowed. Connect the account again and allow it to use drafts, labels, stars, archive and Trash."}
              </p>
            )}
            {(!current.connected || !current.canModify) && (
              <div className="actions">
                <button onClick={() => navigate(["integrations"])}>Open Integrations</button>
              </div>
            )}
          </section>
          <section className="panel stack" aria-label="Incoming email">
            <h2>Incoming email</h2>
            <p>
              DayByDay can review each new inbox message and turn the relevant ones into tasks and
              events.
            </p>
            {!current.pushConfigured && (
              <p role="status">
                Mail notifications are not set up on this installation yet. An admin sets them up
                under Variables.
              </p>
            )}
            {openai.data?.mail.ready === false && (
              <p role="status">
                Email sorting is not available right now, because OpenAI is not set up on this
                installation.
              </p>
            )}
            {import.meta.env.DEV ? (
              <ContextHint>
                The demo uses sample data. Configure mail on the installed app.
              </ContextHint>
            ) : (
              <SortingForm
                refreshFailed={status.isError}
                key={[current.triageEnabled, current.taskListId, current.zone].join("|")}
                status={current}
              />
            )}
          </section>
          {!status.isError && <Notifications status={current} />}
        </>
      )}
    </>
  );
}
