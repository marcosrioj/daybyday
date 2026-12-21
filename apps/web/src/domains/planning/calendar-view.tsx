import { useState } from "react";
import { useIsFetching } from "@tanstack/react-query";
import {
  CalendarDays,
  CalendarPlus,
  ChevronLeft,
  ChevronRight,
  ListChecks,
  ListPlus,
  Plus,
  RefreshCw,
  Repeat2,
  X,
} from "lucide-react";
import { Temporal } from "@js-temporal/polyfill";
import { useLocale } from "../../providers/preferences";
import { IconButton, SearchField } from "../../shared/ui/controls";
import { ListLayout } from "../../shared/layout/page-layouts";
import { ListFilterField, ListFilters, ListResultSummary } from "../../shared/ui/list-controls";
import { SearchSelect } from "../../shared/ui/search-select";
import { shift, when } from "../../shared/lib/time";
import type { CalendarRecord, Item } from "../../shared/types/contracts";
import { actionDate, byDate, createItem, search } from "./items";
import { newEvent } from "./calendar";
import { CalendarContent, useCalendar } from "./google-calendar";
import { TaskContent, TaskRepeatHint, TaskSchedules } from "./google-tasks";
import { ListPagination, useListPage, usePageSize } from "../../shared/ui/pagination";
import { DayStrip } from "./day-strip";
import { Capture, EventRows, TaskRows, type PlanningProps } from "./rows";
import { useAgendaSelection } from "./agenda-selection";
import { useTaskSelection } from "./task-batch";
import { calendarBase, isDay, taskPeriod } from "./planning-route";
import { useRoute } from "../../shared/lib/route";
import {
  conflictingIds,
  daysWithEvents,
  taskPeriods,
  upcomingEvents,
  type TaskPeriod,
} from "./outlook";

const calendarViews = [
  { key: "list", title: "List · 30 days", days: 30 },
  { key: "upcoming", title: "Upcoming", days: 30 },
  { key: "day", title: "Day", days: 1 },
  { key: "week", title: "Week", days: 7 },
  { key: "tasks", title: "Tasks", days: 1 },
] as const;

const orders: Record<string, (a: Item, b: Item) => number> = {
  date: byDate,
  deadline: (a, b) => (a.deadline ?? "z").localeCompare(b.deadline ?? "z") || byDate(a, b),
  name: (a, b) => a.title.localeCompare(b.title),
  updated: (a, b) => (b.updatedUtc ?? "").localeCompare(a.updatedUtc ?? "") || byDate(a, b),
};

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

// Overdue work joins today so nothing slips off a period that includes it.
function panelDay(item: Item, first: string, last: string, today: string) {
  const day = actionDate(item);
  if (!day) return null;
  if (day >= first && day <= last) return day;
  if (day < first && !item.completed && first <= today && today <= last) return today;
  return null;
}

type Props = PlanningProps & { tasksPending: boolean };

export function CalendarView({ items, lists, today, open, connect, tasksPending }: Props) {
  const { date, zone } = useLocale();
  const { path, navigate } = useRoute();
  const view = calendarViews.find((view) => view.key === path[0]) ?? calendarViews[0];
  const tasksView = view.key === "tasks";
  const cursor = isDay(path[1]) ? path[1] : today;
  const period = tasksView ? taskPeriod(path.slice(1)) : "any";
  const [query, setQuery] = useState("");
  const [type, setType] = useState("");
  const [status, setStatus] = useState("");
  const [show, setShow] = useState("all");
  const [list, setList] = useState("");
  const [taskStatus, setTaskStatus] = useState("open");
  const [order, setOrder] = useState("date");
  const [selecting, setSelecting] = useState(false);
  const base = calendarBase(path);
  const series = path[base.length] === "series" ? path[base.length + 1] : undefined;
  const { days } = view;
  const upcoming = view.key === "upcoming";
  // Upcoming excludes completed work. A hidden filter must not follow a date back into Day.
  if (upcoming && status) setStatus("");
  const first =
    view.key === "week"
      ? shift(cursor, 1 - Temporal.PlainDate.from(cursor).dayOfWeek)
      : upcoming && cursor < today
        ? today
        : cursor;
  const last = shift(first, days - 1);
  const showEvents = !tasksView && show !== "tasks";
  const showTasks = tasksView || show !== "events";
  const calendar = useCalendar(first, days);
  const fetching = useIsFetching({ queryKey: ["google-tasks"] }) > 0 || calendar.isFetching;
  const calendarReady = !!calendar.data?.connected && !calendar.isError;
  const tasksReady = lists.length > 0;
  const selectedList = lists.find((entry) => entry.id === list) ?? lists[0];

  const events = showEvents && calendarReady ? calendar.data!.events : [];
  const conflicts = conflictingIds(events);
  const range = upcoming ? upcomingEvents(events, today, Date.now()) : events;
  const foundEvents = search(
    range.map((event) => ({ ...event, kind: "event" as const })),
    query,
  ).filter(
    (event) =>
      (!series || event.seriesId === series) &&
      (!status || !!event.completed === (status === "completed")) &&
      matchesType(event, type, conflicts),
  );

  const state = upcoming ? "open" : taskStatus;
  const pool = search(
    showTasks ? items.filter((item) => !list || item.listId === list) : [],
    query,
  ).filter((item) => state === "all" || item.completed === (state === "done"));
  const periods = taskPeriods(pool, today);
  const selectedPeriod = periods.find((option) => option.key === period)!;
  const dayOfTask = (item: Item) =>
    tasksView ? (actionDate(item) ?? "") : panelDay(item, first, last, today);
  const foundTasks = (tasksView ? selectedPeriod.items : pool)
    .filter((item) => dayOfTask(item) !== null)
    .sort(orders[order]);
  const emptySearch = tasksView && !foundTasks.length && !!query.trim();
  const completedMatches =
    emptySearch && state === "open"
      ? search(
          items.filter((item) => !list || item.listId === list),
          query,
        ).filter((item) => item.completed).length
      : 0;

  const scope = JSON.stringify([
    view.key,
    first,
    period,
    query,
    type,
    status,
    show,
    list,
    state,
    order,
    series,
    zone,
  ]);
  // Copying an agenda still covers all matches. Count a multi-day event only once per page.
  const selectionScope = scope + selecting;
  const selection = useAgendaSelection(foundEvents, selectionScope, selecting);
  const taskSelection = useTaskSelection(foundTasks, selectionScope, today, selecting);
  const preference = usePageSize("calendar");
  const ordered = [
    ...foundEvents.map((event) => ({
      kind: "event" as const,
      day: when(event, zone) ?? "",
      event,
    })),
    ...foundTasks.map((task) => ({ kind: "task" as const, day: dayOfTask(task) ?? "", task })),
  ].sort(
    (a, b) =>
      (a.day || "~").localeCompare(b.day || "~") ||
      Number(a.kind === "task") - Number(b.kind === "task"),
  );
  const page = useListPage(ordered, scope, preference.size);
  const visibleEvents = new Set(
    page.rows.flatMap((row) => (row.kind === "event" ? [row.event.id] : [])),
  );
  const visibleTasks = page.rows.flatMap((row) => (row.kind === "task" ? [row.task] : []));
  const filters = !!(
    query.trim() ||
    type ||
    status ||
    series ||
    list ||
    show !== "all" ||
    taskStatus !== "open" ||
    order !== "date" ||
    period !== "any"
  );
  const periodDays = tasksView
    ? []
    : daysWithEvents(foundEvents, first, days, zone).map((entry) => ({
        ...entry,
        tasks: foundTasks.filter((task) => dayOfTask(task) === entry.day).length,
      }));
  const taskDays = [...new Set(visibleTasks.map((task) => dayOfTask(task) ?? ""))].sort((a, b) =>
    (a || "~").localeCompare(b || "~"),
  );
  const rows = tasksView
    ? taskDays.map((day) => ({
        day,
        entries: [] as CalendarRecord[],
        tasks: visibleTasks.filter((task) => (dayOfTask(task) ?? "") === day),
        all: 0,
      }))
    : periodDays.flatMap(({ day, entries, tasks: count }) => {
        const shown = entries.filter((event) => visibleEvents.has(event.id));
        const tasks = visibleTasks.filter((task) => dayOfTask(task) === day);
        const emptyDay = !entries.length && !count && !filters && days <= 7 && page.page === 1;
        return shown.length || tasks.length || emptyDay
          ? [{ day, entries: shown, tasks, all: entries.length + count }]
          : [];
      });
  const heading = tasksView
    ? "Tasks" + (period === "any" ? "" : " · " + selectedPeriod.label)
    : date(first) +
      (first.slice(0, 4) !== last.slice(0, 4) ? " " + first.slice(0, 4) : "") +
      (days > 1 ? " – " + date(last) : "") +
      " " +
      last.slice(0, 4);
  const addDay = tasksView ? null : upcoming ? first : cursor;

  function browse(view: string, day: string) {
    const parts = [view, day];
    if (series) parts.push("series", series);
    navigate(parts);
  }
  function move(to: string) {
    if (isDay(to)) browse(upcoming && to < today ? "list" : view.key, to);
  }
  const setPeriod = (key: TaskPeriod) => navigate(key === "any" ? ["tasks"] : ["tasks", key]);
  function clearFilters() {
    setQuery("");
    setType("");
    setStatus("");
    setShow("all");
    setList("");
    setTaskStatus("open");
    setOrder("date");
    if (series) navigate(base);
    else if (tasksView && period !== "any") navigate(["tasks"]);
  }
  function showSeries(event: CalendarRecord) {
    if (!event.seriesId) return;
    setQuery("");
    setType("");
    setStatus("");
    const range = days < 30 ? ["list", first] : base;
    navigate([...range, "series", event.seriesId]);
  }

  const body = (
    <>
      {selection.bar}
      {selection.dialog}
      {taskSelection.bar}
      {taskSelection.dialog}
      {rows.map(({ day, entries, tasks, all }) => (
        <section className="panel day-panel" key={day || "undated"}>
          <div className="bar">
            <h2>
              {day ? date(day, true) : "No date"}
              {day === today && <span className="badge blue">Today</span>}
            </h2>
            <div className="actions">
              {showEvents && calendarReady && day && (
                <IconButton label="New event" onClick={() => open(newEvent(day))}>
                  <CalendarPlus />
                </IconButton>
              )}
              {showTasks && tasksReady && (
                <IconButton
                  label="New task"
                  onClick={() => open(createItem(selectedList, day || null))}
                >
                  <ListPlus />
                </IconButton>
              )}
            </div>
          </div>
          <EventRows
            check={selection.check}
            events={entries}
            today={today}
            open={open}
            conflicts={conflicts}
            onSeries={series ? undefined : showSeries}
          />
          <TaskRows items={tasks} check={taskSelection.check} today={today} open={open} />
          {!entries.length && !tasks.length && !all && (
            <p>Nothing scheduled. Use the buttons above to add an event or task.</p>
          )}
        </section>
      ))}
      {!rows.length && (
        <section className="panel empty">
          <span className="icon-block">
            <CalendarDays />
          </span>
          <h2>{filters ? "No matching entries" : "Nothing in this period"}</h2>
          <p>
            {filters
              ? "Adjust the filters or try another date range."
              : tasksView
                ? "Add your first task above."
                : "Choose another date or add an event or task."}
          </p>
        </section>
      )}
      {completedMatches > 0 && (
        <button
          className="inline-link"
          onClick={() => {
            setTaskStatus("done");
            setPeriod("any");
          }}
        >
          Show completed matches across all dates ({completedMatches})
        </button>
      )}
      <ListPagination
        label="Calendar pages"
        preference={preference}
        page={page.page}
        change={page.change}
        count={page.rows.length}
        total={ordered.length}
      />
      {days === 30 && (
        <button className="inline-link next-period" onClick={() => move(shift(first, days))}>
          Next 30 days <ChevronRight />
        </button>
      )}
      {tasksView && (period === "future" || period === "next" || emptySearch) && <TaskRepeatHint />}
    </>
  );

  return (
    <>
      <nav className="tabs" aria-label="Calendar view">
        {calendarViews.map((choice) => (
          <button
            key={choice.key}
            aria-current={choice === view ? "page" : undefined}
            onClick={() =>
              choice.key === "tasks"
                ? navigate(["tasks"])
                : browse(choice.key, choice.key === "upcoming" ? today : cursor)
            }
          >
            {choice.title}
          </button>
        ))}
      </nav>
      <ListLayout
        filters={
          <ListFilters
            search={
              <SearchField
                label="Find events and tasks"
                placeholder="Title, description, location or list…"
                value={query}
                onChange={setQuery}
              />
            }
            query={query}
            count={
              [
                type,
                status,
                series,
                show !== "all" && show,
                list,
                taskStatus !== "open" && taskStatus,
                order !== "date" && order,
                period !== "any" && period,
              ].filter(Boolean).length
            }
            clear={clearFilters}
            clearLabel="Clear filters"
            fetching={fetching}
          >
            {!tasksView && (
              <ListFilterField label="Show">
                <select value={show} aria-label="Show" onChange={(e) => setShow(e.target.value)}>
                  <option value="all">Events and tasks</option>
                  <option value="events">Events only</option>
                  <option value="tasks">Tasks only</option>
                </select>
              </ListFilterField>
            )}
            {showEvents && (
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
            )}
            {showEvents && !upcoming && (
              <ListFilterField label="Event status">
                <select value={status} onChange={(event) => setStatus(event.target.value)}>
                  <option value="">All statuses</option>
                  <option value="open">Open events</option>
                  <option value="completed">Completed events</option>
                </select>
              </ListFilterField>
            )}
            {showTasks && tasksReady && (
              <SearchSelect
                label="List"
                description="Show tasks from one Google Tasks list."
                options={lists.map((row) => ({ label: row.title, value: row.id }))}
                value={list}
                onChange={setList}
                placeholder="All lists"
                clearLabel="All lists"
              />
            )}
            {showTasks && !upcoming && (
              <ListFilterField label="Task status">
                <select
                  value={taskStatus}
                  aria-label="Task status"
                  onChange={(e) => {
                    setTaskStatus(e.target.value);
                    if (period === "overdue" && e.target.value === "done") setPeriod("any");
                  }}
                >
                  <option value="open">Active</option>
                  <option value="done">Completed</option>
                  <option value="all">All statuses</option>
                </select>
              </ListFilterField>
            )}
            {showTasks && (
              <ListFilterField label="Sort tasks">
                <select
                  value={order}
                  aria-label="Sort tasks"
                  onChange={(e) => setOrder(e.target.value)}
                >
                  <option value="date">Earliest date</option>
                  <option value="deadline">Deadline first</option>
                  <option value="name">Title A–Z</option>
                  <option value="updated">Recently updated</option>
                </select>
              </ListFilterField>
            )}
            {tasksView && (
              <div className="periods" role="group" aria-label="Filter by date">
                {periods
                  .filter((option) => taskStatus !== "done" || option.key !== "overdue")
                  .map((option) => (
                    <button
                      key={option.key}
                      aria-pressed={period === option.key}
                      onClick={() => setPeriod(option.key)}
                    >
                      {option.label}
                      <span>{option.items.length}</span>
                    </button>
                  ))}
              </div>
            )}
          </ListFilters>
        }
      >
        <section className="panel list-results calendar-explore" ref={page.target} tabIndex={-1}>
          <div className="between">
            <h2>{heading}</h2>
            {!tasksView && (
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
            )}
          </div>
          {(calendarReady || tasksReady) && (
            <>
              <ListResultSummary
                items={[
                  ...(showEvents && calendarReady
                    ? [{ label: "Events", value: <span role="status">{foundEvents.length}</span> }]
                    : []),
                  ...(showTasks && tasksReady
                    ? [
                        {
                          label: tasksView && period !== "any" ? selectedPeriod.label : "Tasks",
                          value: foundTasks.length,
                        },
                      ]
                    : []),
                  ...(tasksView
                    ? [
                        {
                          label: "With deadlines",
                          description: "Tasks in these results with a separate deadline.",
                          value: foundTasks.filter((row) => row.deadline).length,
                        },
                      ]
                    : [{ label: "Time zone", value: zone }]),
                ]}
              >
                {tasksView && tasksReady && <TaskSchedules />}
                <button
                  aria-pressed={selecting}
                  disabled={!ordered.length && !selecting}
                  onClick={() => setSelecting(!selecting)}
                >
                  <ListChecks /> {selecting ? "Done selecting" : "Select"}
                </button>
                {showEvents && calendarReady && (
                  <button className="primary" onClick={() => open(newEvent(addDay ?? today))}>
                    <Plus />
                    Event
                  </button>
                )}
                {showTasks && tasksReady && (
                  <button
                    className="primary"
                    onClick={() => open(createItem(selectedList, addDay))}
                  >
                    <Plus aria-hidden />
                    Task
                  </button>
                )}
              </ListResultSummary>
              {tasksView && tasksReady && <Capture day={null} list={selectedList} />}
              {!tasksView && days >= 7 && (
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
              {foundEvents.some((event) => event.recurring) && (
                <p className="hint">Changes to recurring events apply to one occurrence.</p>
              )}
            </>
          )}
        </section>
        {tasksView ? (
          <TaskContent connect={connect}>{body}</TaskContent>
        ) : tasksReady && !calendarReady ? (
          <>
            {showEvents && !calendar.isPending && (
              <div role="alert" className="actions notice">
                {calendar.isError
                  ? "Google Calendar is unavailable. Only tasks are shown."
                  : "Connect your primary Google Calendar in Settings to see events."}
                <button disabled={calendar.isFetching} onClick={() => void calendar.refetch()}>
                  Retry
                </button>
              </div>
            )}
            {body}
          </>
        ) : tasksReady || calendarReady ? (
          body
        ) : (
          <CalendarContent calendar={calendar} connect={connect}>
            {tasksPending ? null : body}
          </CalendarContent>
        )}
      </ListLayout>
    </>
  );
}
