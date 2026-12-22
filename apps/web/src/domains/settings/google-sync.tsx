import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import { message } from "../../platform/api";
import type { Schema } from "../../shared/types/contracts";

type Conflict = Schema["SyncConflictDto"];
type Version = Record<string, unknown> | null | undefined;

// The text a record shows in one version. A local record and Google's copy are shaped differently, so each field is
// read from the names either side uses.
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
    ["Deleted here", record.deleted === true ? "Yes" : ""],
    ["Tasks in Google", typeof record.tasks === "number" ? String(record.tasks) : ""],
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

const reasons: Record<string, string> = {
  changed_both_sides: "Changed here and in Google",
  google_task_missing: "Deleted in Google",
  calendar_event_missing: "Deleted in Google",
  google_task_read_only: "Google does not allow edits to this task",
  google_calendar_forbidden: "Google does not allow edits to this event",
  google_tasks_denied: "Google refused the edit",
  invalid_google_task: "Google rejected the edit",
  invalid_calendar_event: "Google rejected the edit",
  google_list_not_empty: "Google still holds tasks in this list",
};

const kinds: Record<string, string> = { event: "Event", task_list: "Task list", task: "Task" };

// A record that Google does not hold is sent again when kept, or deleted here. A deleted list that Google still
// holds tasks in is deleted there too when kept, or brought back here.
function choices(conflict: Conflict, gone: boolean): [string, string] {
  if (conflict.kind === "task_list") return ["Delete it in Google too", "Bring the list back here"];
  return gone
    ? ["Keep it and send it to Google again", "Delete it here too"]
    : ["Keep mine", "Keep Google's"];
}

function ConflictCard({
  conflict,
  busy,
  choose,
}: {
  conflict: Conflict;
  busy: boolean;
  choose: (keep: "mine" | "google") => void;
}) {
  const gone = conflict.google == null;
  const [mine, google] = choices(conflict, gone);
  return (
    <article className="panel stack" aria-label={`Conflict: ${conflict.title}`}>
      <h3>{conflict.title}</h3>
      <p>
        {kinds[conflict.kind] ?? "Task"} · {reasons[conflict.reason] ?? conflict.reason}
      </p>
      <div className="grid">
        <VersionCard heading="Here" value={conflict.local as Version} empty="Not available." />
        <VersionCard
          heading="Google"
          value={conflict.google as Version}
          empty={gone ? "Google no longer has this record, or it could not be read." : ""}
        />
      </div>
      <div className="actions">
        <button disabled={busy} onClick={() => choose("mine")}>
          {mine}
        </button>
        <button disabled={busy} onClick={() => choose("google")}>
          {google}
        </button>
      </div>
    </article>
  );
}

// The optional two-way sync. It shows what waits, what failed and what changed on both sides, and never overwrites a
// record until the owner chooses.
export function GoogleSync() {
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
    <section className="panel stack" aria-label="Google sync">
      <div>
        <h2>Google sync</h2>
        <p>
          {counts?.syncEnabled
            ? "Sync is on. Edits made here reach Google, and changes in Google reach here."
            : "Sync is off, so edits stay in DayByDay. Turn it on in the server settings to send edits to Google and read changes back."}{" "}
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
              <dt>Google last read</dt>
              <dd>{when(counts.lastPullUtc)}</dd>
            </div>
          )}
        </dl>
      )}
      {(Number(counts?.overLimitTasks) > 0 || Number(counts?.overLimitEvents) > 0) && (
        <p role="status" className="notice">
          Not copied from Google because you reached your limit:{" "}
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
          Google keeps 8,192 characters of a description. The full text stays here and Google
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
                    ? `Pushed ${run.pushed} · read ${run.created + run.updated} changes · ${run.retrying} waiting to retry · ${run.conflicts} in conflict`
                    : "Google is not connected.",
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
