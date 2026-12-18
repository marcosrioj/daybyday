import { useUndo } from "./undo";
import { useState, type FormEvent } from "react";
import { CalendarClock, Check, ChevronRight, Circle, Plus, TimerReset } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import { IconButton } from "../../shared/ui/controls";
import type { Entry, CalendarRecord, Item, TaskList } from "../../shared/types/contracts";
import { overlaps, shift, dayOf } from "../../shared/lib/time";
import { createItem } from "./items";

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

function TaskRow({ item, today, open }: { item: Item } & CalendarProps) {
  const { api, busy, write } = useWrite();
  const { date } = useLocale();
  const remember = useUndo();
  const day = item.dueDate;
  const overdue = !!day && day < today && !item.completed;
  const edit = () => open(item);
  function update(changes: Partial<Item>) {
    const next = { ...item, ...changes };
    void write(
      () => api.saveItem(next),
      () => remember({ previous: item, next }),
      false,
    );
  }
  function defer() {
    update({ dueDate: shift(day && day > today ? day : today, 1) });
  }
  return (
    <div className={"row item-row " + (item.completed ? "done" : "")}>
      <IconButton
        label={"Complete or reopen · " + item.title}
        aria-pressed={item.completed}
        disabled={busy || item.readOnly}
        onClick={() => update({ completed: !item.completed })}
      >
        {item.completed ? <Check /> : <Circle />}
      </IconButton>
      <button className="title" onClick={edit}>
        <strong>{item.title || "Untitled task"}</strong>
        <span className="meta">
          {day && (
            <span className={overdue ? "danger" : ""}>
              {overdue && "Overdue · "}
              {day === today ? "Today" : date(day)}
            </span>
          )}
          {item.listName && <span>{item.listName}</span>}
          {item.readOnly && <span>Read-only</span>}
        </span>
      </button>
      {!item.completed && !item.readOnly ? (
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
}: { event: CalendarRecord; conflict?: boolean } & CalendarProps) {
  const { zone, date, time } = useLocale();
  const first = event.startUtc ? dayOf(event.startUtc, zone) : event.dueDate;
  const last = event.endUtc
    ? dayOf(event.endUtc, zone)
    : event.endDate
      ? shift(event.endDate, -1)
      : first;
  const edit = () => open({ ...event, kind: "event" });

  return (
    <div className="row item-row">
      <span className="icon-block">
        <CalendarClock />
      </span>
      <button className="title" onClick={edit}>
        <strong>{event.title || "Untitled event"}</strong>
        <span className="meta">
          <span className="badge blue">Google</span>
          <span>
            {first && (first === today ? "Today" : date(first))}{" "}
            {event.startUtc ? time(event.startUtc) : "All day"}
            {last && last !== first && " – " + date(last)}
            {event.endUtc && (last === first ? " – " : " ") + time(event.endUtc)}
          </span>
          {event.recurring && <span>Recurring</span>}
          {event.readOnly && <span>Read-only</span>}
          {conflict && <span className="badge red">Conflict</span>}
        </span>
      </button>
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

export function EventRows({ events, ...props }: { events: CalendarRecord[] } & CalendarProps) {
  return events.map((event) => (
    <EventRow
      event={event}
      key={event.id}
      conflict={events.some((other) => overlaps(event, other))}
      {...props}
    />
  ));
}
