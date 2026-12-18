import { ArrowRight, CalendarDays, CalendarPlus, ListChecks, Plus, Workflow } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { DetailLayout } from "../../shared/layout/page-layouts";
import { dayOf } from "../../shared/lib/time";
import type { Routine, Run } from "../../shared/types/contracts";
import { PlannerBlueprint } from "../../shared/ui/planner-blueprint";
import { Status } from "../../shared/ui/controls";
import { createItem, occurrences, tasksForToday } from "./items";
import { Capture, EventRows, Rows, type PlanningProps } from "./rows";

type TodayProps = PlanningProps & {
  routines: Routine[];
  runs: Run[];
  go: (page: "calendar" | "tasks" | "runs" | "settings", backup?: boolean) => void;
  backupAvailable: boolean;
};

function RoutineSummary({
  routines,
  runs,
  today,
  go,
}: Pick<TodayProps, "routines" | "runs" | "today" | "go">) {
  const { zone, time } = useLocale();
  const activity = runs.filter((run) => dayOf(run.scheduledUtc, zone) === today);
  const upcoming = routines
    .filter(
      (routine) =>
        !routine.paused && routine.nextUtc[0] && dayOf(routine.nextUtc[0], zone) === today,
    )
    .sort((a, b) => a.nextUtc[0].localeCompare(b.nextUtc[0]));

  return (
    <section className="panel">
      <h2>
        <Workflow /> Routines
      </h2>
      {activity.map((run) => (
        <div className="row" key={run.id}>
          <time dateTime={run.scheduledUtc}>{time(run.scheduledUtc)}</time>
          <strong>
            {routines.find((routine) => routine.id === run.routineId)?.name ?? "Routine"}
          </strong>
          <Status status={run.status} />
        </div>
      ))}
      {upcoming.map((routine) => (
        <div className="row" key={routine.id}>
          <time dateTime={routine.nextUtc[0]}>{time(routine.nextUtc[0])}</time>
          {routine.name}
        </div>
      ))}
      {!activity.length && !upcoming.length && <p>No routines scheduled today.</p>}
      <button className="inline-link" onClick={() => go("runs")}>
        View runs <ArrowRight />
      </button>
    </section>
  );
}

function Agenda({ items, today, open, go }: Pick<TodayProps, "items" | "today" | "open" | "go">) {
  const { zone, time } = useLocale();
  const events = occurrences(items, today, 1, zone);
  const now = Date.now();
  const next = events.find((event) => event.startUtc && Date.parse(event.startUtc) > now);

  return (
    <section className="panel">
      <h2>
        <CalendarDays />
        Calendar
      </h2>
      {next?.startUtc && (
        <p className="next-event">
          Next at {time(next.startUtc)} · {next.title}
        </p>
      )}
      {events.length ? (
        <EventRows events={events} items={items} open={open} today={today} />
      ) : (
        <p>No events today.</p>
      )}
      <button className="inline-link" onClick={() => go("calendar")}>
        View calendar <ArrowRight />
      </button>
    </section>
  );
}

export function TodayActions({ open, today }: Pick<PlanningProps, "open" | "today">) {
  return (
    <>
      <button onClick={() => open(createItem("event", today))}>
        <CalendarPlus />
        New event
      </button>
      <button className="primary" onClick={() => open(createItem("task", today))}>
        <Plus />
        New task
      </button>
    </>
  );
}

export function Today(props: TodayProps) {
  const { items, today, open, go, backupAvailable } = props;
  const { zone } = useLocale();
  const tasks = tasksForToday(items, today, zone);
  const firstUse = items.length === 0;

  return (
    <DetailLayout
      sidebar={
        <>
          <Agenda {...props} />
          <RoutineSummary {...props} />
        </>
      }
    >
      <section className={firstUse ? "welcome" : "panel"}>
        <div>
          {firstUse ? (
            <>
              <div className="eyebrow">Getting started</div>
              <h2>Plan your first day</h2>
              <p>
                Add a task for today. Open the task to set a time, choose a priority or make it
                repeat.
              </p>
            </>
          ) : (
            <>
              <h2>
                <ListChecks /> Today’s tasks <span className="badge">{tasks.length}</span>
              </h2>
              <p>Includes overdue and high-priority tasks.</p>
            </>
          )}
          <Capture day={today} />
          {firstUse && backupAvailable && (
            <button className="inline-link" onClick={() => go("settings", true)}>
              Check backup folder <ArrowRight />
            </button>
          )}
        </div>
        {firstUse ? (
          <PlannerBlueprint />
        ) : (
          <>
            {tasks.length ? (
              <Rows items={tasks} today={today} open={open} />
            ) : (
              <p>No tasks left for today.</p>
            )}
            <button className="inline-link" onClick={() => go("tasks")}>
              All tasks <ArrowRight />
            </button>
          </>
        )}
      </section>
    </DetailLayout>
  );
}
