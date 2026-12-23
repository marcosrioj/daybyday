import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import { message } from "../../platform/api";
import type { Schema } from "../../shared/types/contracts";

type Conflict = Schema["SyncConflictDto"];
type Version = Record<string, unknown> | null | undefined;

// The text a record shows in one version. A local record and the provider's copy are shaped differently, so each
// field is read from the names either side uses.
export function describeVersion(value: unknown): [string, string][] {
  if (!value || typeof value !== "object") return [];
  const record = value as Record<string, unknown>;
  const start = record.start as { dateTime?: string; date?: string } | undefined;
  const text = (...candidates: unknown[]) => {
    const found = candidates.find((candidate) => typeof candidate === "string" && candidate !== "");
    return typeof found === "string" ? found : "";
  };
  const rows: [string, string][] = [
    ["Title", text(record.title, record.summary)],
    ["Notes", text(record.description)],
    ["Location", text(record.location)],
    [
      "When",
      text(
        record.startUtc,
        record.startDate,
        start?.dateTime,
        start?.date,
        record.dueDate,
        record.deadline,
      ),
    ],
    ["Done", typeof record.completed === "boolean" ? (record.completed ? "Yes" : "No") : ""],
    ["Subtask", record.parentId ? "Yes" : ""],
    ["Deleted here", record.deleted === true ? "Yes" : ""],
    ["Tasks there", typeof record.tasks === "number" ? String(record.tasks) : ""],
  ];
  return rows.filter(([, text]) => text !== "");
}

function VersionCard({
  heading,
  value,
  empty,
}: {
  heading: string;
  value: Version;
  empty: string;
}) {
  const fields = describeVersion(value);
  return (
    <div className="stack">
      <h4>{heading}</h4>
      {fields.length === 0 ? (
        <p>{empty}</p>
      ) : (
        <dl className="data">
          {fields.map(([label, text]) => (
            <div key={label}>
              <dt>{label}</dt>
              <dd>{text.length > 280 ? text.slice(0, 280) + "…" : text}</dd>
            </div>
          ))}
        </dl>
      )}
    </div>
  );
}

const reasons: Record<string, (name: string) => string> = {
  changed_both_sides: (name) => `Changed here and in ${name}`,
  task_missing: (name) => `Deleted in ${name}`,
  calendar_event_missing: (name) => `Deleted in ${name}`,
  task_read_only: (name) => `${name} does not allow edits to this task`,
  event_read_only: (name) => `${name} does not allow edits to this event`,
  provider_denied: (name) => `${name} refused the edit`,
  invalid_task: (name) => `${name} rejected the edit`,
  invalid_calendar_event: (name) => `${name} rejected the edit`,
  remote_list_not_empty: (name) => `${name} still holds tasks in this list`,
};

const kinds: Record<string, string> = { event: "Event", task_list: "Task list", task: "Task" };

// A record that the provider no longer holds is sent again when kept, or deleted here. A deleted list that still holds
// tasks there is deleted there too when kept, or brought back here.
function choices(conflict: Conflict, gone: boolean, name: string): [string, string] {
  if (conflict.kind === "task_list")
    return [`Delete it in ${name} too`, "Bring the list back here"];
  return gone
    ? [`Keep it and send it to ${name} again`, "Delete it here too"]
    : ["Keep mine", `Keep ${name}'s`];
}

function ConflictCard({
  conflict,
  name,
  busy,
  choose,
}: {
  conflict: Conflict;
  name: string;
  busy: boolean;
  choose: (keep: "mine" | "theirs") => void;
}) {
  const gone = conflict.remote == null;
  const [mine, theirs] = choices(conflict, gone, name);
  return (
    <article className="panel stack" aria-label={`Conflict: ${conflict.title}`}>
      <h3>{conflict.title}</h3>
      <p>
        {kinds[conflict.kind] ?? "Task"} · {reasons[conflict.reason]?.(name) ?? conflict.reason}
      </p>
      <div className="grid">
        <VersionCard heading="Here" value={conflict.local as Version} empty="Not available." />
        <VersionCard
          heading={name}
          value={conflict.remote as Version}
          empty={gone ? `${name} no longer has this record, or it could not be read.` : ""}
        />
      </div>
      <div className="actions">
        <button disabled={busy} onClick={() => choose("mine")}>
          {mine}
        </button>
        <button disabled={busy} onClick={() => choose("theirs")}>
          {theirs}
        </button>
      </div>
    </article>
  );
}

// The two-way sync. It shows what waits, what failed and what changed on both sides, and never overwrites a record until
// its user chooses.
export function ProviderSync({ name }: { name: string }) {
  const { api } = useSession();
  const { intl } = useLocale();
  const { write, busy, error } = useWrite();
  const [summary, setSummary] = useState("");
  const status = useQuery({
    queryKey: ["sync-status"],
    queryFn: ({ signal }) => api.syncStatus(signal),
    staleTime: 15_000,
  });
  const conflicts = useQuery({
    queryKey: ["sync-conflicts"],
    queryFn: ({ signal }) => api.syncConflicts(signal),
    staleTime: 15_000,
  });
  const counts = status.data;
  const open = Array.isArray(conflicts.data?.conflicts) ? conflicts.data.conflicts : [];
  const when = (value?: string | null) =>
    value ? intl.formatDate(value, { dateStyle: "medium", timeStyle: "short" }) : "";
  return (
    <section className="panel stack" aria-label={`${name} sync`}>
      <div>
        <h2>{name} sync</h2>
        <p>
          {counts?.syncEnabled
            ? `Sync is on. Edits made here reach ${name}, and changes in ${name} reach here.`
            : `Sync is off for this installation, so edits stay in DayByDay. An admin turns it on under Variables.`}{" "}
          A record changed in both places is never overwritten. You choose which version to keep.
        </p>
      </div>
      {status.isError && <p role="alert">{message(status.error)}</p>}
      {counts && (
        <dl className="data">
          <div>
            <dt>Waiting to be sent</dt>
            <dd>{counts.pendingPush}</dd>
          </div>
          <div>
            <dt>Waiting to be read</dt>
            <dd>{counts.pendingPull}</dd>
          </div>
          <div>
            <dt>Retrying after a failure</dt>
            <dd>
              {counts.retrying}
              {Number(counts.retrying) > 0 && counts.nextAttemptUtc
                ? ` · next try ${when(counts.nextAttemptUtc)}${counts.lastError ? ` (${counts.lastError})` : ""}`
                : ""}
            </dd>
          </div>
          <div>
            <dt>Sent with a shortened description</dt>
            <dd>{counts.truncated}</dd>
          </div>
          {counts.lastPullUtc && (
            <div>
              <dt>{name} last read</dt>
              <dd>{when(counts.lastPullUtc)}</dd>
            </div>
          )}
        </dl>
      )}
      {(Number(counts?.overLimitTasks) > 0 || Number(counts?.overLimitEvents) > 0) && (
        <p role="status" className="notice">
          Not copied from {name} because you reached your limit:{" "}
          {[
            Number(counts?.overLimitTasks) > 0 &&
              `${counts?.overLimitTasks} ${Number(counts?.overLimitTasks) === 1 ? "task" : "tasks"}`,
            Number(counts?.overLimitEvents) > 0 &&
              `${counts?.overLimitEvents} ${Number(counts?.overLimitEvents) === 1 ? "event" : "events"}`,
          ]
            .filter(Boolean)
            .join(" and ")}
          . Delete some here to make room. The next sync copies them.
        </p>
      )}
      {Number(counts?.truncated) > 0 && (
        <p>
          {name} keeps shorter descriptions than DayByDay. The full text stays here and {name}{" "}
          receives the first part.
        </p>
      )}
      <div className="actions">
        <button
          className="primary"
          disabled={busy}
          onClick={() =>
            void write(
              () => api.syncRun(),
              (run) =>
                setSummary(
                  run.connected
                    ? `Pushed ${run.pushed} · read ${Number(run.created) + Number(run.updated)} changes · ${run.retrying} waiting to retry · ${run.conflicts} in conflict`
                    : `${name} is not connected.`,
                ),
              false,
            )
          }
        >
          <RefreshCw aria-hidden /> Sync now
        </button>
      </div>
      {summary && <p role="status">{summary}</p>}
      {error && <p role="alert">{error}</p>}
      {conflicts.isError && <p role="alert">{message(conflicts.error)}</p>}
      {open.length > 0 && (
        <div className="stack">
          <h3>Changed in both places</h3>
          {open.map((conflict) => (
            <ConflictCard
              key={conflict.kind + conflict.id}
              conflict={conflict}
              name={name}
              busy={busy}
              choose={(keep) =>
                void write(
                  () => api.resolveConflict(conflict.kind, conflict.id, keep),
                  undefined,
                  true,
                )
              }
            />
          ))}
        </div>
      )}
    </section>
  );
}
