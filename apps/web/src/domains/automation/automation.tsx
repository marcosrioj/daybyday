import { useState } from "react";
import { CalendarClock, Copy, FlaskConical, Pause, Play, Pencil } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/vault";
import type { Routine } from "../../shared/types/contracts";
import { ConfirmAction } from "../../shared/ui/controls";
import { ScheduleEditor } from "./schedule-editor";

export { Runs } from "./runs";

const purposes: Record<Routine["kind"], string> = {
  plan: "Counts tasks due by today and checks for overlapping events.",
  review: "Proposes new deadlines. Applying the changes requires approval.",
  weekly: "Creates a note with the weekly summary.",
};

function Template({
  routine,
  onRun,
  edit,
}: {
  routine: Routine;
  onRun: () => void;
  edit: (routine: Routine) => void;
}) {
  const { stamp, zone } = useLocale();
  const { api, busy, write, error } = useWrite();
  const purpose = purposes[routine.kind];
  const next = routine.nextUtc[0];

  function duplicate() {
    edit({
      ...routine,
      id: crypto.randomUUID(),
      name: routine.name.slice(0, 72) + " (2)",
      version: 0,
      paused: true,
    });
  }

  function toggleSchedule() {
    void write(() => api.saveRoutine({ ...routine, paused: !routine.paused }));
  }

  return (
    <section className="panel">
      <div className="between panel-heading">
        <div>
          <h2>{routine.name}</h2>
          <p>{purpose}</p>
        </div>
        <div className="actions">
          <small>v{routine.version}</small>
          {routine.paused ? (
            <span className="badge amber">Paused</span>
          ) : (
            <span className="badge green">Active</span>
          )}
        </div>
      </div>
      <dl className="data schedule">
        <div>
          <dt>Schedule</dt>
          <dd>
            <code>{routine.cron}</code>
          </dd>
        </div>
        <div>
          <dt>Time zone</dt>
          <dd>{routine.zone}</dd>
        </div>
        {!routine.paused && next && (
          <div>
            <dt>Next run{routine.zone !== zone && ` · ${zone}`}</dt>
            <dd>
              <time dateTime={next}>{stamp(next)}</time>
            </dd>
          </div>
        )}
      </dl>
      <div className="between routine-actions">
        <div className="actions">
          <button onClick={() => void write(() => api.run(routine, true), onRun)} disabled={busy}>
            <FlaskConical aria-hidden="true" />
            Simulate
          </button>
          <ConfirmAction
            title="Run now"
            description={<p>{purpose}</p>}
            busy={busy}
            commit={() => void write(() => api.run(routine, false), onRun)}
          />
        </div>
        <div className="actions">
          <button onClick={toggleSchedule} disabled={busy}>
            {routine.paused ? <Play aria-hidden="true" /> : <Pause aria-hidden="true" />}
            {routine.paused ? "Enable" : "Pause"}
          </button>
          <button className="quiet" disabled={busy} onClick={() => edit(routine)}>
            <Pencil aria-hidden="true" />
            Edit
          </button>
          <button className="quiet" disabled={busy} onClick={duplicate}>
            <Copy aria-hidden="true" />
            Duplicate
          </button>
        </div>
      </div>
      {error && <p role="alert">{error}</p>}
    </section>
  );
}

export function Templates({ routines, onRun }: { routines: Routine[]; onRun: () => void }) {
  const [editor, setEditor] = useState<Routine | null>(null);

  return (
    <div className="stack">
      <p className="notice">
        <CalendarClock aria-hidden="true" />
        Simulations use sample data on this computer. Routines wait while the vault is locked.
      </p>
      {routines.map((routine) => (
        <Template routine={routine} onRun={onRun} edit={setEditor} key={routine.id} />
      ))}
      {routines.length === 0 && (
        <p className="panel" role="status">
          No routines available.
        </p>
      )}
      {editor && (
        <ScheduleEditor
          routine={editor}
          purpose={purposes[editor.kind]}
          close={() => setEditor(null)}
        />
      )}
    </div>
  );
}
