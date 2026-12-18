import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import { useReviewRoute, useRoute } from "../../shared/lib/route";
import { ListLayout } from "../../shared/layout/page-layouts";
import type { Routine, Run } from "../../shared/types/contracts";
import { SearchField, State, Status } from "../../shared/ui/controls";
import { BatchDialog } from "../../shared/ui/batch-dialog";
import { RowCheck, SelectionBar, useRowSelection } from "../../shared/ui/selection";

function Execution({
  run,
  name,
  checked,
  toggle,
}: {
  run: Run;
  name?: string;
  checked: boolean;
  toggle: () => void;
}) {
  const { stamp } = useLocale();
  const { navigate } = useRoute();

  return (
    <li data-selected={checked || undefined}>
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
        {run.status === "queued" && (
          <div className="actions mt-3">
            <RowCheck label={"Select run " + run.id} checked={checked} onChange={toggle} />
            <button onClick={() => navigate(["cancel", run.id])}>Cancel</button>
          </div>
        )}
      </section>
    </li>
  );
}

export function Runs({ routines }: { routines: Routine[] }) {
  const { api } = useSession();
  const query = useQuery({
    queryKey: ["runs"],
    queryFn: api.runs,
    refetchInterval: 5000,
  });
  const [routineId, setRoutineId] = useState("");
  const [status, setStatus] = useState("");
  const [oldestFirst, setOldestFirst] = useState(false);
  const [search, setSearch] = useState("");
  const {
    path: [action, id],
    navigate,
  } = useRoute();
  const [batch, setCancelling] = useReviewRoute<Run[]>("cancel");
  const single = action === "cancel" ? query.data?.find((row) => row.id === id) : undefined;
  const cancelling = single ? [single] : batch;
  const { stamp } = useLocale();

  const names = new Map(routines.map((routine) => [routine.id, routine.name]));
  const term = search.trim().toLowerCase();
  const filterCount = [term, routineId, status].filter(Boolean).length;

  function clearFilters() {
    setSearch("");
    setRoutineId("");
    setStatus("");
  }

  const rows = (query.data ?? []).filter((run) => {
    if (status === "failures") {
      if (!["failed", "outcome_unknown"].includes(run.status)) return false;
    } else if (status && run.status !== status) return false;
    if (routineId && run.routineId !== routineId) return false;
    if (!term) return true;
    return [run.id, run.summary, names.get(run.routineId)].some((field) =>
      field?.toLowerCase().includes(term),
    );
  });
  if (oldestFirst) rows.reverse();
  const selection = useRowSelection(
    query.isError ? [] : rows.filter((row) => row.status === "queued"),
    JSON.stringify([search, status, routineId]),
    (row) => row.id,
  );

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
          <select
            aria-label="Run status"
            value={status}
            onChange={(event) => setStatus(event.target.value)}
          >
            <option value="">All statuses</option>
            <option value="queued">Queued</option>
            <option value="completed">Completed</option>
            <option value="cancelled">Cancelled</option>
            <option value="failures">Failed or uncertain</option>
          </select>
          <button
            aria-pressed={status === "failures"}
            onClick={() => setStatus(status === "failures" ? "" : "failures")}
          >
            Failures
          </button>
          {filterCount > 0 && <button onClick={clearFilters}>Clear ({filterCount})</button>}
        </>
      }
    >
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        <div className="panel">
          <div className="between run-order">
            <small role="status">
              {rows.length} of {query.data?.length ?? 0} recent runs
            </small>
            <select
              aria-label="Sort runs"
              value={oldestFirst ? "oldest" : "newest"}
              onChange={(event) => setOldestFirst(event.target.value === "oldest")}
            >
              <option value="newest">Newest first</option>
              <option value="oldest">Oldest first</option>
            </select>
          </div>
          <SelectionBar selection={selection} label="Select queued runs">
            <button className="danger" onClick={() => setCancelling(selection.selected)}>
              Cancel selected
            </button>
          </SelectionBar>
          {rows.length > 0 ? (
            <ol className="timeline" aria-label="Run history">
              {rows.map((run) => (
                <Execution
                  key={run.id}
                  run={run}
                  name={names.get(run.routineId)}
                  checked={selection.has(run)}
                  toggle={() => selection.toggle(run)}
                />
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
      {cancelling && (
        <BatchDialog
          title={single ? "Cancel queued run?" : "Cancel queued runs?"}
          action={single ? "Cancel run" : "Cancel runs"}
          rows={cancelling}
          describe={(row) =>
            (names.get(row.routineId) ?? "Routine") +
            " · " +
            stamp(row.scheduledUtc) +
            " · " +
            row.id
          }
          apply={(api, row) => api.cancel(row)}
          changed={
            single ? single.status !== "queued" : cancelling.some((row) => !selection.has(row))
          }
          close={(submitted) => {
            if (single) navigate([], true);
            else setCancelling(undefined);
            if (submitted) selection.clear();
          }}
        >
          <p>Only queued runs can be cancelled. Future schedules will stay active.</p>
        </BatchDialog>
      )}
    </ListLayout>
  );
}
