import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  CalendarClock,
  Copy,
  FlaskConical,
  Pause,
  Play,
  Pencil,
  Save,
} from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useVault, useWrite } from "../../providers/vault";
import type { Routine, Run } from "../../shared/types/contracts";
import {
  ConfirmAction,
  ContextHint,
  Dialog,
  State,
  Status,
  ZonePicker,
} from "../../shared/ui/controls";
import { ListLayout } from "../../shared/layout/page-layouts";

function purpose(r: Routine) {
  return {
    plan: "Counts tasks due by today and checks for overlapping events.",
    review: "Proposes new deadlines. Applying the changes requires approval.",
    weekly: "Creates a note with the weekly summary.",
  }[r.kind];
}
function EditRoutine({ data, close }: { data: Routine; close: () => void }) {
  const { intl } = useLocale();
  const { api, write, error, busy } = useWrite();
  const [item, setItem] = useState(data);
  const [preview, setPreview] = useState<string[]>([]);
  const [pattern, setPattern] = useState("manual");
  const [at, setAt] = useState("08:00");
  function update(cron: string, zone = item.zone) {
    setItem({ ...item, cron, zone });
    setPreview([]);
  }
  function compose(time: string, repeat: string) {
    setAt(time);
    setPattern(repeat);
    if (repeat === "manual" || !time) return;
    const [h, m] = time.split(":").map(Number);
    update(m + " " + h + " * * " + repeat);
  }
  return (
    <Dialog title="Schedule routine" close={close}>
      <form
        className="stack"
        autoComplete="off"
        onSubmit={(e) => {
          e.preventDefault();
          void write(() => api.saveRoutine(item), close);
        }}
      >
        <label>
          Name
          <input
            value={item.name}
            maxLength={80}
            required
            onChange={(e) => setItem({ ...item, name: e.target.value })}
          />
        </label>
        <p>{purpose(item)}</p>
        <div className="pair">
          <label>
            Repeat
            <select
              value={pattern}
              onChange={(e) => compose(at, e.target.value)}
            >
              <option value="manual">Advanced cron</option>
              <option value="*">Daily</option>
              <option value="1-5">Monday to Friday</option>
              <option value="1">Mondays</option>
              <option value="0">Sundays</option>
            </select>
          </label>
          {pattern === "manual" ? (
            <label>
              Cron
              <input
                value={item.cron}
                maxLength={128}
                required
                onChange={(e) => update(e.target.value)}
              />
            </label>
          ) : (
            <label>
              Time
              <input
                type="time"
                required
                value={at}
                onChange={(e) => compose(e.target.value, pattern)}
              />
            </label>
          )}
        </div>
        <ContextHint>
          Five-field cron. Minute, hour, day, month and day of week.
        </ContextHint>
        <ZonePicker
          zone={item.zone}
          onChange={(zone) => update(item.cron, zone)}
        />
        <button
          type="button"
          onClick={() =>
            void write(
              () => api.preview(item.cron, item.zone),
              setPreview,
              false,
            )
          }
          disabled={busy}
        >
          Preview next five times
        </button>
        <ol>
          {preview.map((iso) => (
            <li key={iso}>
              {intl.formatDate(iso, {
                timeZone: item.zone,
                dateStyle: "medium",
                timeStyle: "long",
              })}
            </li>
          ))}
        </ol>
        {error && <p role="alert">{error}</p>}
        <button className="primary" disabled={busy}>
          <Save />
          Save
        </button>
      </form>
    </Dialog>
  );
}

function Template({
  routine: r,
  onRun,
  edit,
}: {
  routine: Routine;
  onRun: () => void;
  edit: (r: Routine) => void;
}) {
  const { stamp } = useLocale();
  const { api, busy, write } = useWrite();
  return (
    <section className="stack">
      <div className="bar flex-wrap">
        <h2>{r.name}</h2>
        <span>
          {r.paused ? "Paused" : "Active"} · v{r.version}
        </span>
      </div>
      <p>{purpose(r)}</p>
      <p className="hint">
        {r.cron} · {r.zone}
      </p>
      {!r.paused && r.nextUtc[0] && (
        <p className="accent">Next run · {stamp(r.nextUtc[0])}</p>
      )}
      <div className="actions flex-wrap">
        <button
          onClick={() => void write(() => api.run(r, true), onRun)}
          disabled={busy}
        >
          <FlaskConical />
          Simulate
        </button>
        <ConfirmAction
          title="Run now"
          description={<p>{purpose(r)}</p>}
          busy={busy}
          commit={() => void write(() => api.run(r, false), onRun)}
        />
        <button
          onClick={() =>
            void write(() => api.saveRoutine({ ...r, paused: !r.paused }))
          }
          disabled={busy}
        >
          {r.paused ? (
            <>
              <Play />
              Enable
            </>
          ) : (
            <>
              <Pause />
              Pause
            </>
          )}
        </button>
        <button onClick={() => edit(r)}>
          <Pencil />
          Edit
        </button>
        <button
          onClick={() =>
            edit({
              ...r,
              id: crypto.randomUUID(),
              name: r.name.slice(0, 72) + " (2)",
              version: 0,
              paused: true,
            })
          }
        >
          <Copy />
          Duplicate
        </button>
      </div>
    </section>
  );
}
export function Templates({
  routines,
  onRun,
}: {
  routines: Routine[];
  onRun: () => void;
}) {
  const [editor, setEditor] = useState<Routine | null>(null);
  return (
    <div className="stack">
      <p className="notice">
        <CalendarClock />
        Simulations use sample data. No data leaves this computer. Routines wait
        while the vault is locked.
      </p>
      {routines.map((r) => (
        <Template routine={r} onRun={onRun} edit={setEditor} key={r.id} />
      ))}
      {editor && <EditRoutine data={editor} close={() => setEditor(null)} />}
    </div>
  );
}
function Execution({ run, name }: { run: Run; name?: string }) {
  const { stamp } = useLocale();
  const { api, busy, write } = useWrite();
  const approval = run.status === "waiting_for_approval";
  return (
    <section className="stack">
      <div className="bar flex-wrap">
        <h2>{name ?? "Routine"}</h2>
        <Status status={run.status} />
      </div>
      <p>
        {stamp(run.scheduledUtc)}
        {run.finishedUtc && " → " + stamp(run.finishedUtc)}
      </p>
      <div className="summary">{run.summary}</div>
      <small>Run · {run.id}</small>
      {approval && (
        <ContextHint>
          Review deadlines before authorizing. The proposal expires after one
          hour.
        </ContextHint>
      )}
      {approval && (
        <div className="actions flex-wrap">
          <ConfirmAction
            title="Approve"
            description={<div className="summary">{run.summary}</div>}
            busy={busy}
            commit={() => void write(() => api.decide(run, "approve"))}
          />
          <button
            disabled={busy}
            onClick={() => void write(() => api.decide(run, "reject"))}
          >
            Reject
          </button>
        </div>
      )}
      {["queued", "waiting_for_unlock"].includes(run.status) && (
        <button
          disabled={busy}
          onClick={() => void write(() => api.decide(run, "cancel"))}
        >
          Cancel
        </button>
      )}
    </section>
  );
}
export function Runs({ routines }: { routines: Routine[] }) {
  const { api } = useVault();
  const query = useQuery({
    queryKey: ["runs"],
    queryFn: api.runs,
    refetchInterval: 5000,
  });
  const [selected, setSelected] = useState("");
  const [pending, setPending] = useState(false);
  const rows =
    query.data?.filter(
      (r) =>
        (!pending || r.status === "waiting_for_approval") &&
        (!selected || r.routineId === selected),
    ) ?? [];
  return (
    <ListLayout
      filters={
        <>
          <select
            aria-label="Routine"
            value={selected}
            onChange={(e) => setSelected(e.target.value)}
          >
            <option value="">All routines</option>
            {routines.map((r) => (
              <option value={r.id} key={r.id}>
                {r.name}
              </option>
            ))}
          </select>
          <button aria-pressed={pending} onClick={() => setPending(!pending)}>
            Awaiting approval
          </button>
        </>
      }
    >
      <State
        pending={query.isPending}
        error={query.isError}
        retry={query.refetch}
      >
        {rows.map((run) => (
          <Execution
            key={run.id}
            run={run}
            name={routines.find((r) => r.id === run.routineId)?.name}
          />
        ))}
        {!rows.length && (
          <section>No runs. Simulate a routine or change the filters.</section>
        )}
      </State>
    </ListLayout>
  );
}
