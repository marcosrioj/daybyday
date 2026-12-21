import { RecordLink } from "./record-link";
import { RecordActions } from "./record-actions";
import { useState, type FormEvent } from "react";
import {
  CalendarClock,
  CircleAlert,
  CornerDownRight,
  ListChecks,
  MapPin,
  Plus,
  Repeat2,
  Sparkles,
} from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";

import type { Entry, CalendarRecord, Item, TaskList } from "../../shared/types/contracts";
import { shift, dayOf } from "../../shared/lib/time";
import { conflictingIds, daysLate } from "./outlook";
import { actionDate, createItem, isOverdue, taskKey } from "./items";
import { UpdatedTag } from "../../shared/ui/updated-tag";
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

const kinds = {
  event: { icon: CalendarClock, label: "Event" },
  task: { icon: ListChecks, label: "Task" },
  overdue: { icon: CircleAlert, label: "Overdue" },
  new: { icon: Sparkles, label: "New" },
};

// Text and a shape accompany every colour, so a kind is never identified by colour alone.
export function KindTag({
  kind,
  children,
}: {
  kind: keyof typeof kinds;
  children?: React.ReactNode;
}) {
  const { icon: Icon, label } = kinds[kind];
  return (
    <span className="kind-tag" data-kind={kind}>
      <Icon aria-hidden />
      {children ?? label}
    </span>
  );
}

export function Capture({
  day,
  list,
  when,
}: {
  day: string | null;
  list: TaskList;
  when?: string;
}) {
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
          placeholder={"Add a task to " + list.title + (when ? " for " + when : "") + "…"}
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

function ScheduledRow({ item, date }: { item: ScheduledItem; date: string }) {
  return (
    <div className="row item-row scheduled-row">
      <span className="icon-block" aria-hidden>
        <Repeat2 />
      </span>
      <div className="title">
        <strong>{item.title || "Untitled task"}</strong>
        <span className="meta">
          <time dateTime={item.dueDate}>{date}</time>
          {item.occurrence.recurrence && <span>{item.occurrence.recurrence}</span>}
          <span className="badge">Read-only</span>
        </span>
      </div>
      <ProviderLink href={item.webLink}>Open Google Tasks</ProviderLink>
    </div>
  );
}

export function TaskRow({
  item,
  today,
  check,
  fresh = false,
  updated = false,
}: {
  item: Item;
  check?: (item: Item) => React.ReactNode;
  fresh?: boolean;
  updated?: boolean;
} & CalendarProps) {
  const { date } = useLocale();
  const day = item.dueDate;
  const overdue = isOverdue(item, today);
  const late = overdue ? daysLate(actionDate(item)!, today) : 0;
  const taskDate = (value: string) => {
    if (value === today) return "Today";
    const year = value.slice(0, 4);
    return year === today.slice(0, 4) ? date(value) : date(value) + ", " + year;
  };
  if (isScheduledItem(item)) return <ScheduledRow item={item} date={taskDate(item.dueDate)} />;
  return (
    <div
      className={"row item-row task-row" + (item.completed ? " done" : "")}
      data-kind="task"
      data-overdue={overdue || undefined}
      data-new={(fresh && !item.completed) || undefined}
    >
      {check?.(item) ?? (
        <span className="icon-block" aria-hidden>
          {overdue ? <CircleAlert /> : <ListChecks />}
        </span>
      )}
      <RecordLink item={item}>
        <strong>{item.title || "Untitled task"}</strong>
        <span className="meta">
          <KindTag kind="task" />
          {overdue && (
            <KindTag kind="overdue">
              Overdue · {late} {late === 1 ? "day" : "days"}
            </KindTag>
          )}
          {fresh && !item.completed && <KindTag kind="new" />}
          {updated && <UpdatedTag />}
          {day && (
            <span className={day < today && !item.completed ? "danger" : ""}>{taskDate(day)}</span>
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
      </RecordLink>
      <RecordActions item={item} today={today} />
    </div>
  );
}

function EventRow({
  event,
  today,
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
  const item = { ...event, kind: "event" as const };

  return (
    <div className={"row item-row event-row" + (event.completed ? " done" : "")} data-kind="event">
      {check ? (
        check(event)
      ) : (
        <span className="icon-block">
          <CalendarClock />
        </span>
      )}
      <RecordLink item={item}>
        <strong>{event.title || "Untitled event"}</strong>
        <span className="meta">
          <KindTag kind="event" />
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
      </RecordLink>
      <RecordActions
        item={item}
        today={today}
        series={event.seriesId && onSeries ? () => onSeries(event) : undefined}
      />
    </div>
  );
}

export type ResultsProps = { items: Entry[] } & CalendarProps;

export function Rows({ items, ...props }: ResultsProps) {
  return items.map((item) =>
    item.kind === "task" ? (
      <TaskRow key={taskKey(item)} item={item} {...props} />
    ) : (
      <EventRow key={"google-" + item.id} event={item} {...props} />
    ),
  );
}

export function TaskRows({
  items,
  fresh,
  updated,
  ...props
}: {
  items: Item[];
  fresh?: ReadonlySet<string>;
  updated?: (item: Item) => boolean;
  check?: (item: Item) => React.ReactNode;
} & CalendarProps) {
  return items.map((item) => (
    <TaskRow
      key={taskKey(item)}
      item={item}
      fresh={fresh?.has(taskKey(item))}
      updated={updated?.(item)}
      {...props}
    />
  ));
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
