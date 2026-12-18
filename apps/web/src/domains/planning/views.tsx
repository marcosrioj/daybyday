import { useState } from "react";
import { ChevronLeft, ChevronRight, Plus, CalendarDays } from "lucide-react";
import { Temporal } from "@js-temporal/polyfill";
import { useLocale } from "../../providers/preferences";
import { ContextHint, IconButton, SearchField } from "../../shared/ui/controls";
import { ListLayout } from "../../shared/layout/page-layouts";
import { shift } from "../../shared/lib/time";

import { byDate, createItem, occurrences, search } from "./items";
import { Results } from "./results";
import { Capture, EventRows, type PlanningProps } from "./rows";

const calendarViews = [
  { key: "list", title: "List · 30 days", days: 30 },
  { key: "day", title: "Day", days: 1 },
  { key: "week", title: "Week", days: 7 },
];

export function CalendarView({ items, today, open }: PlanningProps) {
  const { date, zone } = useLocale();
  const [view, setView] = useState(calendarViews[0]);
  const [cursor, setCursor] = useState(today);
  const { days } = view;
  const first =
    view.key === "week" ? shift(cursor, 1 - Temporal.PlainDate.from(cursor).dayOfWeek) : cursor;
  const events = occurrences(items, first, days, zone);
  const rows = Array.from({ length: days }, (_, i) => shift(first, i)).filter(
    (day) => view.key !== "list" || events.some((i) => i.dueDate === day),
  );
  return (
    <>
      <nav className="tabs" aria-label="Calendar view">
        {calendarViews.map((period) => (
          <button
            key={period.key}
            aria-current={period === view ? "page" : undefined}
            onClick={() => setView(period)}
          >
            {period.title}
          </button>
        ))}
      </nav>
      <ListLayout
        filters={
          <>
            <div className="actions calendar-controls">
              <IconButton label="Previous" onClick={() => setCursor(shift(cursor, -days))}>
                <ChevronLeft />
              </IconButton>
              <button onClick={() => setCursor(today)}>Today</button>
              <IconButton label="Next" onClick={() => setCursor(shift(cursor, days))}>
                <ChevronRight />
              </IconButton>
              <input
                aria-label="Date"
                type="date"
                value={cursor}
                onChange={(e) => {
                  if (e.target.value) setCursor(e.target.value);
                }}
              />
            </div>
            <button className="primary" onClick={() => open(createItem("event", cursor))}>
              <Plus />
              Event
            </button>
          </>
        }
      >
        <ContextHint>
          {zone} · Local calendar. Opening a recurring event edits the entire series.
        </ContextHint>
        {rows.map((day) => (
          <section className="panel" key={day}>
            <div className="bar">
              <h2>{date(day, true)}</h2>
              <IconButton label="New event" onClick={() => open(createItem("event", day))}>
                <Plus />
              </IconButton>
            </div>
            <EventRows
              events={events.filter((i) => i.dueDate === day)}
              items={items}
              today={today}
              open={open}
            />
          </section>
        ))}
        {!rows.length && (
          <section className="panel empty">
            <span className="icon-block">
              <CalendarDays />
            </span>
            <h2>No events in this period</h2>
            <p>Choose another date or add an event to your calendar.</p>
          </section>
        )}
      </ListLayout>
    </>
  );
}

export function Catalog({
  items,
  today,
  open,
  page,
}: { page: "tasks" | "inbox" | "notes" } & PlanningProps) {
  const { zone } = useLocale();
  const [query, setQuery] = useState("");
  const [list, setList] = useState("");
  const [state, setState] = useState("open");
  const kind = page === "notes" ? "note" : "task";
  const candidates = items.filter((i) => i.kind === kind && (page !== "inbox" || !i.listName));
  const lists = [...new Set(candidates.map((i) => i.listName).filter(Boolean))];
  const visible = search(candidates, query)
    .filter(
      (i) =>
        (!list || i.listName === list) &&
        (state === "archived"
          ? i.archived
          : !i.archived && (state === "done" ? i.completed : !i.completed)),
    )
    .sort(byDate(zone));
  const count = [query, list, state !== "open"].filter(Boolean).length;
  return (
    <div className="stack">
      {kind === "task" && <Capture day={null} />}
      <ListLayout
        filters={
          <>
            <SearchField
              label="Filter"
              placeholder={kind === "task" ? "Filter tasks…" : "Filter notes…"}
              value={query}
              onChange={setQuery}
            />
            {page !== "inbox" && (
              <select value={list} aria-label="List" onChange={(e) => setList(e.target.value)}>
                <option value="">All lists</option>
                {lists.map((l) => (
                  <option key={l}>{l}</option>
                ))}
              </select>
            )}
            <select value={state} aria-label="Status" onChange={(e) => setState(e.target.value)}>
              <option value="open">Active</option>
              {kind === "task" && <option value="done">Completed</option>}
              <option value="archived">Archived</option>
            </select>
            {count > 0 && (
              <button
                onClick={() => {
                  setState("open");
                  setQuery("");
                  setList("");
                }}
              >
                Clear ({count})
              </button>
            )}
            <button className="primary" onClick={() => open(createItem(kind, null))}>
              <Plus />
              {kind === "task" ? "Task" : "Note"}
            </button>
          </>
        }
      >
        <section className="panel">
          <h2>
            {kind === "task" ? "Tasks" : "Notes"} <span className="badge">{visible.length}</span>
          </h2>
          {visible.length > 0 && (
            <Results
              key={JSON.stringify([list, query, state])}
              items={visible}
              today={today}
              open={open}
            />
          )}
          {!visible.length && (
            <p className="empty">
              {count ? "Change filters to see other results." : "Add your first entry above."}
            </p>
          )}
        </section>
      </ListLayout>
    </div>
  );
}

export function SearchPanel({ items, today, open }: PlanningProps) {
  const [query, setQuery] = useState("");
  const results = query.trim() ? search(items, query) : [];
  return (
    <div className="stack">
      <SearchField
        label="Search tasks, notes and calendar"
        placeholder="Search tasks, notes and calendar…"
        value={query}
        onChange={setQuery}
        focus
      />
      {query.trim() &&
        (results.length ? (
          <Results key={query} items={results} today={today} open={open} />
        ) : (
          <p role="status">No matches in the loaded items.</p>
        ))}
    </div>
  );
}
