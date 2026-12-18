import { useState } from "react";
import {
  CalendarDays,
  ChevronLeft,
  ChevronRight,
  ListChecks,
  Plus,
  RefreshCw,
  Sun,
} from "lucide-react";
import { Temporal } from "@js-temporal/polyfill";
import { useLocale } from "../../providers/preferences";
import { ContextHint, IconButton, Status } from "../../shared/ui/controls";
import { DetailLayout, ListLayout } from "../../shared/layout/page-layouts";
import { dayOf, when, shift, overlaps } from "../../shared/lib/time";
import type { Item, Routine, Run } from "../../shared/types/contracts";
import { byDate, createItem, occurrences, search } from "./items";
import { Capture, Row, Rows, type PlanningProps } from "./rows";

function EventRows({
  events,
  items,
  today,
  open,
}: { events: Item[] } & PlanningProps) {
  return (
    <>
      {events.map((event) => (
        <Row
          item={event}
          key={event.id + event.dueDate}
          today={today}
          conflict={events.some((b) => overlaps(event, b))}
          open={() => open(items.find((i) => i.id === event.id)!)}
        />
      ))}
    </>
  );
}

export function Today({
  items,
  today,
  open,
  routines,
  runs,
  go,
}: {
  routines: Routine[];
  runs: Run[];
  go: (page: "calendar" | "tasks" | "runs") => void;
} & PlanningProps) {
  const { t, zone, date, time } = useLocale();
  const events = occurrences(items, today, 1, zone);
  const tasks = items
    .filter(
      (i) =>
        !i.archived &&
        i.kind === "task" &&
        !i.completed &&
        ((when(i, zone) ?? "z") <= today || i.priority === 3),
    )
    .sort(byDate(zone));
  const now = Date.now();
  const next = events.find((i) => i.startUtc && Date.parse(i.startUtc) > now);
  const activity = runs.filter((r) => dayOf(r.scheduledUtc, zone) === today);
  const upcoming = routines
    .filter(
      (r) => !r.paused && r.nextUtc[0] && dayOf(r.nextUtc[0], zone) === today,
    )
    .sort((a, b) => a.nextUtc[0].localeCompare(b.nextUtc[0]));
  return (
    <div className="stack">
      <div className="date-line">
        <Sun />
        <strong>{date(today, true)}</strong>
        <span>{zone}</span>
      </div>
      <Capture day={today} />
      <DetailLayout
        sidebar={
          <>
            <section>
              <div className="bar">
                <h2>
                  <CalendarDays />
                  {t("Agenda", "Calendar")}
                </h2>
                <IconButton
                  label={t("Novo evento", "New event")}
                  onClick={() => open(createItem("event", today))}
                >
                  <Plus />
                </IconButton>
              </div>
              {next && (
                <p className="notice">
                  {t("Próximo às ", "Next at ")}
                  {time(next.startUtc!)} · {next.title}
                </p>
              )}
              <EventRows
                events={events}
                items={items}
                open={open}
                today={today}
              />
              {!events.length && (
                <p className="empty">
                  {t("Sem compromissos hoje.", "No events today.")}
                </p>
              )}
              <button onClick={() => go("calendar")}>
                {t("Ver agenda", "View calendar")}
                <ChevronRight />
              </button>
            </section>
            <section>
              <h2>
                <RefreshCw />
                {t("Rotinas", "Routines")}
              </h2>
              {activity.map((r) => (
                <div className="row" key={r.id}>
                  <time>{time(r.scheduledUtc)}</time>
                  <div>
                    {
                      routines.find((routine) => routine.id === r.routineId)
                        ?.name
                    }
                    <br />
                    <Status status={r.status} />
                  </div>
                </div>
              ))}
              {upcoming.map((r) => (
                <div className="row" key={r.id}>
                  <time>{time(r.nextUtc[0])}</time>
                  {r.name}
                </div>
              ))}
              {!activity.length && !upcoming.length && (
                <p className="empty">
                  {t(
                    "Nenhuma rotina programada hoje.",
                    "No routines scheduled today.",
                  )}
                </p>
              )}
              <button onClick={() => go("runs")}>
                {t("Ver execuções", "View runs")}
                <ChevronRight />
              </button>
            </section>
          </>
        }
      >
        <section>
          <div className="bar">
            <h2>
              <ListChecks />
              {t("Tarefas do dia", "Today’s tasks")}
            </h2>
            <IconButton
              label={t("Nova tarefa com detalhes", "New detailed task")}
              onClick={() => open(createItem("task", today))}
            >
              <Plus />
            </IconButton>
          </div>
          <ContextHint>
            {t(
              "Inclui atrasadas e de alta prioridade.",
              "Includes overdue and high-priority tasks.",
            )}
          </ContextHint>
          <Rows items={tasks} today={today} open={open} />
          {!tasks.length && (
            <div className="empty">
              <p>
                {t(
                  "Nenhuma tarefa pendente para hoje.",
                  "No tasks left for today.",
                )}
              </p>
              <button
                onClick={() => document.getElementById("capture")?.focus()}
              >
                {t("Adicionar uma tarefa", "Add a task")}
              </button>
            </div>
          )}
          <button onClick={() => go("tasks")}>
            {t("Todas as tarefas", "All tasks")}
            <ChevronRight />
          </button>
        </section>
      </DetailLayout>
    </div>
  );
}
export function Agenda({ items, today, open }: PlanningProps) {
  const { t, date, zone } = useLocale();
  const [view, setView] = useState<"day" | "week" | "list">("list");
  const [cursor, setCursor] = useState(today);
  const n = view === "day" ? 1 : view === "week" ? 7 : 30;
  const first =
    view === "week"
      ? shift(cursor, 1 - Temporal.PlainDate.from(cursor).dayOfWeek)
      : cursor;
  const events = occurrences(items, first, n, zone);
  const rows = Array.from({ length: n }, (_, i) => shift(first, i)).filter(
    (day) => view !== "list" || events.some((i) => i.dueDate === day),
  );
  return (
    <ListLayout
      filters={
        <>
          <div className="actions flex-wrap">
            <IconButton
              label={t("Anterior", "Previous")}
              onClick={() => setCursor(shift(cursor, -n))}
            >
              <ChevronLeft />
            </IconButton>
            <button onClick={() => setCursor(today)}>
              {t("Hoje", "Today")}
            </button>
            <IconButton
              label={t("Próximo", "Next")}
              onClick={() => setCursor(shift(cursor, n))}
            >
              <ChevronRight />
            </IconButton>
            <input
              aria-label={t("Data", "Date")}
              type="date"
              value={cursor}
              onChange={(e) => {
                if (e.target.value) setCursor(e.target.value);
              }}
            />
          </div>
          <select
            value={view}
            aria-label={t("Exibição", "View")}
            onChange={(e) => setView(e.target.value as typeof view)}
          >
            <option value="list">
              {t("Lista · 30 dias", "List · 30 days")}
            </option>
            <option value="day">{t("Dia", "Day")}</option>
            <option value="week">{t("Semana", "Week")}</option>
          </select>
          <button
            className="primary"
            onClick={() => open(createItem("event", cursor))}
          >
            <Plus />
            {t("Evento", "Event")}
          </button>
        </>
      }
    >
      <ContextHint>
        {zone} ·{" "}
        {t(
          "Calendário local. Ao abrir um evento recorrente, você edita a série inteira.",
          "Local calendar. Opening a recurring event edits the entire series.",
        )}
      </ContextHint>
      {rows.map((day) => (
        <section key={day}>
          <div className="bar">
            <h2>{date(day, true)}</h2>
            <IconButton
              label={t("Novo evento", "New event")}
              onClick={() => open(createItem("event", day))}
            >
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
        <section>
          <p>
            {t("Nenhum evento neste período.", "No events in this period.")}
          </p>
        </section>
      )}
    </ListLayout>
  );
}
export function Catalog({
  items,
  today,
  open,
  page,
}: { page: "tasks" | "inbox" | "notes" } & PlanningProps) {
  const { t, zone } = useLocale();
  const [query, setQuery] = useState("");
  const [list, setList] = useState("");
  const [state, setState] = useState("open");
  const kind = page === "notes" ? "note" : "task";
  const candidates = items.filter(
    (i) => i.kind === kind && (page !== "inbox" || !i.listName),
  );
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
            <input
              value={query}
              placeholder={t("Filtrar…", "Filter…")}
              aria-label={t("Filtrar", "Filter")}
              onChange={(e) => setQuery(e.target.value)}
              autoComplete="off"
            />
            {page !== "inbox" && (
              <select
                value={list}
                aria-label={t("Lista", "List")}
                onChange={(e) => setList(e.target.value)}
              >
                <option value="">{t("Todas as listas", "All lists")}</option>
                {lists.map((l) => (
                  <option key={l}>{l}</option>
                ))}
              </select>
            )}
            <select
              value={state}
              aria-label={t("Estado", "Status")}
              onChange={(e) => setState(e.target.value)}
            >
              <option value="open">{t("Ativas", "Active")}</option>
              {kind === "task" && (
                <option value="done">{t("Concluídas", "Completed")}</option>
              )}
              <option value="archived">{t("Arquivadas", "Archived")}</option>
            </select>
            {count > 0 && (
              <button
                onClick={() => {
                  setState("open");
                  setQuery("");
                  setList("");
                }}
              >
                {t("Limpar", "Clear")} ({count})
              </button>
            )}
            <button
              className="primary"
              onClick={() => open(createItem(kind, null))}
            >
              <Plus />
              {kind === "task" ? t("Tarefa", "Task") : t("Nota", "Note")}
            </button>
          </>
        }
      >
        <section>
          <h2>
            {kind === "task" ? t("Tarefas", "Tasks") : t("Notas", "Notes")} ·{" "}
            {visible.length}
          </h2>
          <Rows items={visible} today={today} open={open} />
          {!visible.length && (
            <p className="empty">
              {count
                ? t(
                    "Altere os filtros para ver outros resultados.",
                    "Change filters to see other results.",
                  )
                : t(
                    "Adicione o primeiro item acima.",
                    "Add your first entry above.",
                  )}
            </p>
          )}
        </section>
      </ListLayout>
    </div>
  );
}
export function SearchPanel({ items, today, open }: PlanningProps) {
  const [query, setQuery] = useState("");
  const { t } = useLocale();
  return (
    <div className="stack">
      <label>
        {t(
          "Buscar nas tarefas, notas e agenda",
          "Search tasks, notes and calendar",
        )}
        <input
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          autoComplete="off"
          data-focus
        />
      </label>
      {query.trim() && (
        <Rows items={search(items, query)} today={today} open={open} />
      )}
    </div>
  );
}
