import { useState } from "react";
import { ChevronLeft, ChevronRight, Plus, CalendarDays, RefreshCw, Repeat2, X } from "lucide-react";
import { Temporal } from "@js-temporal/polyfill";
import { useLocale } from "../../providers/preferences";
import { IconButton, SearchField } from "../../shared/ui/controls";
import { ListLayout } from "../../shared/layout/page-layouts";
import { ListFilterField, ListFilters, ListResultSummary } from "../../shared/ui/list-controls";
import { shift } from "../../shared/lib/time";
import type { CalendarRecord } from "../../shared/types/contracts";
import { search } from "./items";
import { newEvent } from "./calendar";
import { CalendarContent, useCalendar } from "./google-calendar";
import { ListPagination, useListPage, usePageSize } from "../../shared/ui/pagination";
import { DayStrip } from "./day-strip";
import { EventRows, type PlanningProps } from "./rows";
import { useAgendaSelection } from "./agenda-selection";
import { calendarBase, isDay } from "./planning-route";
import { useRoute } from "../../shared/lib/route";
import { conflictingIds, daysWithEvents, upcomingEvents } from "./outlook";

const calendarViews = [
  { key: "list", title: "List · 30 days", days: 30 },
  { key: "upcoming", title: "Upcoming", days: 30 },
  { key: "day", title: "Day", days: 1 },
  { key: "week", title: "Week", days: 7 },
] as const;

function matchesType(event: CalendarRecord, type: string, conflicts: Set<string>) {
  switch (type) {
    case "recurring":
      return event.recurring;
    case "single":
      return !event.recurring;
    case "conflict":
      return conflicts.has(event.id);
    case "timed":
      return !!event.startUtc;
    case "all-day":
      return !event.startUtc;
    case "meeting":
      return !!event.meetingLink;
    default:
      return true;
  }
}

type Props = Pick<PlanningProps, "today" | "open" | "connect">;

export function CalendarView({ today, open, connect }: Props) {
  const { date, zone } = useLocale();
  const { path, navigate } = useRoute();
  const view = calendarViews.find((view) => view.key === path[0]) ?? calendarViews[0];
  const cursor = isDay(path[1]) ? path[1] : today;
  const [query, setQuery] = useState("");
  const [type, setType] = useState("");
  const [status, setStatus] = useState("");
  const base = calendarBase(path);
  const series = path[base.length] === "series" ? path[base.length + 1] : undefined;
  const { days } = view;
  const upcoming = view.key === "upcoming";
  // Upcoming excludes completed events. A hidden filter must not follow a date back into Day.
  if (upcoming && status) setStatus("");
  const first =
    view.key === "week"
      ? shift(cursor, 1 - Temporal.PlainDate.from(cursor).dayOfWeek)
      : upcoming && cursor < today
        ? today
        : cursor;
  const calendar = useCalendar(first, days);
  const events = calendar.data?.events ?? [];
  const conflicts = conflictingIds(events);
  const range = upcoming ? upcomingEvents(events, today, Date.now()) : events;
  const found = search(
    range.map((event) => ({ ...event, kind: "event" as const })),
    query,
  ).filter(
    (event) =>
      (!series || event.seriesId === series) &&
      (!status || !!event.completed === (status === "completed")) &&
      matchesType(event, type, conflicts),
  );
  const scope = JSON.stringify([view.key, first, query, type, status, series, zone]);
  // Copying an agenda still covers all matches. Count a multi-day event only once per page.
  const selection = useAgendaSelection(found, scope);
  const preference = usePageSize("calendar");
  const page = useListPage(found, scope, preference.size);
  const visible = new Set(page.rows.map((event) => event.id));
  const filters = !!(query.trim() || type || status || series);
  const periodDays = daysWithEvents(found, first, days, zone);
  const rows = periodDays.flatMap(({ day, entries }) => {
    const shown = entries.filter((event) => visible.has(event.id));
    const emptyDay = !entries.length && !filters && days <= 7 && page.page === 1;
    return shown.length || emptyDay ? [{ day, entries: shown }] : [];
  });
  const last = shift(first, days - 1);
  const period =
    date(first) +
    (first.slice(0, 4) !== last.slice(0, 4) ? " " + first.slice(0, 4) : "") +
    (days > 1 ? " – " + date(last) : "") +
    " " +
    last.slice(0, 4);
  function browse(view: string, day: string) {
    const parts = [view, day];
    if (series) parts.push("series", series);
    navigate(parts);
  }
  function move(to: string) {
    if (isDay(to)) browse(upcoming && to < today ? "list" : view.key, to);
  }
  function clearFilters() {
    setQuery("");
    setType("");
    setStatus("");
    if (series) navigate(base);
  }
  function showSeries(event: CalendarRecord) {
    if (!event.seriesId) return;
    setQuery("");
    setType("");
    setStatus("");
    const range = days < 30 ? ["list", first] : base;
    navigate([...range, "series", event.seriesId]);
  }

  return (
    <>
      <nav className="tabs" aria-label="Calendar view">
        {calendarViews.map((period) => (
          <button
            key={period.key}
            aria-current={period === view ? "page" : undefined}
            onClick={() => browse(period.key, period.key === "upcoming" ? today : cursor)}
          >
            {period.title}
          </button>
        ))}
      </nav>
      <ListLayout
        filters={
          <ListFilters
            search={
              <SearchField
                label="Find events"
                placeholder="Title, description or location…"
                value={query}
                onChange={setQuery}
              />
            }
            query={query}
            count={[type, status, series].filter(Boolean).length}
            clear={clearFilters}
            clearLabel="Clear filters"
            fetching={calendar.isFetching}
          >
            <ListFilterField label="Event type">
              <select
                value={type}
                aria-label="Event type"
                onChange={(e) => setType(e.target.value)}
              >
                <option value="">All events</option>
                <option value="recurring">Recurring</option>
                <option value="single">One-time</option>
                <option value="conflict">Conflicts</option>
                <option value="all-day">All day</option>
                <option value="timed">Timed</option>
                <option value="meeting">With meeting link</option>
              </select>
            </ListFilterField>
            {!upcoming && (
              <ListFilterField label="Event status">
                <select value={status} onChange={(event) => setStatus(event.target.value)}>
                  <option value="">All statuses</option>
                  <option value="open">Open events</option>
                  <option value="completed">Completed events</option>
                </select>
              </ListFilterField>
            )}
          </ListFilters>
        }
      >
        <section className="panel list-results calendar-explore" ref={page.target} tabIndex={-1}>
          <div className="between">
            <h2>{period}</h2>
            <div className="actions calendar-controls">
              <IconButton
                label="Previous"
                disabled={upcoming && first === today}
                onClick={() => move(shift(first, -days))}
              >
                <ChevronLeft />
              </IconButton>
              <button onClick={() => move(today)}>Today</button>
              <IconButton label="Next" onClick={() => move(shift(first, days))}>
                <ChevronRight />
              </IconButton>
              <input
                aria-label="Date"
                type="date"
                value={upcoming ? first : cursor}
                onChange={(e) => {
                  if (e.target.value) move(e.target.value);
                }}
              />
              <IconButton
                label="Refresh Google Calendar"
                disabled={calendar.isFetching}
                onClick={() => void calendar.refetch()}
              >
                <RefreshCw />
              </IconButton>
            </div>
          </div>
          {calendar.data?.connected && !calendar.isError && (
            <>
              <ListResultSummary
                items={[
                  { label: "Events", value: <span role="status">{found.length}</span> },
                  { label: "Time zone", value: zone },
                ]}
              >
                {selection.toggle}
                <button
                  className="primary"
                  onClick={() => open(newEvent(upcoming ? first : cursor))}
                >
                  <Plus />
                  Event
                </button>
              </ListResultSummary>
              {days >= 7 && (
                <DayStrip
                  today={today}
                  days={periodDays.slice(0, 7)}
                  choose={(day) => browse("day", day)}
                />
              )}
              {series && (
                <button className="series-filter" onClick={() => navigate(base)}>
                  <Repeat2 />
                  Series ·{" "}
                  {events.find((event) => event.seriesId === series)?.title ?? "Selected series"}
                  <X />
                </button>
              )}
              {found.some((event) => event.recurring) && (
                <p className="hint">Changes to recurring events apply to one occurrence.</p>
              )}
            </>
          )}
        </section>
        <CalendarContent calendar={calendar} connect={connect}>
          {selection.bar}
          {selection.dialog}
          {rows.map(({ day, entries }) => (
            <section className="panel day-panel" key={day}>
              <div className="bar">
                <h2>
                  {date(day, true)}
                  {day === today && <span className="badge blue">Today</span>}
                </h2>
                <IconButton label="New event" onClick={() => open(newEvent(day))}>
                  <Plus />
                </IconButton>
              </div>
              <EventRows
                check={selection.check}
                events={entries}
                today={today}
                open={open}
                conflicts={conflicts}
                onSeries={series ? undefined : showSeries}
              />
              {!entries.length && <p>No events.</p>}
            </section>
          ))}
          {!rows.length && (
            <section className="panel empty">
              <span className="icon-block">
                <CalendarDays />
              </span>
              <h2>{filters ? "No matching events" : "No events in this period"}</h2>
              <p>
                {filters
                  ? "Adjust the filters or try another date range."
                  : "Choose another date or add an event to your calendar."}
              </p>
            </section>
          )}
          <ListPagination
            label="Event pages"
            preference={preference}
            page={page.page}
            change={page.change}
            count={page.rows.length}
            total={found.length}
          />
          {days === 30 && (
            <button className="inline-link next-period" onClick={() => move(shift(first, days))}>
              Next 30 days <ChevronRight />
            </button>
          )}
        </CalendarContent>
      </ListLayout>
    </>
  );
}
