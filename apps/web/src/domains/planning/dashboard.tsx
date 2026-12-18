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
import { useLocale } from "../../providers/preferences";
import { shift, when } from "../../shared/lib/time";
import type { TodayProps } from "./today";
import { actionDate, byDate } from "./items";
import { Capture, EventRows, Rows } from "./rows";
import { TaskContent, TaskRepeatHint, TaskSchedules } from "./google-tasks";
import { DayStrip } from "./day-strip";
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
      label: "Overdue",
      value: overdue,
      pending: tasksPending,
      text: "Open tasks from earlier dates",
      icon: CircleAlert,
      tone: attention ? "risk" : "success",
      action: () => go("tasks", { period: "overdue" }),
    },
    {
      label: "Next 7 days",
      value: checkingSchedules ? null : count("next"),
      pending: tasksPending || checkingSchedules,
      text: "Tasks starting tomorrow",
      icon: CalendarRange,
      tone: "info",
      action: () => go("tasks", { period: "next" }),
    },
    {
      label: "Upcoming",
      value: events?.length ?? null,
      pending: calendar.isPending,
      text: "Calendar events in the next 30 days",
      icon: CalendarClock,
      tone: "success",
      action: () => go("calendar", { upcoming: true }),
    },
  ];
  return (
    <section className="overview" aria-label="Planning overview">
      <article className="panel daily-focus" data-attention={attention || undefined}>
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
            <div className="between">
              <span
                className={"badge " + (remaining === null ? "" : attention ? "amber" : "green")}
              >
                {attention ? <CircleAlert aria-hidden /> : <ListChecks aria-hidden />}
                {taskStatus(remaining, tasksPending, attention)}
              </span>
              <button
                className="primary"
                onClick={() => go("tasks", { period: attention ? "overdue" : "today" })}
                disabled={remaining === null}
              >
                {attention ? "Review overdue" : "Review today"} <ArrowRight />
              </button>
            </div>
            <div>
              <button
                className="headline-count"
                disabled={remaining === null}
                onClick={() => go("tasks", { period: "today" })}
              >
                <span className="metric-label">Tasks today</span>
                <strong>{remaining ?? "—"}</strong>
                <span>{total ? done + " of " + total + " done" : "Scheduled or due"}</span>
              </button>
              <progress
                className="day-progress"
                aria-label="Tasks completed for today"
                max={total || 1}
                value={done}
              />
              <p>
                {attention
                  ? "Start with overdue tasks, then review today’s schedule."
                  : "Tasks are grouped by the earlier of their scheduled date and deadline."}
              </p>
            </div>
            <div className="focus-summary">
              <div>
                <span className="metric-label">Completed</span>
                <strong>{remaining === null ? "—" : done}</strong>
                <small>Of today’s tasks</small>
              </div>
              <button
                disabled={remaining === null}
                onClick={() => go("tasks", { period: "undated" })}
              >
                <span className="metric-label">
                  No date <ArrowUpRight />
                </span>
                <strong>{count("undated") ?? "—"}</strong>
                <small>Open tasks to schedule</small>
              </button>
            </div>
          </>
        )}
        <TaskContent connect={connect}>
          {lists.length > 0 && <Capture day={today} list={lists[0]} />}
        </TaskContent>
      </article>
      {!quickStart && (
        <div className="readout-list">
          {readouts.map(({ label, value, pending, text, icon: Icon, tone, action }) => (
            <button
              className="readout"
              key={label}
              data-tone={tone}
              onClick={action}
              disabled={value === null}
            >
              <span className="metric-label">
                {label}{" "}
                <span className="metric-icon">
                  <Icon aria-hidden />
                </span>
              </span>
              <strong>{value ?? "—"}</strong>
              <small>{value === null ? (pending ? "Loading…" : "Unavailable") : text}</small>
            </button>
          ))}
        </div>
      )}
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

export function Agenda({ today, open, go, calendar }: Props) {
  const { zone, date } = useLocale();
  const { path, navigate } = useRoute();
  const events = calendar.data?.events ?? [];
  const week = daysWithEvents(events, today, 7, zone);
  const target = path[0] === "agenda" ? path[1] : today;
  const day = target === "upcoming" ? "" : (week.find((row) => row.day === target)?.day ?? today);
  const setDay = (value: string) =>
    navigate(value === today ? [] : ["agenda", value || "upcoming"]);
  const selected = week.find((row) => row.day === day);
  const conflicts = conflictingIds(events);
  const future = upcomingEvents(events, today, Date.now());
  const tomorrow = shift(today, 1);
  const later = future.filter((event) => (when(event, zone) ?? "") >= tomorrow);
  const next = future.find((event) => event.startUtc && Date.parse(event.startUtc) > Date.now());
  const entries = selected?.entries ?? future.slice(0, 5);
  return (
    <section className="panel agenda">
      <div className="between">
        <h2>
          <CalendarDays />
          Google Calendar
        </h2>
        <button
          className="inline-link"
          onClick={() => go("calendar", selected ? { calendarDay: day } : { upcoming: true })}
        >
          View calendar <ArrowRight />
        </button>
      </div>
      <CalendarContent calendar={calendar}>
        <DayStrip days={week} today={today} selected={day} choose={setDay} />
        <div className="between">
          <h3>{selected ? date(day, true) : "Next 30 days"}</h3>
          <button className="inline-link" onClick={() => setDay(selected ? "" : today)}>
            {selected ? "Upcoming" : "Back to today"}
          </button>
        </div>
        {entries.length ? (
          <EventRows
            nextId={next?.id}
            events={entries}
            conflicts={conflicts}
            today={today}
            open={open}
          />
        ) : (
          <p>
            {selected
              ? day === today
                ? "No events today."
                : "No events on this day."
              : "No upcoming events in the next 30 days."}
          </p>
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
