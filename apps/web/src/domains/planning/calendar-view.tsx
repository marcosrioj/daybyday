import { useState } from "react";
import { useIsFetching } from "@tanstack/react-query";
import {
  CalendarClock,
  CalendarDays,
  CalendarOff,
  CalendarPlus,
  ChevronLeft,
  ChevronRight,
  CircleAlert,
  ListChecks,
  ListPlus,
  Plus,
  RefreshCw,
  Repeat2,
  Sparkles,
  X,
} from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { IconButton, SearchField } from "../../shared/ui/controls";
import { ListLayout } from "../../shared/layout/page-layouts";
import { ListFilterField, ListFilters } from "../../shared/ui/list-controls";
import { SearchSelect } from "../../shared/ui/search-select";
import { shift, when } from "../../shared/lib/time";
import type { CalendarRecord, Item } from "../../shared/types/contracts";
import { actionDate, byDate, createItem, isOverdue, search, taskKey } from "./items";
import { eventsOnDay, newEvent } from "./calendar";
import { CalendarContent, useCalendar } from "./google-calendar";
import { TaskContent, TaskRepeatHint, TaskSchedules } from "./google-tasks";
import { TaskListsLink } from "./task-lists";
import { ListPagination, useListPage, usePageSize } from "../../shared/ui/pagination";
import { DayStrip } from "./day-strip";
import { Capture, EventRows, TaskRows, type PlanningProps } from "./rows";
import { useAgendaSelection } from "./agenda-selection";
import { useTaskSelection } from "./task-batch";
import { calendarBase, isDay, taskPeriod } from "./planning-route";
import { useRecentTasks } from "./new-tasks";
import { useRoute } from "../../shared/lib/route";
import { conflictingIds, taskPeriods, weekStart, type TaskPeriod } from "./outlook";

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

const taskHeadings: Record<TaskPeriod, string> = {
  any: "All tasks",
  overdue: "Overdue tasks",
  new: "New tasks",
  today: "Tasks today",
  next: "Tasks in the next 7 days",
  future: "All future tasks",
  undated: "Tasks without a date",
  deadline: "Tasks with a deadline",
};

// Panels sort as text: overdue work first, then each date, then tasks without a date.
const overdueKey = "0";
const dayKey = (day: string | null) => (day ? "1" + day : "2");
const compare = (a: string, b: string) => (a < b ? -1 : a > b ? 1 : 0);

type Props = PlanningProps & { tasksPending: boolean };
type Panel = {
  key: string;
  day: string;
  overdue?: boolean;
  events: CalendarRecord[];
  tasks: Item[];
  all: number;
  late?: number;
};

export function CalendarView({ items, lists, today, open, connect, tasksPending }: Props) {
  const { date, zone } = useLocale();
  const { path, navigate } = useRoute();
  const tasksView = path[0] === "tasks";
  const listView = path[0] === "list";
  const cursor = !tasksView && isDay(path[1]) ? path[1] : today;
  const selected = path[0] === "day" && isDay(path[1]) ? path[1] : undefined;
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
  const days = listView ? 30 : 7;
  const first = listView ? cursor : weekStart(cursor);
  const last = shift(first, days - 1);
  const todayInView = first <= today && today <= last;
  const calendar = useCalendar(first, tasksView ? 1 : days);
  const fetching = useIsFetching({ queryKey: ["google-tasks"] }) > 0 || calendar.isFetching;
  const calendarReady = !!calendar.data?.connected && !calendar.isError;
  const tasksReady = lists.length > 0;
  const selectedList = lists.find((entry) => entry.id === list) ?? lists[0];
  const { fresh, updated } = useRecentTasks(tasksReady);

  // Everything that matches the search and list. Counts and shortcuts read these before the
  // view narrows them to a week, a day or a kind.
  const matchedEvents = (() => {
    if (tasksView || !calendarReady) return [] as CalendarRecord[];
    const all = calendar.data!.events;
    const conflicts = conflictingIds(all);
    return search(
      all.map((event) => ({ ...event, kind: "event" as const })),
      query,
    ).filter(
      (event) =>
        (!series || event.seriesId === series) &&
        (!status || !!event.completed === (status === "completed")) &&
        matchesType(event, type, conflicts),
    );
  })();
  const matchedTasks = series
    ? []
    : search(
        items.filter((item) => !list || item.listId === list),
        query,
      ).filter((item) => taskStatus === "all" || item.completed === (taskStatus === "done"));
  const periods = taskPeriods(matchedTasks, today, fresh);
  const selectedPeriod = periods.find((option) => option.key === period)!;
  const periodCount = (key: TaskPeriod) =>
    periods.find((option) => option.key === key)!.items.length;

  const showEvents = !tasksView && show !== "tasks";
  const showTasks = tasksView || show !== "events";
  // Overdue work gets its own panel while today is in view. Choosing another day shows that
  // day's own tasks, late or not.
  const overduePanel = !tasksView && todayInView && (!selected || selected === today) && !listView;
  const dayOfTask = (item: Item) => {
    const day = actionDate(item);
    if (tasksView) return day ?? "";
    if (!day || day < first || day > last) return null;
    if (overduePanel && isOverdue(item, today)) return null;
    return !selected || day === selected ? day : null;
  };
  const weekTasks = tasksView
    ? selectedPeriod.items
    : matchedTasks.filter(
        (item) => dayOfTask(item) !== null || (overduePanel && isOverdue(item, today)),
      );
  const foundTasks = (showTasks ? weekTasks : []).sort(orders[order]);
  const inView = selected ? eventsOnDay(matchedEvents, selected, zone) : matchedEvents;
  const foundEvents = showEvents ? inView : [];
  const conflicts = conflictingIds(foundEvents);
  const emptySearch = tasksView && !foundTasks.length && !!query.trim();
  const completedMatches =
    emptySearch && taskStatus === "open"
      ? search(
          items.filter((item) => !list || item.listId === list),
          query,
        ).filter((item) => item.completed).length
      : 0;

  const scope = JSON.stringify([
    path[0] ?? "week",
    first,
    selected,
    period,
    query,
    type,
    status,
    show,
    list,
    taskStatus,
    order,
    series,
    zone,
  ]);
  // Copying an agenda still covers all matches. Count a multi-day event only once per page.
  const selectionScope = scope + selecting;
  const selection = useAgendaSelection(foundEvents, selectionScope, selecting);
  const taskSelection = useTaskSelection(foundTasks, selectionScope, today, selecting);
  const preference = usePageSize("calendar");
  const overdueTask = (task: Item) => overduePanel && isOverdue(task, today);
  const ordered = [
    ...foundEvents.map((event) => ({
      kind: "event" as const,
      key: dayKey(when(event, zone) ?? ""),
      event,
    })),
    ...foundTasks.map((task) => ({
      kind: "task" as const,
      key: overdueTask(task) ? overdueKey : dayKey(dayOfTask(task) || null),
      task,
    })),
  ].sort((a, b) => compare(a.key, b.key) || Number(a.kind === "task") - Number(b.kind === "task"));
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

  const panels: Panel[] = [];
  if (tasksView) {
    const dates = [...new Set(visibleTasks.map((task) => dayOfTask(task) ?? ""))].sort((a, b) =>
      compare(dayKey(a || null), dayKey(b || null)),
    );
    for (const day of dates)
      panels.push({
        key: day || "undated",
        day,
        events: [],
        tasks: visibleTasks.filter((task) => (dayOfTask(task) ?? "") === day),
        all: 0,
      });
  } else {
    const late = visibleTasks.filter(overdueTask);
    if (late.length)
      panels.push({
        key: "overdue",
        day: "",
        overdue: true,
        events: [],
        tasks: late,
        all: late.length,
      });
    const dates = selected ? [selected] : Array.from({ length: days }, (_, i) => shift(first, i));
    for (const day of dates) {
      const events = eventsOnDay(foundEvents, day, zone);
      const tasks = foundTasks.filter((task) => dayOfTask(task) === day);
      const shownEvents = events.filter((event) => visibleEvents.has(event.id));
      const shownTasks = visibleTasks.filter((task) => dayOfTask(task) === day);
      const all = events.length + tasks.length;
      const late = foundTasks.filter(
        (task) => overdueTask(task) && actionDate(task) === day,
      ).length;
      const quiet = !all && (!!selected || (!filters && days <= 7 && page.page === 1));
      if (shownEvents.length || shownTasks.length || quiet)
        panels.push({ key: day, day, events: shownEvents, tasks: shownTasks, all, late });
    }
  }

  const strip = Array.from({ length: tasksView || listView ? 0 : days }, (_, index) => {
    const day = shift(first, index);
    const dated = matchedTasks.filter((task) => actionDate(task) === day);
    return {
      day,
      events: eventsOnDay(matchedEvents, day, zone).length,
      tasks: dated.length,
      overdue: dated.filter((task) => isOverdue(task, today)).length,
      fresh: dated.filter((task) => !task.completed && fresh.has(taskKey(task))).length,
    };
  });
  const range =
    date(first) +
    (first.slice(0, 4) !== last.slice(0, 4) ? " " + first.slice(0, 4) : "") +
    " – " +
    date(last) +
    " " +
    last.slice(0, 4);
  const heading = tasksView ? taskHeadings[period] : range;
  const addDay = tasksView ? null : (selected ?? (todayInView ? today : first));

  function browse(view: string, day: string, replace = false) {
    const parts = [view, day];
    if (series) parts.push("series", series);
    navigate(parts, replace);
  }
  const move = (to: string) => isDay(to) && browse(listView ? "list" : "week", to);
  const chooseDay = (day: string) =>
    selected === day ? browse("week", first, true) : browse("day", day, true);
  const setPeriod = (key: TaskPeriod) => navigate(key === "any" ? ["tasks"] : ["tasks", key]);
  const focus = (key: TaskPeriod) => (period === key ? browse("week", today) : setPeriod(key));
  function clearFilters() {
    setQuery("");
    setType("");
    setStatus("");
    setShow("all");
    setList("");
    setTaskStatus("open");
    setOrder("date");
    if (series) navigate(["week", first]);
    else if (tasksView && period !== "any") navigate(["tasks"]);
  }
  function showSeries(event: CalendarRecord) {
    if (!event.seriesId) return;
    setQuery("");
    setType("");
    setStatus("");
    navigate([...(listView ? base : ["list", first]), "series", event.seriesId]);
  }

  const body = (
    <>
      {selection.bar}
      {selection.dialog}
      {taskSelection.bar}
      {taskSelection.dialog}
      {panels.map(({ key, day, overdue, events, tasks, late = 0 }) => {
        const empty = !events.length && !tasks.length;
        const name = day ? date(day, true) : "No date";
        return (
          <section
            className="panel day-panel"
            key={key}
            data-today={(day && day === today) || undefined}
            data-overdue={overdue || undefined}
            data-selected={(!!selected && day === selected) || undefined}
            data-empty={empty || undefined}
          >
            <div className="bar">
              <h2>
                {overdue ? (
                  <>
                    <CircleAlert aria-hidden /> Overdue tasks
                    <span className="badge red">{tasks.length}</span>
                  </>
                ) : (
                  name
                )}
                {day === today && <span className="badge blue">Today</span>}
              </h2>
              {empty && (
                <p className="day-empty">
                  {late
                    ? late + " overdue " + (late === 1 ? "task is" : "tasks are") + " listed above."
                    : "Nothing scheduled."}
                </p>
              )}
              {!overdue && (
                <div className="actions add-entries">
                  {showEvents && calendarReady && day && (
                    <button
                      className="quiet add-entry"
                      data-kind="event"
                      aria-label={"New event · " + name}
                      title={"New event · " + name}
                      onClick={() => open(newEvent(day))}
                    >
                      <CalendarPlus aria-hidden />
                      <span>Event</span>
                    </button>
                  )}
                  {showTasks && tasksReady && (
                    <button
                      className="quiet add-entry"
                      data-kind="task"
                      aria-label={"New task · " + name}
                      title={"New task · " + name}
                      onClick={() => open(createItem(selectedList, day || null))}
                    >
                      <ListPlus aria-hidden />
                      <span>Task</span>
                    </button>
                  )}
                </div>
              )}
            </div>
            <EventRows
              check={selection.check}
              events={events}
              today={today}
              open={open}
              conflicts={conflicts}
              onSeries={series ? undefined : showSeries}
            />
            <TaskRows
              items={tasks}
              fresh={fresh}
              updated={updated}
              check={taskSelection.check}
              today={today}
              open={open}
            />
          </section>
        );
      })}
      {!panels.length && (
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
      {listView && (
        <button className="inline-link next-period" onClick={() => move(shift(first, days))}>
          Next 30 days <ChevronRight />
        </button>
      )}
      {tasksView && (period === "future" || period === "next" || emptySearch) && <TaskRepeatHint />}
    </>
  );

  const shortcuts: { key: TaskPeriod; icon: typeof CircleAlert; label: string; kind: string }[] = [
    { key: "overdue", icon: CircleAlert, label: "Overdue", kind: "overdue" },
    { key: "new", icon: Sparkles, label: "New", kind: "new" },
    { key: "undated", icon: CalendarOff, label: "No date", kind: "undated" },
  ];
  const visibleEntries = (kind: "event" | "task") =>
    kind === "event"
      ? (selected ? eventsOnDay(matchedEvents, selected, zone) : matchedEvents).length
      : matchedTasks.filter((task) => dayOfTask(task) !== null || overdueTask(task)).length;

  return (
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
          {tasksReady && !series && (
            <ListFilterField label="Task dates">
              <select
                value={tasksView ? period : "week"}
                aria-label="Task dates"
                onChange={(e) =>
                  e.target.value === "week"
                    ? browse("week", today)
                    : setPeriod(e.target.value as TaskPeriod)
                }
              >
                <option value="week">By week</option>
                {periods.map((option) => (
                  <option key={option.key} value={option.key}>
                    {option.key === "any" ? "All dates" : option.label}
                  </option>
                ))}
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
          {showEvents && (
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
          {showTasks && (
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
        </ListFilters>
      }
    >
      <section
        className="panel list-results calendar-explore"
        ref={page.target}
        tabIndex={-1}
        data-view={tasksView ? "tasks" : listView ? "series" : "week"}
      >
        <div className="between calendar-head">
          <div className="calendar-title">
            <h2>{heading}</h2>
            {!tasksView && todayInView && !listView && (
              <span className="badge blue">This week</span>
            )}
            {!tasksView && <p className="hint">Times shown in {zone}</p>}
          </div>
          {tasksView ? (
            <div className="actions calendar-controls">
              <button onClick={() => browse("week", today)}>
                <ChevronLeft aria-hidden />
                Back to the week
              </button>
            </div>
          ) : (
            <div className="actions calendar-controls">
              <IconButton
                label={listView ? "Previous 30 days" : "Previous week"}
                onClick={() => move(shift(first, -days))}
              >
                <ChevronLeft />
              </IconButton>
              <button onClick={() => move(today)}>Today</button>
              <IconButton
                label={listView ? "Next 30 days" : "Next week"}
                onClick={() => move(shift(first, days))}
              >
                <ChevronRight />
              </IconButton>
              <input
                aria-label="Date"
                type="date"
                value={selected ?? cursor}
                onChange={(e) => {
                  if (isDay(e.target.value)) browse(listView ? "list" : "day", e.target.value);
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
            <div className="overview-bar">
              {!tasksView && !series && (
                <div className="kind-filters" role="group" aria-label="Show">
                  {calendarReady && (
                    <button
                      className="kind-chip"
                      data-kind="event"
                      aria-pressed={show === "events"}
                      onClick={() => setShow(show === "events" ? "all" : "events")}
                    >
                      <CalendarClock aria-hidden />
                      Events
                      <span role="status">{visibleEntries("event")}</span>
                    </button>
                  )}
                  {tasksReady && (
                    <button
                      className="kind-chip"
                      data-kind="task"
                      aria-pressed={show === "tasks"}
                      onClick={() => setShow(show === "tasks" ? "all" : "tasks")}
                    >
                      <ListChecks aria-hidden />
                      Tasks
                      <span>{visibleEntries("task")}</span>
                    </button>
                  )}
                </div>
              )}
              {tasksReady && !series && (
                <div className="kind-filters" role="group" aria-label="Task shortcuts">
                  {shortcuts
                    .filter(({ key }) => key !== "overdue" || taskStatus !== "done")
                    .map(({ key, icon: Icon, label, kind }) => (
                      <button
                        key={key}
                        className="kind-chip"
                        data-kind={kind}
                        data-alert={(key === "overdue" && periodCount(key) > 0) || undefined}
                        aria-pressed={period === key}
                        onClick={() => focus(key)}
                      >
                        <Icon aria-hidden />
                        {label}
                        <span>{periodCount(key)}</span>
                      </button>
                    ))}
                </div>
              )}
              <div className="actions overview-actions">
                {tasksReady && <TaskSchedules />}
                {tasksReady && <TaskListsLink />}
                <button
                  aria-pressed={selecting}
                  disabled={!ordered.length && !selecting}
                  onClick={() => setSelecting(!selecting)}
                >
                  <ListChecks /> {selecting ? "Done selecting" : "Select"}
                </button>
                {calendarReady && !tasksView && (
                  <button className="primary" onClick={() => open(newEvent(addDay ?? today))}>
                    <Plus />
                    Event
                  </button>
                )}
                {tasksReady && (
                  <button
                    className="primary"
                    onClick={() => open(createItem(selectedList, addDay))}
                  >
                    <Plus aria-hidden />
                    Task
                  </button>
                )}
              </div>
            </div>
            {!tasksView && !listView && (
              <>
                <DayStrip today={today} days={strip} selected={selected} choose={chooseDay} />
                <p className="day-hint" aria-live="polite">
                  {selected ? (
                    <>
                      <span>
                        Showing only <strong>{date(selected, true)}</strong>
                      </span>
                      <button className="inline-link" onClick={() => chooseDay(selected)}>
                        <X aria-hidden /> Show the whole week
                      </button>
                    </>
                  ) : (
                    "Select a day to show only that day. Select it again to see the whole week."
                  )}
                </p>
              </>
            )}
            {tasksView && period === "new" && (
              <p className="hint">
                Tasks created in the last 2 hours from DayByDay, Gmail sorting or MCP clients. Tasks
                added directly in Google Tasks do not appear here.
              </p>
            )}
            {tasksReady &&
              (!tasksView || period === "undated" || period === "any" || period === "new") && (
                <Capture
                  day={tasksView ? null : addDay}
                  list={selectedList}
                  when={tasksView ? undefined : addDay === today ? "today" : date(addDay!, true)}
                />
              )}
            {series && (
              <button className="series-filter" onClick={() => navigate(["week", first])}>
                <Repeat2 />
                Series ·{" "}
                {matchedEvents.find((event) => event.seriesId === series)?.title ??
                  "Selected series"}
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
          {!calendar.isPending && (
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
  );
}
