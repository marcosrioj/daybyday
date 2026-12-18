import { useState } from "react";
import { CalendarClock, Pause, Play } from "lucide-react";
import { useReviewRoute, useRoute } from "../../shared/lib/route";
import { ListLayout } from "../../shared/layout/page-layouts";
import type { Routine } from "../../shared/types/contracts";
import { BatchDialog } from "../../shared/ui/batch-dialog";
import { SearchField } from "../../shared/ui/controls";
import { SelectionBar, useRowSelection } from "../../shared/ui/selection";
import { RoutineCard, purposes, RoutineAction } from "./routine-card";
import { byName, bySchedule, scheduleLabel } from "./schedule";
import { ScheduleEditor } from "./schedule-editor";

type ScheduleChange = { paused: boolean; rows: Routine[] };

export function Templates({ routines, onRun }: { routines: Routine[]; onRun: () => void }) {
  const {
    path: [action, id],
    navigate,
  } = useRoute();
  const target = routines.find((row) => row.id === id);
  const close = () => navigate([], true);
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState("");
  const [order, setOrder] = useState("next");
  const [change, setChange] = useReviewRoute<ScheduleChange>("schedules");
  const term = search.trim().toLowerCase();
  const rows = routines
    .filter((row) => {
      if (status && row.paused !== (status === "paused")) return false;
      return (
        !term ||
        [row.name, row.zone, row.cron, scheduleLabel(row.cron), purposes[row.kind]].some((value) =>
          value.toLowerCase().includes(term),
        )
      );
    })
    .sort(order === "next" ? bySchedule : byName);
  const selection = useRowSelection(
    rows,
    JSON.stringify([search, status]),
    (row) => row.id + ":" + row.version,
  );
  const active = selection.selected.filter((row) => !row.paused);
  const paused = selection.selected.filter((row) => row.paused);
  return (
    <ListLayout
      filters={
        <>
          <SearchField
            label="Filter routines"
            placeholder="Name, schedule or time zone…"
            value={search}
            onChange={setSearch}
          />
          <select
            aria-label="Routine status"
            value={status}
            onChange={(e) => setStatus(e.target.value)}
          >
            <option value="">All routines</option>
            <option value="active">Active</option>
            <option value="paused">Paused</option>
          </select>
          <select
            aria-label="Sort routines"
            value={order}
            onChange={(e) => setOrder(e.target.value)}
          >
            <option value="next">Next run first</option>
            <option value="name">Name A–Z</option>
          </select>
          {(search || status) && (
            <button
              onClick={() => {
                setSearch("");
                setStatus("");
              }}
            >
              Clear filters
            </button>
          )}
        </>
      }
    >
      <p className="notice">
        <CalendarClock aria-hidden="true" />
        Simulations use sample data. Live runs count Google Tasks without changing them.
      </p>
      <SelectionBar selection={selection} label="Select visible routines">
        {!!active.length && (
          <button onClick={() => setChange({ paused: true, rows: active }, "pause")}>
            <Pause aria-hidden />
            Pause ({active.length})
          </button>
        )}
        {!!paused.length && (
          <button onClick={() => setChange({ paused: false, rows: paused }, "enable")}>
            <Play aria-hidden />
            Enable ({paused.length})
          </button>
        )}
      </SelectionBar>
      {rows.map((routine) => (
        <RoutineCard
          key={routine.id}
          routine={routine}
          checked={selection.has(routine)}
          toggle={() => selection.toggle(routine)}
        />
      ))}
      {!rows.length && (
        <p className="panel" role="status">
          {routines.length ? "No routines match these filters." : "No routines available."}
        </p>
      )}
      {change && (
        <BatchDialog
          title={change.paused ? "Pause schedules?" : "Enable schedules?"}
          action={change.paused ? "Pause" : "Enable"}
          rows={change.rows}
          describe={(row) => row.name}
          apply={(api, row) => api.saveRoutine({ ...row, paused: change.paused })}
          changed={change.rows.some((row) => !selection.has(row))}
          close={(submitted) => {
            setChange(undefined);
            if (submitted) selection.clear();
          }}
        >
          <p>
            {change.paused
              ? "Active schedules will stop."
              : "Paused schedules will run automatically using Google Tasks."}{" "}
            Queued runs from earlier versions will be cancelled.
          </p>
        </BatchDialog>
      )}
      {target && (action === "edit" || action === "duplicate") && (
        <ScheduleEditor
          key={action + target.id}
          duplicate={action === "duplicate"}
          routine={target}
          purpose={purposes[target.kind]}
          close={close}
        />
      )}
      {target && ["run", "simulate", "enable", "pause"].includes(action) && (
        <RoutineAction
          key={action + target.id}
          action={action}
          routine={target}
          onRun={onRun}
          close={close}
        />
      )}
    </ListLayout>
  );
}
