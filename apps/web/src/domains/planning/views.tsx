import { useState } from "react";
import { ChevronLeft, ChevronRight, Plus, CalendarDays, RefreshCw } from "lucide-react";
import { Temporal } from "@js-temporal/polyfill";
import { useLocale } from "../../providers/preferences";
import { ContextHint, IconButton, SearchField } from "../../shared/ui/controls";
import { ListLayout } from "../../shared/layout/page-layouts";
import { shift } from "../../shared/lib/time";

import { byDate, createItem, search } from "./items";
import { eventsOnDay, newEvent } from "./calendar";
import { CalendarContent, useCalendar } from "./google-calendar";
import { Results } from "./results";
import { Capture, EventRows, type PlanningProps } from "./rows";

const calendarViews = [
  { key: "list", title: "List · 30 days", days: 30 },
  { key: "day", title: "Day", days: 1 },
  { key: "week", title: "Week", days: 7 },
];

export function CalendarView({
  today,
  open,
  connect,
}: Pick<PlanningProps, "today" | "open" | "connect">) {
  const { date, zone } = useLocale();
  const [view, setView] = useState(calendarViews[0]);
  const [cursor, setCursor] = useState(today);
  const { days } = view;
  const first =
    view.key === "week" ? shift(cursor, 1 - Temporal.PlainDate.from(cursor).dayOfWeek) : cursor;
  const calendar = useCalendar(first, days);
  const events = calendar.data?.events ?? [];
  const rows = Array.from({ length: days }, (_, i) => {
    const day = shift(first, i);
    return { day, entries: eventsOnDay(events, day, zone) };
  }).filter(({ entries }) => view.key !== "list" || entries.length);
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
            <IconButton
              label="Refresh Google Calendar"
              disabled={calendar.isFetching}
              onClick={() => void calendar.refetch()}
            >
              <RefreshCw />
            </IconButton>
            <button
              className="primary"
              disabled={!calendar.data?.connected || calendar.isError}
              onClick={() => open(newEvent(cursor))}
            >
              <Plus />
              Event
            </button>
          </>
        }
      >
        <CalendarContent calendar={calendar} connect={connect}>
          <ContextHint>
            {zone} · Google Calendar · Changes to recurring events apply to one occurrence.
          </ContextHint>
          {rows.map(({ day, entries }) => (
            <section className="panel" key={day}>
              <div className="bar">
                <h2>{date(day, true)}</h2>
                <IconButton label="New event" onClick={() => open(newEvent(day))}>
                  <Plus />
                </IconButton>
              </div>
              <EventRows events={entries} today={today} open={open} />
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
        </CalendarContent>
      </ListLayout>
    </>
  );
}

export function Catalog({
  items,
  today,
  open,
  page,
  lists,
}: { page: "tasks" | "inbox" } & PlanningProps) {
  const [query, setQuery] = useState("");
  const [list, setList] = useState("");
  const [state, setState] = useState("open");
  const selected = lists.find((entry) => entry.id === list) ?? lists[0];
  const candidates = items.filter((i) => page !== "inbox" || i.listId === lists[0].id);
  const visible = search(candidates, query)
    .filter((i) => (!list || i.listId === list) && i.completed === (state === "done"))
    .sort(byDate);
  const count = [query, list, state !== "open"].filter(Boolean).length;
  return (
    <div className="stack">
      <Capture day={null} list={selected} />
      <ListLayout
        filters={
          <>
            <SearchField
              label="Filter"
              placeholder="Filter tasks…"
              value={query}
              onChange={setQuery}
            />
            {page !== "inbox" && (
              <select value={list} aria-label="List" onChange={(e) => setList(e.target.value)}>
                <option value="">All lists</option>
                {lists.map((l) => (
                  <option key={l.id} value={l.id}>
                    {l.title}
                  </option>
                ))}
              </select>
            )}
            <select value={state} aria-label="Status" onChange={(e) => setState(e.target.value)}>
              <option value="open">Active</option>
              <option value="done">Completed</option>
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
            <button className="primary" onClick={() => open(createItem(selected, null))}>
              <Plus />
              Task
            </button>
          </>
        }
      >
        <section className="panel">
          <h2>
            Tasks <span className="badge">{visible.length}</span>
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
  const calendar = useCalendar(today, 30);
  const events = (calendar.data?.connected && !calendar.isError ? calendar.data.events : []).map(
    (entry) => ({ ...entry, kind: "event" as const }),
  );
  const results = query.trim() ? search([...items, ...events], query) : [];
  return (
    <div className="stack">
      <SearchField
        label="Search tasks and calendar"
        placeholder="Search tasks and calendar…"
        value={query}
        onChange={setQuery}
        focus
      />
      <CalendarContent calendar={calendar}>
        <ContextHint>Google Tasks and the next 30 days in Google Calendar.</ContextHint>
      </CalendarContent>
      {query.trim() &&
        !calendar.isPending &&
        (results.length ? (
          <Results key={query} items={results} today={today} open={open} />
        ) : (
          <p role="status">No matches in the loaded items.</p>
        ))}
    </div>
  );
}
