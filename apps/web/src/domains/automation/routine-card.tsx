import { Copy, FlaskConical, Pause, Play, Pencil } from "lucide-react";
import { useState } from "react";
import { useRoute } from "../../shared/lib/route";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import type { Routine } from "../../shared/types/contracts";
import { RowCheck } from "../../shared/ui/selection";
import { Dialog } from "../../shared/ui/controls";
import { scheduleLabel } from "./schedule";

export const purposes: Record<Routine["kind"], string> = {
  plan: "Counts tasks due by today, including overdue tasks.",
  review: "Counts overdue Google Tasks without changing due dates.",
  weekly: "Saves a weekly task summary in Runs.",
};

export function RoutineCard({
  routine,
  checked,
  toggle,
}: {
  checked: boolean;
  toggle: () => void;
  routine: Routine;
}) {
  const { stamp, zone } = useLocale();
  const { navigate } = useRoute();
  const purpose = purposes[routine.kind];
  const next = routine.nextUtc[0];

  return (
    <section className="panel routine-card" data-selected={checked || undefined}>
      <div className="between panel-heading">
        <div className="routine-title">
          <RowCheck label={"Select " + routine.name} checked={checked} onChange={toggle} />
          <div>
            <h2>{routine.name}</h2>
            <p>{purpose}</p>
          </div>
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
          <dd>{scheduleLabel(routine.cron) || <code>{routine.cron}</code>}</dd>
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
          <button onClick={() => navigate(["simulate", routine.id])}>
            <FlaskConical aria-hidden="true" />
            Simulate
          </button>
          <button className="primary" onClick={() => navigate(["run", routine.id])}>
            Run now
          </button>
        </div>
        <div className="actions">
          <button onClick={() => navigate([routine.paused ? "enable" : "pause", routine.id])}>
            {routine.paused ? <Play aria-hidden="true" /> : <Pause aria-hidden="true" />}
            {routine.paused ? "Enable" : "Pause"}
          </button>
          <button className="quiet" onClick={() => navigate(["edit", routine.id])}>
            <Pencil aria-hidden="true" />
            Edit
          </button>
          <button className="quiet" onClick={() => navigate(["duplicate", routine.id])}>
            <Copy aria-hidden="true" />
            Duplicate
          </button>
        </div>
      </div>
    </section>
  );
}

const titles = new Map([
  ["enable", "Enable schedule"],
  ["pause", "Pause schedule"],
  ["simulate", "Simulate"],
  ["run", "Run now"],
]);

export function RoutineAction({
  routine,
  action,
  onRun,
  close,
}: {
  routine: Routine;
  action: string;
  onRun: () => void;
  close: () => void;
}) {
  const { api, busy, write, error } = useWrite();
  const [reviewed] = useState(routine);
  const scheduling = action === "enable" || action === "pause";
  const changed =
    reviewed.version !== routine.version || (scheduling && routine.paused === (action === "pause"));
  function submit() {
    if (changed) return;
    if (scheduling)
      void write(() => api.saveRoutine({ ...reviewed, paused: action === "pause" }), close);
    else
      void write(
        () => api.run(reviewed, action === "simulate"),
        () => {
          close();
          onRun();
        },
      );
  }
  return (
    <Dialog title={titles.get(action)!} close={close}>
      <div className="stack">
        <h3>{reviewed.name}</h3>
        <p>{purposes[reviewed.kind]}</p>
        {scheduling ? (
          <p>Queued runs from earlier versions will be cancelled.</p>
        ) : (
          <p>
            {action === "simulate"
              ? "Use sample data and save the result in Runs."
              : "Use your Google Tasks and save the result in Runs."}
          </p>
        )}
        {changed && <p role="alert">This schedule has changed. Review it before continuing.</p>}
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          <button data-focus onClick={close}>
            Back
          </button>
          <button className="primary" disabled={busy || changed} onClick={submit}>
            Confirm
          </button>
        </div>
      </div>
    </Dialog>
  );
}
