import { CalendarPlus, Circle, CircleAlert, CircleCheck, ListPlus } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import { shift } from "../../shared/lib/time";
import type { CalendarRecord, Entry, Item, TaskList } from "../../shared/types/contracts";
import { RouteLink } from "../../shared/ui/route-link";
import { newEvent } from "./calendar";
import { actionDate, byDate, createItem } from "./items";
import type { daysWithEvents } from "./outlook";
import type { TodayProps } from "./today";
import { recordDestination } from "./record-route";
import { isScheduledItem } from "./scheduled-items";
import { UpdatedTag } from "../../shared/ui/updated-tag";
import { useRecentTasks } from "./new-tasks";
import { useUndo } from "./undo";

// Event colours, in the order of the colour IDs that calendars share.
const eventColours = [
  "#7986cb",
  "#33b679",
  "#8e24aa",
  "#e67c73",
  "#f6bf26",
  "#f4511e",
  "#039be5",
  "#616161",
  "#3f51b5",
  "#0b8043",
  "#d50000",
];
const visibleEntries = 4;

type Props = {
  days: ReturnType<typeof daysWithEvents>;
  items: Item[];
  today: string;
  go: TodayProps["go"];
  open: (item: Entry) => void;
  lists: TaskList[];
  calendarReady: boolean;
};

// One open task per day: overdue work joins today so nothing slips off the board.
export function tasksOnDay(items: Item[], day: string, today: string) {
  return items
    .filter((item) => {
      if (item.completed) return false;
      const date = actionDate(item);
      return date === day || (day === today && !!date && date < today);
    })
    .sort(byDate);
}

function byStart(a: CalendarRecord, b: CalendarRecord) {
  return (a.startUtc ?? "").localeCompare(b.startUtc ?? "") || a.title.localeCompare(b.title);
}

export function WeekBoard({ days, items, today, go, open, lists, calendarReady }: Props) {
  const { date, intl } = useLocale();
  const { updated } = useRecentTasks(items.length > 0);
  const plural = (count: number, word: string) => count + " " + word + (count === 1 ? "" : "s");
  return (
    <section className="panel week-board" aria-label="This week">
      <div className="between">
        <h2>Your week</h2>
        <p className="week-legend" aria-hidden>
          <span data-kind="event">Events</span>
          <span data-kind="task">Tasks</span>
          <span data-kind="overdue">Overdue</span>
        </p>
      </div>
      <div className="week-columns" role="group" aria-label="Browse dates">
        {days.map(({ day, entries }) => {
          const tasks = tasksOnDay(items, day, today);
          const events = entries.filter((event) => !event.completed).toSorted(byStart);
          const total = events.length + tasks.length;
          const hidden = Math.max(0, total - visibleEntries);
          const label =
            date(day, true) +
            " · " +
            plural(events.length, "event") +
            " · " +
            plural(tasks.length, "task");
          const isToday = day === today;
          return (
            <article key={day} className="week-day" data-today={isToday || undefined}>
              <button
                className="week-day-head"
                aria-label={label}
                title={label}
                aria-current={isToday ? "date" : undefined}
                onClick={() => go({ calendarDay: day })}
              >
                <span>
                  {isToday
                    ? "Today"
                    : day === shift(today, 1)
                      ? "Tomorrow"
                      : intl.formatDate(day + "T12:00:00Z", { timeZone: "UTC", weekday: "short" })}
                </span>
                <strong>{Number(day.slice(-2))}</strong>
                <small>{total ? plural(total, "item") : "Free"}</small>
              </button>
              <ul className="week-entries">
                {[
                  ...events.map((event) => ({ kind: "event" as const, event })),
                  ...tasks.map((task) => ({ kind: "task" as const, task })),
                ]
                  .slice(0, visibleEntries)
                  .map((entry) =>
                    entry.kind === "event" ? (
                      <EventChip key={"e" + entry.event.id} event={entry.event} />
                    ) : (
                      <TaskChip
                        key={"t" + entry.task.listId + entry.task.id}
                        item={entry.task}
                        overdue={(actionDate(entry.task) ?? day) < today}
                        updated={updated(entry.task)}
                        today={today}
                      />
                    ),
                  )}
              </ul>
              {hidden > 0 && (
                <button className="week-more inline-link" onClick={() => go({ calendarDay: day })}>
                  +{hidden} more
                </button>
              )}
              <div className="week-add">
                <button
                  className="icon"
                  aria-label={"Add task · " + date(day, true)}
                  title="Add task"
                  disabled={!lists.length}
                  onClick={() => open(createItem(lists[0], day))}
                >
                  <ListPlus aria-hidden />
                </button>
                <button
                  className="icon"
                  aria-label={"Add event · " + date(day, true)}
                  title="Add event"
                  disabled={!calendarReady}
                  onClick={() => open(newEvent(day))}
                >
                  <CalendarPlus aria-hidden />
                </button>
              </div>
            </article>
          );
        })}
      </div>
    </section>
  );
}

function EventChip({ event }: { event: CalendarRecord }) {
  const { page, path } = useRoute();
  const { time } = useLocale();
  const colour = eventColours[Number(event.colorId) - 1];
  return (
    <li>
      <RouteLink
        {...recordDestination(page, path, { kind: "event", id: event.id })}
        className="week-chip"
        data-kind="event"
        style={colour ? ({ "--chip": colour } as React.CSSProperties) : undefined}
      >
        <time>{event.startUtc ? time(event.startUtc) : "All day"}</time>
        <span>{event.title || "Untitled event"}</span>
      </RouteLink>
    </li>
  );
}

function TaskChip({
  item,
  overdue,
  today,
  updated,
}: {
  item: Item;
  overdue: boolean;
  today: string;
  updated: boolean;
}) {
  const { page, path } = useRoute();
  const { api, write, busy } = useWrite();
  const remember = useUndo();
  const title = item.title || "Untitled task";
  const editable = !item.readOnly && !!item.etag && !isScheduledItem(item);
  function complete() {
    const next = { ...item, completed: true };
    void write(
      () => api.setTaskCompletion(item, true),
      () => remember({ previous: item, next }),
    );
  }
  return (
    <li className="week-task" data-overdue={overdue || undefined}>
      <button
        className="week-check"
        aria-label={"Mark task done · " + title}
        title={editable ? "Mark done" : "Read-only"}
        disabled={!editable || busy}
        onClick={complete}
      >
        <Circle className="idle" aria-hidden />
        <CircleCheck className="hover" aria-hidden />
      </button>
      {isScheduledItem(item) ? (
        <span className="week-chip" data-kind="task">
          <span>{title}</span>
        </span>
      ) : (
        <RouteLink
          {...recordDestination(page, path, { kind: "task", id: item.id, listId: item.listId })}
          className="week-chip"
          data-kind="task"
          title={overdue ? "Overdue · " + title : title}
        >
          {overdue && <CircleAlert className="week-alert" aria-label="Overdue" />}
          <span>{title}</span>
          {item.deadline === today && !overdue && <small>Due</small>}
          {updated && <UpdatedTag />}
        </RouteLink>
      )}
    </li>
  );
}
