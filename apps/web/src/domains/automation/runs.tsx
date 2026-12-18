import { SearchSelect } from "../../shared/ui/search-select";
import {
  ListFilters,
  ListFilterField,
  ListTable,
  ListPagination,
  ListResultSummary,
  ListRow,
  useListPage,
} from "../../shared/ui/list-controls";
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
    <ListRow
      selected={checked}
      cells={[
        <div className="list-identity">
          {run.status === "queued" && (
            <RowCheck label={"Select run " + run.id} checked={checked} onChange={toggle} />
          )}
          <div>
            <strong>{name ?? "Routine"}</strong>
            <small>Run · {run.id}</small>
          </div>
        </div>,
        <div>
          <time dateTime={run.scheduledUtc}>{stamp(run.scheduledUtc)}</time>
          {run.finishedUtc && (
            <small>
              Finished <time dateTime={run.finishedUtc}>{stamp(run.finishedUtc)}</time>
            </small>
          )}
        </div>,
        <Status status={run.status} />,
        <span className="summary">{run.summary || "—"}</span>,
        run.status === "queued" ? (
          <button onClick={() => navigate(["cancel", run.id])}>Cancel</button>
        ) : (
          "—"
        ),
      ]}
    />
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
  const [statusFilter, setStatusFilter] = useState("");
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

  const status = action === "failures" ? "failures" : statusFilter;
  function setStatus(next: string) {
    if (next === "failures") {
      navigate(["failures"]);
      return;
    }
    setStatusFilter(next);
    if (action === "failures") navigate([]);
  }

  const names = new Map(routines.map((routine) => [routine.id, routine.name]));
  const term = search.trim().toLowerCase();
  const filterCount = [routineId, status, oldestFirst].filter(Boolean).length;

  function clearFilters() {
    setSearch("");
    setRoutineId("");
    setStatus("");
    setOldestFirst(false);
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
  const scope = JSON.stringify([search, status, routineId, oldestFirst]);
  const page = useListPage(rows, scope);
  const selection = useRowSelection(
    query.isError ? [] : page.rows.filter((row) => row.status === "queued"),
    scope + page.page,
    (row) => row.id,
  );

  return (
    <ListLayout
      filters={
        <ListFilters
          query={search}
          count={filterCount}
          fetching={query.isFetching}
          clear={clearFilters}
          search={
            <SearchField
              label="Filter runs"
              value={search}
              onChange={setSearch}
              placeholder="Routine, summary or run ID…"
            />
          }
        >
          <SearchSelect
            label="Routine"
            description="Limit results to one routine."
            value={routineId}
            options={routines.map((routine) => ({ value: routine.id, label: routine.name }))}
            onChange={setRoutineId}
            placeholder="All routines"
            clearLabel="All routines"
          />
          <ListFilterField label="Run status">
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
          </ListFilterField>
          <ListFilterField label="Sort runs">
            <select
              aria-label="Sort runs"
              value={oldestFirst ? "oldest" : "newest"}
              onChange={(event) => setOldestFirst(event.target.value === "oldest")}
            >
              <option value="newest">Newest first</option>
              <option value="oldest">Oldest first</option>
            </select>
          </ListFilterField>
          <button
            aria-pressed={status === "failures"}
            onClick={() => setStatus(status === "failures" ? "" : "failures")}
          >
            Failures
          </button>
        </ListFilters>
      }
    >
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        <section className="panel list-results" ref={page.target} tabIndex={-1}>
          <ListResultSummary
            items={[
              {
                label: status === "failures" ? "Failed or uncertain" : "Recent runs",
                value: rows.length + " of " + (query.data?.length ?? 0),
                description: "Matches among the 100 most recent runs.",
              },
              { label: "Queued", value: rows.filter((row) => row.status === "queued").length },
            ]}
          />
          <SelectionBar selection={selection} label="Select queued runs">
            <button className="danger" onClick={() => setCancelling(selection.selected)}>
              Cancel selected
            </button>
          </SelectionBar>
          {rows.length > 0 ? (
            <ListTable
              label="Run history"
              columns={["Routine", "Scheduled", "Status", "Result", "Actions"]}
              className="run-table"
            >
              {page.rows.map((run) => (
                <Execution
                  key={run.id}
                  run={run}
                  name={names.get(run.routineId)}
                  checked={selection.has(run)}
                  toggle={() => selection.toggle(run)}
                />
              ))}
            </ListTable>
          ) : (
            <p role="status">
              {query.data?.length
                ? "No runs match these filters."
                : "No runs yet. Simulate a routine to see the result here."}
            </p>
          )}
          <ListPagination page={page.page} pages={page.pages} change={page.change} />
        </section>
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
