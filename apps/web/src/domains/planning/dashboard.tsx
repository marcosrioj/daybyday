import { useRoute } from "../../shared/lib/route";
import {
  ArrowRight,
  CalendarDays,
  CalendarRange,
  CircleAlert,
  ListChecks,
  ArrowUpRight,
  CalendarClock,
} from "lucide-react";
import { Hint } from "../../shared/ui/controls";
import { useLocale } from "../../providers/preferences";
import { shift, when } from "../../shared/lib/time";
import type { TodayProps } from "./today";
import { actionDate, byDate } from "./items";
import { Capture, EventRows, Rows } from "./rows";
import { TaskContent, TaskRepeatHint, TaskSchedules } from "./google-tasks";
import { Paged } from "./results";
import { tasksOnDay } from "./week-board";
import { CalendarContent, type useCalendar } from "./google-calendar";
import {
  conflictingIds,
  daysWithEvents,
  type taskPeriods,
  upcomingEvents,
  type TaskPeriod,
} from "./outlook";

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
      action: () => go("tasks", { period: "today" }),
    },
    {
      label: "Overdue",
      value: overdue,
      pending: tasksPending,
      text: "Open tasks from earlier dates",
      icon: CircleAlert,
      urgent: attention,
      action: () => go("tasks", { period: "overdue" }),
    },
    {
      label: "Next 7 days",
      value: checkingSchedules ? null : count("next"),
      pending: tasksPending || checkingSchedules,
      text: "Tasks starting tomorrow",
      icon: CalendarRange,
      action: () => go("tasks", { period: "next" }),
    },
    {
      label: "Upcoming",
      value: events?.length ?? null,
      pending: calendar.isPending,
      text: "Events in the next 30 days",
      icon: CalendarClock,
      action: () => go("calendar", { upcoming: true }),
    },
  ];
  return (
    <section className="overview panel" aria-label="Planning overview">
      {quickStart ? (
        <div className="between">
          <h2>
            <ListChecks /> Quick add for today
          </h2>
          <button className="inline-link" onClick={() => go("tasks")}>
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
              onClick={() => go("tasks", { period: "undated" })}
            >
              No date <strong>{count("undated") ?? "—"}</strong>
              <ArrowUpRight aria-hidden />
            </button>
            <button
              className="inline-link"
              onClick={() => go("tasks", { period: attention ? "overdue" : "today" })}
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

export function FutureTasks({
  items,
  today,
  open,
  go,
  checkingSchedules,
}: Pick<TodayProps, "items" | "today" | "open" | "go" | "checkingSchedules">) {
  return (
    <section className="panel" aria-label="Future tasks">
      <div className="between">
        <h2>
          <CalendarRange /> Future tasks{" "}
          <span className="badge">{checkingSchedules ? "…" : items.length}</span>
        </h2>
        <button className="inline-link" onClick={() => go("tasks", { period: "future" })}>
          View all <ArrowRight />
        </button>
      </div>
      {items.length ? (
        <Rows items={items.toSorted(byDate).slice(0, 3)} today={today} open={open} />
      ) : checkingSchedules ? null : (
        <p>No open tasks with a next action after today.</p>
      )}
      <TaskSchedules />
      <TaskRepeatHint />
    </section>
  );
}

// The board and the agenda share one selection kept in the route, so links and Back restore it.
export function useAgendaDay(today: string) {
  const { path, navigate } = useRoute();
  const last = shift(today, 6);
  const target = path[0] === "agenda" ? path[1] : today;
  const day = target === "upcoming" ? "" : target >= today && target <= last ? target : today;
  const setDay = (value: string) =>
    navigate(value === today ? [] : ["agenda", value || "upcoming"]);
  return { day, setDay };
}

export function Agenda({
  items,
  today,
  open,
  go,
  calendar,
  day,
  setDay,
}: Props & ReturnType<typeof useAgendaDay>) {
  const { zone, date } = useLocale();
  const events = calendar.data?.events ?? [];
  const selected = day ? daysWithEvents(events, day, 1, zone)[0] : undefined;
  const conflicts = conflictingIds(events);
  const future = upcomingEvents(events, today, Date.now());
  const tomorrow = shift(today, 1);
  const later = future.filter((event) => (when(event, zone) ?? "") >= tomorrow);
  const next = future.find((event) => event.startUtc && Date.parse(event.startUtc) > Date.now());
  const entries = selected?.entries ?? future;
  const dayTasks = selected && day !== today ? tasksOnDay(items, day, today) : [];
  return (
    <section className="panel agenda" aria-label="Agenda">
      <div className="between">
        <h2>
          <CalendarDays />
          {selected ? (day === today ? "Today’s agenda" : "Agenda") : "Upcoming events"}
        </h2>
        <button
          className="inline-link"
          onClick={() => go("calendar", selected ? { calendarDay: day } : { upcoming: true })}
        >
          View calendar <ArrowRight />
        </button>
      </div>
      <CalendarContent calendar={calendar}>
        <div className="between">
          <h3>{selected ? date(day, true) : "Next 30 days"}</h3>
          <button className="inline-link" onClick={() => setDay(selected ? "" : today)}>
            {selected ? "Upcoming" : "Back to today"}
          </button>
        </div>
        {entries.length ? (
          <Paged name="agenda" label="Agenda pages" items={entries} key={day}>
            {(slice) => (
              <EventRows
                nextId={next?.id}
                events={slice}
                conflicts={conflicts}
                today={today}
                open={open}
              />
            )}
          </Paged>
        ) : (
          <p>
            {selected
              ? day === today
                ? "No events today."
                : "No events on this day."
              : "No upcoming events in the next 30 days."}
          </p>
        )}
        {dayTasks.length > 0 && (
          <div className="agenda-later">
            <h3>Tasks on this day</h3>
            <Rows items={dayTasks} today={today} open={open} />
          </div>
        )}
        {day === today && later.length > 0 && (
          <div className="agenda-later">
            <h3>Coming up</h3>
            <EventRows events={later.slice(0, 2)} conflicts={conflicts} today={today} open={open} />
          </div>
        )}
        {((!selected && future.length > 5) || (day === today && later.length > 2)) && (
          <button className="inline-link" onClick={() => go("calendar", { upcoming: true })}>
            See all upcoming events <ArrowRight />
          </button>
        )}
      </CalendarContent>
    </section>
  );
}
