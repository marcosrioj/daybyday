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
import { EventRows, Rows } from "./rows";
import { TaskRepeatHint, TaskSchedules } from "./google-tasks";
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

const metrics = [
  { key: "today", name: "Tasks today", icon: ListChecks },
  { key: "overdue", name: "Overdue", icon: CircleAlert },
  { key: "next", name: "Next 7 days", icon: CalendarRange },
] as const;

export function Overview({
  items,
  today,
  calendar,
  go,
  lists,
  periods,
}: Props & { periods: ReturnType<typeof taskPeriods> }) {
  const count = (period: TaskPeriod) =>
    lists.length ? periods.find((filter) => filter.key === period)!.items.length : null;
  const total = items.filter((item) => actionDate(item) === today).length;
  const events =
    calendar.isSuccess && calendar.data.connected
      ? upcomingEvents(calendar.data.events, today, Date.now())
      : null;
  const details = {
    today: total ? total - (count("today") ?? 0) + " of " + total + " done" : "Scheduled or due",
    overdue: "Open tasks",
    next: "Tasks from tomorrow",
  };
  return (
    <section className="overview" aria-label="Planning overview">
      {metrics.map(({ key, name, icon: Icon }) => {
        const amount = count(key);
        return (
          <button
            key={key}
            disabled={amount === null}
            onClick={() => go("tasks", { period: key })}
            data-urgent={(key === "overdue" && !!amount) || undefined}
          >
            <span className="metric-label">
              <Icon />
              {name}
            </span>
            <strong>{amount ?? "—"}</strong>
            <small>{amount === null ? "Unavailable" : details[key]}</small>
            <ArrowUpRight className="metric-link" />
          </button>
        );
      })}
      <button disabled={!events} onClick={() => go("calendar", { upcoming: true })}>
        <span className="metric-label">
          <CalendarClock />
          Upcoming
        </span>
        <strong>{events?.length ?? "—"}</strong>
        <small>
          {events ? "Events · 30 days" : calendar.isPending ? "Loading…" : "Unavailable"}
        </small>
        <ArrowUpRight className="metric-link" />
      </button>
    </section>
  );
}

export function FutureTasks({
  items,
  today,
  open,
  go,
}: Pick<TodayProps, "items" | "today" | "open" | "go">) {
  return (
    <section className="panel" aria-label="Future tasks">
      <div className="between">
        <h2>
          <CalendarRange /> Future tasks <span className="badge">{items.length}</span>
        </h2>
        <button className="inline-link" onClick={() => go("tasks", { period: "future" })}>
          View all <ArrowRight />
        </button>
      </div>
      {items.length ? (
        <Rows items={items.toSorted(byDate).slice(0, 3)} today={today} open={open} />
      ) : (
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
