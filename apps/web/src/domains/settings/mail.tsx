import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { BellOff, BellRing, CircleAlert, ExternalLink, Save, TriangleAlert } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type { MailSettings as Settings, MailStatus } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { CopyRow } from "../../shared/ui/copy-row";
import { Field } from "../../shared/ui/form-fields";
import { SearchSelect, TimeZoneField } from "../../shared/ui/search-select";
import { useTasks } from "../planning/google-tasks";
import { gmailLink, mailProblem } from "./mail-problems";
import { stillReviewing } from "./settings-route";

function ProblemCard({ code }: { code: string }) {
  const { navigate } = useRoute();
  const problem = mailProblem(code);
  const action = problem.action;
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
            <button onClick={() => navigate([action.tab])}>{action.label}</button>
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
        {status.failures.map((failure) => (
          <li key={failure.messageId + failure.failedUtc}>
            <div>
              <strong>{mailProblem(failure.code).title}</strong>
              <time dateTime={failure.failedUtc}>{time(failure.failedUtc)}</time>
            </div>
            <a
              className="provider-link"
              href={gmailLink(status.email, failure.messageId)}
              target="_blank"
              rel="noopener noreferrer"
            >
              Open in Gmail <ExternalLink aria-hidden />
            </a>
          </li>
        ))}
      </ul>
      <ContextHint>
        Failed messages are not reviewed again. Open one in Gmail to add a task or event yourself.
      </ContextHint>
    </div>
  );
}

function PushForm({
  status,
  refreshFailed,
  member,
}: {
  status: MailStatus;
  refreshFailed: boolean;
  member: boolean;
}) {
  const { api, write, busy, error } = useWrite();
  const tasks = useTasks();
  const [draft, setDraft] = useState<Settings>({
    topic: status.topic,
    subscription: status.subscription,
    serviceAccount: status.serviceAccount,
    triageEnabled: status.triageEnabled,
    taskListId: status.taskListId,
    zone: status.zone,
  });
  const text = (key: "topic" | "subscription" | "serviceAccount") => ({
    value: draft[key] ?? "",
    disabled: busy,
    spellCheck: false,
    autoComplete: "off",
    onChange: (event: { target: { value: string } }) =>
      setDraft({ ...draft, [key]: event.target.value.trim() || null }),
  });
  function save(event: FormEvent) {
    event.preventDefault();
    if (import.meta.env.DEV || refreshFailed) return;
    void write(() =>
      api.saveMailSettings({
        ...draft,
        serviceAccount: draft.serviceAccount?.toLowerCase() ?? null,
      }),
    );
  }
  const lists = tasks.data?.connected ? tasks.data.lists : [];
  return (
    <form className="stack" onSubmit={save} autoComplete="off">
      {!member && (
        <div className="grid">
          <Field
            label="Pub/Sub topic"
            description="The full topic name that Gmail publishes to, such as projects/my-project/topics/daybyday-mail."
          >
            <input {...text("topic")} placeholder="projects/my-project/topics/daybyday-mail" />
          </Field>
          <Field
            label="Push subscription"
            description="The full name of the push subscription that delivers to the endpoint above."
          >
            <input
              {...text("subscription")}
              placeholder="projects/my-project/subscriptions/daybyday-push"
            />
          </Field>
          <Field
            label="Push service account"
            description="The service account selected for authentication on the push subscription."
          >
            <input
              {...text("serviceAccount")}
              placeholder="daybyday-push@my-project.iam.gserviceaccount.com"
            />
          </Field>
        </div>
      )}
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
          description="New tasks from email go to this Google Tasks list."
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
          : "Start notifications after you save the Pub/Sub settings."}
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
        Gmail usually notifies DayByDay within seconds of new mail. There is no polling, so the last
        review changes only when new inbox mail arrives.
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
  const { api, session } = useSession();
  const { navigate } = useRoute();
  const member = session.role === "member";
  const status = useQuery({ queryKey: ["mail"], queryFn: ({ signal }) => api.mailStatus(signal) });
  const current = status.data;
  return (
    <>
      <State pending={status.isPending} error={status.isError} retry={status.refetch} />
      {current && (
        <>
          <section className="panel stack">
            <div className="between">
              <div>
                <h2>Gmail</h2>
                <p>
                  {current.email ||
                    (session.connected
                      ? "Sign in with Google again and allow Gmail to read and send email."
                      : "Connect Google first, then allow Gmail.")}
                </p>
              </div>
              <span className={current.connected ? "badge green" : "badge"}>
                {current.connected ? "Connected" : "Not allowed"}
              </span>
            </div>
            <p>
              MCP clients with <code>mail:read</code> can search and read this mailbox. Clients with{" "}
              <code>mail:send</code> can send email, replies, forwards and drafts. Clients with{" "}
              <code>mail:write</code> can manage drafts, labels, stars, archive, Trash and read
              status. Activity records each change with the email it concerns and any linked task or
              event.
            </p>
            {current.connected && (
              <p role="status">
                {current.canModify
                  ? "Gmail management is allowed. Email can be moved to Trash but never deleted permanently."
                  : "Gmail management is not allowed. Sign in with Google again and allow Gmail to manage email to use drafts, labels, stars, archive and Trash."}
              </p>
            )}
            {!current.connected && (
              <div className="actions">
                <button onClick={() => navigate(["google"])}>Open Google settings</button>
              </div>
            )}
          </section>
          <section className="panel stack" aria-label="Incoming email">
            <h2>Incoming email</h2>
            <p>
              {member
                ? "Gmail notifies DayByDay through the Google Cloud Pub/Sub topic that the owner set up. Choose how your own mail is sorted, then start notifications."
                : "Gmail notifies DayByDay through Google Cloud Pub/Sub. Create a push subscription that delivers to this endpoint with authentication enabled."}
            </p>
            {member ? (
              !current.pushConfigured && (
                <p role="status">
                  The owner has not set up Gmail notifications yet. Ask them to open Settings →
                  Mail.
                </p>
              )
            ) : current.pushEndpoint ? (
              <CopyRow label="push endpoint" value={current.pushEndpoint} />
            ) : (
              <p role="status">
                No tunnel configured. Configure the MCP hostname on the host computer to receive
                Gmail notifications.
              </p>
            )}
            {import.meta.env.DEV ? (
              <ContextHint>
                The demo uses sample data. Configure mail on the installed app.
              </ContextHint>
            ) : (
              <PushForm
                refreshFailed={status.isError}
                member={member}
                key={[
                  current.topic,
                  current.subscription,
                  current.serviceAccount,
                  current.triageEnabled,
                  current.taskListId,
                  current.zone,
                ].join("|")}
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
