import { useContext, useMemo, useState, type ReactNode } from "react";
import {
  CalendarCheck2,
  CalendarPlus,
  CircleCheck,
  Eye,
  Pencil,
  Repeat2,
  RotateCcw,
  Trash2,
} from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import { when, dayOf } from "../../shared/lib/time";
import type { Entry, Item } from "../../shared/types/contracts";
import { ActionIcon } from "../../shared/ui/action-icon";
import { deferEvent, deferTaskDate } from "./defer-day";
import { DeleteConfirmation } from "./editor-controls";
import { recordDestination } from "./record-route";
import { TaskDayAction } from "./task-day-action";
import { OriginalTasks, useTaskRepeat } from "./task-schedules";
import { useUndo } from "./undo";

type Props = {
  item: Entry;
  today: string;
  details?: boolean;
  fetching?: boolean;
  direct?: boolean;
  series?: () => void;
  children?: ReactNode;
};

function RepeatAction({
  item,
  today,
  disabled,
  mutation,
}: {
  item: Item;
  today?: string;
  disabled: boolean;
  mutation: ReturnType<typeof useWrite>;
}) {
  const items = useContext(OriginalTasks);
  const match = useTaskRepeat(item, items, today);
  if (!match) return null;
  const { api, write, error } = mutation;
  return (
    <TaskDayAction
      compact
      item={item}
      occurrence={match.occurrence}
      busy={disabled || match.checking || !!error}
      complete={(draft) => void write(() => api.completeTaskDay(item.id, draft))}
    />
  );
}

// Keep writes and their exact versions together whether the item is in a list or on its own page.
export function RecordActions({
  item,
  today,
  details = false,
  fetching = false,
  direct = false,
  series,
  children,
}: Props) {
  const { page, path } = useRoute();
  const { zone, date } = useLocale();
  const original = useContext(OriginalTasks);
  const mutation = useWrite();
  const { api, write, busy, error } = mutation;
  const remember = useUndo();
  const [deleting, setDeleting] = useState<Entry>();
  const destination = recordDestination(page, path, item);
  const title = item.title || "Untitled " + item.kind;
  const label = (action: string) => (details ? action : action + " · " + title);
  const task = item.kind === "task";
  const recurring = !task && item.recurring;
  const subject = recurring ? "this occurrence" : item.kind;
  const status = (item.completed ? "Reopen " : "Mark ") + subject + (item.completed ? "" : " done");
  const disabled = busy || fetching;
  const actionDate = task ? item.dueDate : when(item, zone);
  const at = actionDate ? " · " + date(actionDate) + ", " + actionDate.slice(0, 4) : "";
  const locked = item.readOnly || !item.etag;
  const changed = deleting && (deleting.etag !== item.etag || locked);
  const moved = useMemo(
    () => (item.kind === "event" ? deferEvent(item, zone) : null),
    [item, zone],
  );
  const next = task
    ? deferTaskDate(item, today)
    : moved?.startUtc
      ? dayOf(moved.startUtc, zone)
      : moved?.dueDate;
  const StatusIcon = item.completed ? RotateCcw : recurring ? CalendarCheck2 : CircleCheck;

  function complete() {
    if (item.kind === "task") {
      const next = { ...item, completed: !item.completed };
      void write(
        () => api.setTaskCompletion(item, next.completed),
        () => remember({ previous: item, next }),
        details,
      );
    } else void write(() => api.setEventCompletion(item.id, item.etag, !item.completed));
  }
  function defer() {
    if (item.kind === "task" && next) {
      const updated = { ...item, dueDate: next };
      void write(
        () => api.saveItem(updated),
        () => remember({ previous: item, next: updated }),
        details,
      );
    } else if (moved) void write(() => api.saveEvent(moved));
  }
  function remove() {
    if (!deleting || changed || disabled) return;
    void write(
      () =>
        deleting.kind === "task"
          ? api.deleteTask(deleting)
          : api.deleteEvent(deleting.id, deleting.etag),
      () => setDeleting(undefined),
      false,
    );
  }
  return (
    <>
      <div className="record-actions" role="group" aria-label={"Actions · " + title}>
        {!locked && (
          <>
            <ActionIcon
              label={label(task && !details ? "Complete or reopen" : status)}
              hint={status + at + (recurring ? ". Other dates stay unchanged." : "")}
              tone={item.completed ? "default" : "success"}
              disabled={disabled}
              onClick={complete}
            >
              <StatusIcon aria-hidden />
            </ActionIcon>
            {task && !direct && !item.completed && item.webLink && item.dueDate && (
              <RepeatAction
                item={item}
                today={details ? undefined : today}
                mutation={mutation}
                disabled={disabled}
              />
            )}
            {next && (
              <ActionIcon
                className="defer-day"
                label={label("Defer one day")}
                hint={
                  "Defer " +
                  (recurring ? "this occurrence " : "") +
                  "one day · " +
                  date(next) +
                  ", " +
                  next.slice(0, 4) +
                  (task && item.deadline ? ". Deadline stays unchanged." : "")
                }
                disabled={disabled}
                onClick={defer}
              >
                <CalendarPlus aria-hidden />
              </ActionIcon>
            )}
          </>
        )}
        {series && (
          <ActionIcon
            label={label("Show series")}
            hint="Show other dates in this series"
            onClick={series}
          >
            <Repeat2 aria-hidden />
          </ActionIcon>
        )}
        {!details && (
          <ActionIcon
            {...destination}
            replace={path.at(-2) === "overlay"}
            className="view-details"
            label={label("View details")}
            hint={"View " + item.kind + " details and activity"}
          >
            <Eye aria-hidden />
          </ActionIcon>
        )}
        {!locked && (
          <>
            <ActionIcon
              page={destination.page}
              path={[...destination.path, "edit"]}
              replace={path.at(-2) === "overlay"}
              label={label("Edit " + item.kind)}
              hint={recurring ? "Edit only this occurrence" + at : "Edit " + item.kind}
              tone={details ? "primary" : "default"}
            >
              <Pencil aria-hidden />
            </ActionIcon>
            <ActionIcon
              label={label("Delete " + subject)}
              hint={"Delete " + subject + at + ". Review before deleting."}
              tone="danger"
              disabled={disabled}
              aria-haspopup="dialog"
              onClick={() => setDeleting(item)}
            >
              <Trash2 aria-hidden />
            </ActionIcon>
          </>
        )}
        {children}
      </div>
      {deleting && (
        <DeleteConfirmation
          item={deleting}
          busy={busy}
          disabled={!!changed || fetching}
          error={changed ? "This item changed. Cancel and review its latest version." : error}
          hasChildren={
            deleting.kind === "task" && !direct
              ? original.some((t) => t.listId === deleting.listId && t.parentId === deleting.id)
              : undefined
          }
          confirm={remove}
          close={() => {
            if (!busy) setDeleting(undefined);
          }}
        />
      )}
      {details && error && !deleting && <p role="alert">{error}</p>}
    </>
  );
}
