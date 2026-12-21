import {
  ArrowRight,
  CalendarRange,
  CircleAlert,
  ListChecks,
  ArrowUpRight,
  CalendarClock,
} from "lucide-react";
import { Hint } from "../../shared/ui/controls";
import type { TodayProps } from "./today";
import { actionDate } from "./items";
import { Capture } from "./rows";
import { TaskContent } from "./google-tasks";
import type { useCalendar } from "./google-calendar";
import { type taskPeriods, upcomingEvents, type TaskPeriod } from "./outlook";

type Props = TodayProps & { calendar: ReturnType<typeof useCalendar> };

function taskStatus(remaining: number | null, pending: boolean, overdue: boolean) {
  if (remaining === null) return pending ? "Checking tasks" : "Tasks unavailable";
  if (overdue) return "Needs attention";
  return remaining ? "On track" : "Up to date";
}

export function Overview({
  items,
  today,
  calendar,
  go,
  lists,
  periods,
  connect,
  tasksPending,
  checkingSchedules,
}: Props & { periods: ReturnType<typeof taskPeriods> }) {
  const count = (period: TaskPeriod) =>
    lists.length ? periods.find((filter) => filter.key === period)!.items.length : null;
  const total = items.filter((item) => actionDate(item) === today).length;
  const remaining = count("today");
  const overdue = count("overdue");
  const done = total - (remaining ?? 0);
  const events =
    calendar.isSuccess && calendar.data.connected
      ? upcomingEvents(calendar.data.events, today, Date.now())
      : null;
  const attention = !!overdue;
  const quickStart = !checkingSchedules && !!lists.length && !items.length && !events?.length;
  const readouts = [
    {
      label: "Tasks today",
      value: remaining,
      pending: tasksPending,
      text: total ? done + " of " + total + " done" : "Scheduled or due",
      icon: ListChecks,
      action: () => go({ period: "today" }),
    },
    {
      label: "Overdue",
      value: overdue,
      pending: tasksPending,
      text: "Open tasks from earlier dates",
      icon: CircleAlert,
      urgent: attention,
      action: () => go({ period: "overdue" }),
    },
    {
      label: "Next 7 days",
      value: checkingSchedules ? null : count("next"),
      pending: tasksPending || checkingSchedules,
      text: "Tasks starting tomorrow",
      icon: CalendarRange,
      action: () => go({ period: "next" }),
    },
    {
      label: "Upcoming",
      value: events?.length ?? null,
      pending: calendar.isPending,
      text: "Events in the next 30 days",
      icon: CalendarClock,
      action: () => go({ upcoming: true }),
    },
  ];
  return (
    <section className="overview panel" aria-label="Planning overview">
      {quickStart ? (
        <div className="between">
          <h2>
            <ListChecks /> Quick add for today
          </h2>
          <button className="inline-link" onClick={() => go({ tasks: true })}>
            All tasks <ArrowRight />
          </button>
        </div>
      ) : (
        <>
          <div className="readout-list">
            {readouts.map(({ label, value, pending, text, icon: Icon, urgent, action }) => (
              <button
                className="readout"
                key={label}
                data-urgent={urgent || undefined}
                onClick={action}
                disabled={value === null}
              >
                <span className="metric-label">
                  <Icon aria-hidden /> {label}
                  <ArrowUpRight className="metric-link" aria-hidden />
                </span>
                <strong>{value ?? "—"}</strong>
                <small>{value === null ? (pending ? "Loading…" : "Unavailable") : text}</small>
              </button>
            ))}
          </div>
          <div className="focus-summary">
            <span className={"badge " + (remaining === null ? "" : attention ? "amber" : "green")}>
              {attention ? <CircleAlert aria-hidden /> : <ListChecks aria-hidden />}
              {taskStatus(remaining, tasksPending, attention)}
            </span>
            <div className="day-completion">
              Completed <strong>{remaining === null ? "—" : done}</strong>
              <progress
                className="day-progress"
                aria-label="Tasks completed for today"
                max={total || 1}
                value={done}
              />
              <Hint label="task progress">
                {attention
                  ? "Start with overdue tasks, then review today’s schedule."
                  : "Tasks are grouped by the earlier of their scheduled date and deadline."}
              </Hint>
            </div>
            <button
              className="inline-link"
              disabled={remaining === null}
              title="Open tasks to schedule"
              onClick={() => go({ period: "undated" })}
            >
              No date <strong>{count("undated") ?? "—"}</strong>
              <ArrowUpRight aria-hidden />
            </button>
            <button
              className="inline-link"
              onClick={() => go({ period: attention ? "overdue" : "today" })}
              disabled={remaining === null}
            >
              {attention ? "Review overdue" : "Review today"} <ArrowRight />
            </button>
          </div>
        </>
      )}
      <TaskContent connect={connect}>
        {lists.length > 0 && <Capture day={today} list={lists[0]} />}
      </TaskContent>
    </section>
  );
}
