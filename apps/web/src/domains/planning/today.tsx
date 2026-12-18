import { ArrowRight, CalendarPlus, ListChecks, Plus, Workflow } from "lucide-react";
import { useSession } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import { DetailLayout } from "../../shared/layout/page-layouts";
import { dayOf } from "../../shared/lib/time";
import type { Routine, Run } from "../../shared/types/contracts";
import { PlannerBlueprint } from "../../shared/ui/planner-blueprint";
import { Status } from "../../shared/ui/controls";
import { createItem, tasksForToday } from "./items";
import { TaskContent } from "./google-tasks";
import { newEvent } from "./calendar";
import { Agenda, FutureTasks, Overview } from "./dashboard";
import { taskPeriods, type PlanningTarget } from "./outlook";
import { useCalendar } from "./google-calendar";
import { Capture, Rows, type PlanningProps } from "./rows";

export type TodayProps = PlanningProps & {
  routines: Routine[];
  runs: Run[];
  routineError: boolean;
  go: (page: "calendar" | "tasks" | "runs", target?: PlanningTarget) => void;
};

function RoutineSummary({
  routines,
  routineError,
  runs,
  today,
  go,
}: Pick<TodayProps, "routines" | "runs" | "today" | "go" | "routineError">) {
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
      {routineError && <p role="alert">Some routine information is unavailable.</p>}
      {!routineError && !activity.length && !upcoming.length && <p>No routines scheduled today.</p>}
      <button className="inline-link" onClick={() => go("runs")}>
        View runs <ArrowRight />
      </button>
    </section>
  );
}

export function TodayActions({
  open,
  today,
  lists,
}: Pick<PlanningProps, "open" | "today" | "lists">) {
  const calendar = useCalendar(today, 30);
  const { session } = useSession();
  if (!session.connected) return null;
  return (
    <>
      <button
        disabled={!calendar.data?.connected || calendar.isError}
        onClick={() => open(newEvent(today))}
      >
        <CalendarPlus />
        New event
      </button>
      <button
        className="primary"
        disabled={!lists.length}
        onClick={() => open(createItem(lists[0], today))}
      >
        <Plus />
        New task
      </button>
    </>
  );
}

export function Today(props: TodayProps) {
  const { items, today, open, go } = props;
  const { session } = useSession();
  const calendar = useCalendar(today, 30);
  const tasks = tasksForToday(items, today);
  const periods = taskPeriods(
    items.filter((item) => !item.completed),
    today,
  );
  const firstUse = items.length === 0 && !!props.lists.length;
  if (!session.connected) {
    return (
      <div className="stack">
        <section className="welcome">
          <div className="stack">
            <div>
              <div className="eyebrow">Getting started</div>
              <h2>Plan your day with Google</h2>
              <p>
                Connect Google Tasks and Calendar to see your lists and events here. You can explore
                routines and the activity log now.
              </p>
            </div>
            <div className="actions">
              <button className="primary" onClick={props.connect}>
                Open Google settings <ArrowRight />
              </button>
            </div>
          </div>
          <PlannerBlueprint />
        </section>
        <RoutineSummary {...props} />
      </div>
    );
  }

  return (
    <div className="stack dashboard">
      <Overview {...props} calendar={calendar} periods={periods} />
      <DetailLayout
        sidebar={
          <>
            <Agenda key={today} {...props} calendar={calendar} />
            {firstUse && <RoutineSummary {...props} />}
          </>
        }
      >
        <section className={firstUse ? "welcome" : "panel"}>
          <TaskContent connect={props.connect}>
            <div>
              {firstUse ? (
                <>
                  <div className="eyebrow">Getting started</div>
                  <h2>Plan your first day</h2>
                  <p>
                    Add a task in Google Tasks for today. Open the task to adjust its schedule or
                    block time on your calendar.
                  </p>
                </>
              ) : (
                <>
                  <h2>
                    <ListChecks /> Today & overdue <span className="badge">{tasks.length}</span>
                  </h2>
                  <p>Open tasks scheduled or due by today.</p>
                </>
              )}
              {props.lists.length > 0 && <Capture day={today} list={props.lists[0]} />}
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
          </TaskContent>
        </section>
        {props.lists.length > 0 && !firstUse && (
          <FutureTasks {...props} items={periods.find((p) => p.key === "future")!.items} />
        )}
        {!firstUse && <RoutineSummary {...props} />}
      </DetailLayout>
    </div>
  );
}
