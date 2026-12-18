import { SearchSelect } from "../../shared/ui/search-select";
import { useIsFetching } from "@tanstack/react-query";
import { ListFilters, ListFilterField, ListResultSummary } from "../../shared/ui/list-controls";
import { useState } from "react";
import { Plus } from "lucide-react";
import { SearchField } from "../../shared/ui/controls";
import { ListLayout } from "../../shared/layout/page-layouts";
import type { Item } from "../../shared/types/contracts";
import { byDate, createItem, search } from "./items";
import { taskPeriod } from "./planning-route";
import { useRoute } from "../../shared/lib/route";
import { taskPeriods, type TaskPeriod } from "./outlook";
import { Capture, type PlanningProps } from "./rows";
import { Paged } from "./results";
import { TaskPageRows } from "./task-batch";
import { TaskRepeatHint, TaskSchedules } from "./google-tasks";

const orders: Record<string, (a: Item, b: Item) => number> = {
  date: byDate,
  deadline: (a, b) => (a.deadline ?? "z").localeCompare(b.deadline ?? "z") || byDate(a, b),
  name: (a, b) => a.title.localeCompare(b.title),
  updated: (a, b) => (b.updatedUtc ?? "").localeCompare(a.updatedUtc ?? "") || byDate(a, b),
};

type Props = PlanningProps & { page: "tasks" | "inbox" };

export function Catalog({ items, today, open, page, lists }: Props) {
  const fetching = useIsFetching({ queryKey: ["google-tasks"] }) > 0;
  const [query, setQuery] = useState("");
  const [list, setList] = useState("");
  const [state, setState] = useState("open");
  const [order, setOrder] = useState("date");
  const { path, navigate } = useRoute();
  const period = taskPeriod(path);
  const setPeriod = (key: TaskPeriod) => navigate(key === "any" ? [] : [key]);
  const selected = lists.find((entry) => entry.id === list) ?? lists[0];
  const candidates = items.filter(
    (item) => (page !== "inbox" || item.listId === lists[0].id) && (!list || item.listId === list),
  );
  const matches = search(candidates, query);
  const periods = taskPeriods(
    matches.filter((item) => state === "all" || item.completed === (state === "done")),
    today,
  );
  const selectedPeriod = periods.find((option) => option.key === period)!;
  const visible = selectedPeriod.items.sort(orders[order]);
  const emptySearch = !visible.length && !!query.trim();
  const completedMatches =
    emptySearch && state === "open" ? matches.filter((item) => item.completed).length : 0;
  const count = [list, state !== "open", period !== "any", order !== "date"].filter(Boolean).length;
  function clear() {
    setState("open");
    setQuery("");
    setList("");
    setOrder("date");
    setPeriod("any");
  }
  return (
    <ListLayout
      filters={
        <ListFilters
          query={query}
          count={count}
          clear={clear}
          fetching={fetching}
          search={
            <SearchField
              label="Filter"
              placeholder="Filter tasks…"
              value={query}
              onChange={setQuery}
            />
          }
        >
          {page !== "inbox" && (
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
          <ListFilterField label="Status">
            <select
              value={state}
              aria-label="Status"
              onChange={(e) => {
                setState(e.target.value);
                if (period === "overdue" && e.target.value === "done") setPeriod("any");
              }}
            >
              <option value="open">Active</option>
              <option value="done">Completed</option>
              <option value="all">All statuses</option>
            </select>
          </ListFilterField>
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
          <div className="periods" role="group" aria-label="Filter by date">
            {periods
              .filter((option) => state !== "done" || option.key !== "overdue")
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
        </ListFilters>
      }
    >
      <section className="panel list-results">
        <ListResultSummary
          items={[
            { label: period === "any" ? "Tasks" : selectedPeriod.label, value: visible.length },
            {
              label: "With deadlines",
              description: "Tasks in these results with a separate deadline.",
              value: visible.filter((row) => row.deadline).length,
            },
          ]}
        >
          <TaskSchedules />
          <button className="primary" onClick={() => open(createItem(selected, null))}>
            <Plus aria-hidden />
            Task
          </button>
        </ListResultSummary>
        <Capture day={null} list={selected} />
        <Paged
          name={page}
          key={JSON.stringify([page, list, query, state, period, order])}
          items={visible}
        >
          {(slice, index) => <TaskPageRows items={slice} page={index} open={open} today={today} />}
        </Paged>
        {!visible.length && !completedMatches && (
          <p className="empty">
            {count || query.trim()
              ? "Change filters to see other results."
              : items.length
                ? "No active tasks."
                : "Add your first entry above."}
          </p>
        )}
        {completedMatches > 0 && (
          <button
            className="inline-link"
            onClick={() => {
              setPeriod("any");
              setState("done");
            }}
          >
            Show completed matches across all dates ({completedMatches})
          </button>
        )}
        {(period === "future" || period === "next" || emptySearch) && <TaskRepeatHint />}
      </section>
    </ListLayout>
  );
}
