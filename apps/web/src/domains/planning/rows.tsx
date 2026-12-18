import { ListRow } from "../../shared/ui/list-controls";
import { useUndo } from "./undo";
import { useState, type FormEvent } from "react";
import {
  CalendarClock,
  Check,
  ChevronRight,
  Circle,
  Plus,
  TimerReset,
  Repeat2,
  CornerDownRight,
  MapPin,
} from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import { IconButton } from "../../shared/ui/controls";
import type { Entry, CalendarRecord, Item, TaskList } from "../../shared/types/contracts";
import { shift, dayOf } from "../../shared/lib/time";
import { conflictingIds } from "./outlook";
import { createItem } from "./items";
import { ProviderLink } from "./editor-controls";
import { isScheduledItem, type ScheduledItem } from "./scheduled-items";

export type PlanningProps = {
  connect: () => void;
  items: Item[];
  today: string;
  open: (item: Entry) => void;
  lists: TaskList[];
};
type CalendarProps = Pick<PlanningProps, "today" | "open">;

export function Capture({ day, list }: { day: string | null; list: TaskList }) {
  const { api, busy, error, write } = useWrite();
  const [title, setTitle] = useState("");
  function submit(e: FormEvent) {
    e.preventDefault();
    if (!title.trim() || busy) return;
    const draft = createItem(list, day, title.trim());
    void write(
      () => api.saveItem(draft),
      () => {
        setTitle("");
        document.getElementById("capture")?.focus();
      },
    );
  }
  return (
    <div className="quick-add">
      <form className="capture" onSubmit={submit} autoComplete="off">
        <input
          id="capture"
          aria-label="New task"
          placeholder={"Add a task to " + list.title + "…"}
          value={title}
          onChange={(e) => setTitle(e.target.value)}
          maxLength={1024}
          required
          readOnly={busy}
        />
        <button className="primary" disabled={!title.trim() || busy}>
          <Plus aria-hidden /> Add
        </button>
      </form>
      {error && <p role="alert">{error}</p>}
    </div>
  );
}

function ScheduledRow({
  item,
  date,
  table,
}: {
  item: ScheduledItem;
  date: string;
  table: boolean;
}) {
  const title = (
    <div className="title">
      <strong>{item.title || "Untitled task"}</strong>
      <span className="meta">
        {!table && <time dateTime={item.dueDate}>{date}</time>}
        {item.occurrence.recurrence && <span>{item.occurrence.recurrence}</span>}
        <span className="badge">Read-only</span>
      </span>
    </div>
  );
  const link = <ProviderLink href={item.webLink}>Open Google Tasks</ProviderLink>;
  if (table) {
    return (
      <ListRow
        cells={[
          <div className="list-identity">
            <span className="row-check" aria-hidden>
              <Repeat2 />
            </span>
            {title}
          </div>,
          item.listName,
          <time dateTime={item.dueDate}>{date}</time>,
          "—",
          link,
        ]}
      />
    );
  }
  return (
    <div className="row item-row scheduled-row">
      <span className="icon-block" aria-hidden>
        <Repeat2 />
      </span>
      {title}
      {link}
    </div>
  );
}

export function TaskRow({
  item,
  today,
  open,
  check,
}: { item: Item; check?: React.ReactNode } & CalendarProps) {
  const { api, busy, write } = useWrite();
  const { date } = useLocale();
  const remember = useUndo();
  const day = item.dueDate;
  const overdue = !!day && day < today && !item.completed;
  const futureDeadlineOnly = !day && !!item.deadline && item.deadline > today;
  const taskDate = (value: string) => {
    if (value === today) return "Today";
    const year = value.slice(0, 4);
    return year === today.slice(0, 4) ? date(value) : date(value) + ", " + year;
  };
  if (isScheduledItem(item))
    return <ScheduledRow item={item} date={taskDate(item.dueDate)} table={!!check} />;
  const edit = () => open(item);
  function update(changes: Partial<Item>) {
    const next = { ...item, ...changes };
    void write(
      () =>
        changes.completed === undefined
          ? api.saveItem(next)
          : api.setTaskCompletion(item, changes.completed),
      () => remember({ previous: item, next }),
      false,
    );
  }
  function defer() {
    update({ dueDate: shift(day && day > today ? day : today, 1) });
  }
  const complete = (
    <IconButton
      label={"Complete or reopen · " + item.title}
      aria-pressed={item.completed}
      disabled={busy || item.readOnly}
      onClick={() => update({ completed: !item.completed })}
    >
      {item.completed ? <Check /> : <Circle />}
    </IconButton>
  );
  if (check) {
    return (
      <ListRow
        cells={[
          <div className={"list-identity " + (item.completed ? "done" : "")}>
            {check}
            <button className="title" onClick={edit}>
              <strong>{item.title || "Untitled task"}</strong>
              {item.parentId && (
                <span className="row-flag">
                  <CornerDownRight /> Subtask
                </span>
              )}
              {item.readOnly && <span className="badge">Read-only</span>}
            </button>
          </div>,
          item.listName || "—",
          day ? (
            <span className={overdue ? "danger" : ""}>
              {overdue && "Overdue · "}
              {taskDate(day)}
            </span>
          ) : (
            "—"
          ),
          item.deadline ? (
            <span className={!item.completed && item.deadline < today ? "danger" : ""}>
              {taskDate(item.deadline)}
            </span>
          ) : (
            "—"
          ),
          <div className="actions">
            {complete}
            {!item.completed && !item.readOnly && !futureDeadlineOnly ? (
              <button aria-label="Defer one day" onClick={defer} disabled={busy}>
                <TimerReset aria-hidden /> Defer one day
              </button>
            ) : (
              <button onClick={edit}>
                Details <ChevronRight aria-hidden />
              </button>
            )}
          </div>,
        ]}
      />
    );
  }
  return (
    <div className={"row item-row " + (item.completed ? "done" : "")}>
      {complete}
      <button className="title" onClick={edit}>
        <strong>{item.title || "Untitled task"}</strong>
        <span className="meta">
          {day && (
            <span className={overdue ? "danger" : ""}>
              {overdue && "Overdue · "}
              {taskDate(day)}
            </span>
          )}
          {item.deadline && (
            <span className={!item.completed && item.deadline < today ? "danger" : ""}>
              Deadline · {taskDate(item.deadline)}
            </span>
          )}
          {item.parentId && (
            <span className="row-flag">
              <CornerDownRight /> Subtask
            </span>
          )}
          {item.listName && <span>{item.listName}</span>}
          {item.readOnly && <span>Read-only</span>}
        </span>
      </button>
      {!item.completed && !item.readOnly && !futureDeadlineOnly ? (
        <IconButton label="Defer one day" onClick={defer} disabled={busy}>
          <TimerReset />
        </IconButton>
      ) : (
        <IconButton label="Details" onClick={edit}>
          <ChevronRight />
        </IconButton>
      )}
    </div>
  );
}

function EventRow({
  event,
  today,
  open,
  conflict,
  onSeries,
  nextId,
  check,
}: {
  event: CalendarRecord;
  conflict?: boolean;
  onSeries?: (event: CalendarRecord) => void;
  nextId?: string;
  check?: (event: CalendarRecord) => React.ReactNode;
} & CalendarProps) {
  const { zone, date, time } = useLocale();
  const first = event.startUtc ? dayOf(event.startUtc, zone) : event.dueDate;
  const last = event.endUtc
    ? dayOf(event.endUtc, zone)
    : event.endDate
      ? shift(event.endDate, -1)
      : first;
  const edit = () => open({ ...event, kind: "event" });

  return (
    <div className={"row item-row event-row" + (event.completed ? " done" : "")}>
      {check ? (
        check(event)
      ) : (
        <span className="icon-block">
          <CalendarClock />
        </span>
      )}
      <button className="title" onClick={edit}>
        <strong>{event.title || "Untitled event"}</strong>
        <span className="meta">
          <span>
            {first && (first === today ? "Today" : date(first))}{" "}
            {event.startUtc ? time(event.startUtc) : "All day"}
            {last && last !== first && " – " + date(last)}
            {event.endUtc && (last === first ? " – " : " ") + time(event.endUtc)}
          </span>
          {event.completed && <span className="badge green">Completed</span>}
          {nextId === event.id && <span className="badge green">Up next</span>}
          {event.recurring && (
            <span className="badge blue row-flag">
              <Repeat2 /> Recurring
            </span>
          )}
          {event.transparency === "transparent" && <span>Free</span>}
          {event.location && (
            <span className="row-flag">
              <MapPin />
              {event.location}
            </span>
          )}
          {event.readOnly && <span>Read-only</span>}
          {conflict && <span className="badge red">Conflict</span>}
        </span>
      </button>
      {event.seriesId && onSeries && (
        <button
          className="quiet series-link"
          aria-label={"Show series · " + event.title}
          onClick={() => onSeries(event)}
        >
          <Repeat2 /> Series
        </button>
      )}
      <IconButton label="Details" onClick={edit}>
        <ChevronRight />
      </IconButton>
    </div>
  );
}

export type ResultsProps = { items: Entry[] } & CalendarProps;

export function Rows({ items, ...props }: ResultsProps) {
  return items.map((item) =>
    item.kind === "task" ? (
      <TaskRow key={item.listId + ":" + item.id} item={item} {...props} />
    ) : (
      <EventRow key={"google-" + item.id} event={item} {...props} />
    ),
  );
}

export function EventRows({
  events,
  conflicts = conflictingIds(events),
  ...props
}: {
  events: CalendarRecord[];
  conflicts?: Set<string>;
  onSeries?: (event: CalendarRecord) => void;
  nextId?: string;
  check?: (event: CalendarRecord) => React.ReactNode;
} & CalendarProps) {
  return events.map((event) => (
    <EventRow event={event} key={event.id} conflict={conflicts.has(event.id)} {...props} />
  ));
}
