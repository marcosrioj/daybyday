import { useUndo } from "./undo";
import { useState, type FormEvent } from "react";
import {
  CalendarClock,
  Check,
  ChevronRight,
  Circle,
  Flag,
  Notebook,
  Plus,
  TimerReset,
} from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/vault";
import { IconButton } from "../../shared/ui/controls";
import type { Item } from "../../shared/types/contracts";
import { asInstant, local, shift, when } from "../../shared/lib/time";
import { createItem } from "./items";

export type PlanningProps = {
  items: Item[];
  today: string;
  open: (item: Item) => void;
};
export function Capture({ day }: { day: string | null }) {
  const { t } = useLocale();
  const { api, busy, error, write } = useWrite();
  const [key, setKey] = useState(() => crypto.randomUUID());
  const [title, setTitle] = useState("");
  function submit(e: FormEvent) {
    e.preventDefault();
    if (!title.trim() || busy) return;
    const draft = { ...createItem("task", day, title.trim()), id: key };
    void write(
      () => api.saveItem(draft),
      () => {
        setTitle("");
        setKey(crypto.randomUUID());
        document.getElementById("capture")?.focus();
      },
    );
  }
  return (
    <div>
      <form className="capture" onSubmit={submit} autoComplete="off">
        <Plus />
        <input
          id="capture"
          aria-label={t("Nova tarefa", "New task")}
          placeholder={t("Adicionar tarefa…", "Add a task…")}
          value={title}
          onChange={(e) => {
            setTitle(e.target.value);
            setKey(crypto.randomUUID());
          }}
          maxLength={240}
          required
          readOnly={busy}
        />
        <button className="primary" disabled={!title.trim() || busy}>
          {t("Adicionar", "Add")}
        </button>
      </form>
      {error && <p role="alert">{error}</p>}
    </div>
  );
}

export function Row({
  item,
  today,
  open,
  conflict = false,
}: { item: Item; conflict?: boolean } & Omit<PlanningProps, "items">) {
  const { api, busy, write } = useWrite();
  const { t, zone, date, time } = useLocale();

  const remember = useUndo();
  const day = when(item, zone);
  const overdue =
    !!day && day < today && !item.completed && item.kind === "task";
  const edit = () => open(item);
  function update(changes: Partial<Item>) {
    const reversible = item.recurrence === "none";
    void write(
      () => api.saveItem({ ...item, ...changes, version: item.version }),
      () => {
        if (reversible) remember(item);
      },
      !reversible,
    );
  }
  function defer() {
    const dueDate = shift(day && day > today ? day : today, 1);
    try {
      const startUtc = item.startUtc
        ? asInstant(
            dueDate,
            local(item.startUtc, zone).toPlainTime().toString(),
            zone,
          )
        : null;
      update({ dueDate, startUtc });
    } catch {
      edit();
    }
  }
  return (
    <div className={"row " + (item.completed ? "done" : "")}>
      {item.kind === "task" ? (
        <IconButton
          label={
            t("Concluir ou reabrir", "Complete or reopen") + " · " + item.title
          }
          aria-pressed={item.completed}
          disabled={busy}
          onClick={() => update({ completed: !item.completed })}
        >
          {item.completed ? <Check /> : <Circle />}
        </IconButton>
      ) : item.kind === "note" ? (
        <Notebook />
      ) : (
        <CalendarClock />
      )}
      <button className="title" onClick={edit}>
        <strong>{item.title}</strong>
        <span className="meta">
          {item.kind === "event" && <span>{t("Local", "Local")}</span>}
          {day && (
            <span className={overdue ? "danger" : ""}>
              {overdue && t("Atrasada · ", "Overdue · ")}
              {day === today ? t("Hoje", "Today") : date(day)}{" "}
              {item.startUtc
                ? time(item.startUtc)
                : item.kind === "event"
                  ? t("Dia inteiro", "All day")
                  : ""}
              {item.endUtc && " – " + time(item.endUtc)}
            </span>
          )}
          {item.listName && <span>{item.listName}</span>}
          {item.tags && <span>{item.tags}</span>}
          {item.priority > 0 && (
            <span className="flag">
              <Flag />
              {item.priority}
            </span>
          )}
          {conflict && (
            <span className="danger">{t("Conflito", "Conflict")}</span>
          )}
        </span>
      </button>
      {item.kind === "task" && !item.completed && !item.archived ? (
        <IconButton
          label={t("Adiar um dia", "Defer one day")}
          onClick={defer}
          disabled={busy}
        >
          <TimerReset />
        </IconButton>
      ) : (
        <IconButton label={t("Detalhes", "Details")} onClick={edit}>
          <ChevronRight />
        </IconButton>
      )}
    </div>
  );
}
export function Rows({
  items,
  today,
  open,
}: { items: Item[] } & PlanningProps) {
  return (
    <>
      {items.map((item) => (
        <Row key={item.id} item={item} today={today} open={open} />
      ))}
    </>
  );
}
