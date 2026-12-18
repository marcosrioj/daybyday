import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale } from "../../providers/preferences";
import { useVault, useWrite } from "../../providers/vault";
import { ListLayout } from "../../shared/layout/page-layouts";
import type { Routine, Run } from "../../shared/types/contracts";
import { ConfirmAction, ContextHint, SearchField, State, Status } from "../../shared/ui/controls";

function Execution({ run, name }: { run: Run; name?: string }) {
  const { stamp } = useLocale();
  const { api, busy, write, error } = useWrite();

  return (
    <li>
      <time dateTime={run.scheduledUtc}>{stamp(run.scheduledUtc)}</time>
      <section>
        <div className="between">
          <h2>{name ?? "Routine"}</h2>
          <Status status={run.status} />
        </div>
        {run.summary && <p className="summary">{run.summary}</p>}
        <small>
          Run · {run.id}
          {run.finishedUtc && (
            <>
              {" "}
              · Finished <time dateTime={run.finishedUtc}>{stamp(run.finishedUtc)}</time>
            </>
          )}
        </small>
        {run.status === "waiting_for_approval" && (
          <>
            <ContextHint>
              Review deadlines before authorizing. The proposal expires after one hour.
            </ContextHint>
            <div className="actions mt-3">
              <ConfirmAction
                title="Approve"
                description={<div className="summary">{run.summary}</div>}
                busy={busy}
                commit={() => void write(() => api.decide(run, "approve"))}
              />
              <button disabled={busy} onClick={() => void write(() => api.decide(run, "reject"))}>
                Reject
              </button>
            </div>
          </>
        )}
        {["queued", "waiting_for_unlock"].includes(run.status) && (
          <div className="actions mt-3">
            <button disabled={busy} onClick={() => void write(() => api.decide(run, "cancel"))}>
              Cancel
            </button>
          </div>
        )}
        {error && <p role="alert">{error}</p>}
      </section>
    </li>
  );
}

export function Runs({ routines }: { routines: Routine[] }) {
  const { api } = useVault();
  const query = useQuery({
    queryKey: ["runs"],
    queryFn: api.runs,
    refetchInterval: 5000,
  });
  const [routineId, setRoutineId] = useState("");
  const [approvalOnly, setApprovalOnly] = useState(false);
  const [search, setSearch] = useState("");

  const names = new Map(routines.map((routine) => [routine.id, routine.name]));
  const term = search.trim().toLowerCase();
  const filterCount = [term, routineId, approvalOnly].filter(Boolean).length;

  function clearFilters() {
    setSearch("");
    setRoutineId("");
    setApprovalOnly(false);
  }

  const rows = (query.data ?? []).filter((run) => {
    if (approvalOnly && run.status !== "waiting_for_approval") return false;
    if (routineId && run.routineId !== routineId) return false;
    if (!term) return true;
    return [run.id, run.summary, names.get(run.routineId)].some((field) =>
      field?.toLowerCase().includes(term),
    );
  });

  return (
    <ListLayout
      filters={
        <>
          <SearchField
            label="Filter runs"
            value={search}
            onChange={setSearch}
            placeholder="Routine, summary or run ID…"
          />
          <select
            aria-label="Routine"
            value={routineId}
            onChange={(event) => setRoutineId(event.target.value)}
          >
            <option value="">All routines</option>
            {routines.map((routine) => (
              <option value={routine.id} key={routine.id}>
                {routine.name}
              </option>
            ))}
          </select>
          <button aria-pressed={approvalOnly} onClick={() => setApprovalOnly(!approvalOnly)}>
            Awaiting approval
          </button>
          {filterCount > 0 && <button onClick={clearFilters}>Clear ({filterCount})</button>}
        </>
      }
    >
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        <div className="panel">
          {rows.length > 0 ? (
            <ol className="timeline" aria-label="Run history">
              {rows.map((run) => (
                <Execution key={run.id} run={run} name={names.get(run.routineId)} />
              ))}
            </ol>
          ) : (
            <p role="status">
              {query.data?.length
                ? "No runs match these filters."
                : "No runs yet. Simulate a routine to see the result here."}
            </p>
          )}
        </div>
      </State>
    </ListLayout>
  );
}
