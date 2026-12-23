import { useContext, useState } from "react";
import {
  CalendarClock,
  Check,
  Flag,
  FolderInput,
  RotateCcw,
  Trash2,
  type LucideIcon,
} from "lucide-react";
import type { Item, Schema, TaskList } from "../../shared/types/contracts";
import { useReviewRoute } from "../../shared/lib/route";
import { shift } from "../../shared/lib/time";
import { ActionIcon } from "../../shared/ui/action-icon";
import { BatchDialog } from "../../shared/ui/batch-dialog";
import { SearchSelect } from "../../shared/ui/search-select";
import { RowCheck, SelectionBar, useRowSelection } from "../../shared/ui/selection";
import { taskKey } from "./items";
import { priorityName } from "./record-extras";
import { OriginalTasks } from "./task-schedules";
import { useUndo } from "./undo";

type Action = "complete" | "reopen" | "reschedule" | "priority" | "move" | "delete";
type Review = { action: Action; items: Item[] };
type Wording = { label: string; hint: string; title: string; button: string; done: string };

// The label names the action beside the selection, and the button repeats it after the review.
const wording: Record<Action, Wording & { icon: LucideIcon }> = {
  complete: {
    label: "Complete",
    hint: "Review and complete selected tasks",
    title: "Complete tasks",
    button: "Complete",
    done: "completed",
    icon: Check,
  },
  reopen: {
    label: "Reopen",
    hint: "Review and reopen selected tasks",
    title: "Reopen tasks",
    button: "Reopen",
    done: "reopened",
    icon: RotateCcw,
  },
  reschedule: {
    label: "Reschedule",
    hint: "Choose a date for selected tasks",
    title: "Reschedule tasks",
    button: "Reschedule",
    done: "rescheduled",
    icon: CalendarClock,
  },
  priority: {
    label: "Set priority",
    hint: "Choose a priority for selected tasks",
    title: "Set priority",
    button: "Set priority",
    done: "updated",
    icon: Flag,
  },
  move: {
    label: "Move to list",
    hint: "Choose a list for selected tasks",
    title: "Move tasks",
    button: "Move",
    done: "moved",
    icon: FolderInput,
  },
  delete: {
    label: "Delete tasks",
    hint: "Review and delete selected tasks",
    title: "Delete tasks",
    button: "Delete",
    done: "deleted",
    icon: Trash2,
  },
};

const key = (item: Item) => JSON.stringify([item.listId, item.id, item.etag]);
const tasks = (count: number) => count + (count === 1 ? " task" : " tasks");

// The value is a date, a priority or a list, whichever the action asks for. Only that field is sent.
function patch(action: Action, value: string): Schema["TaskPatchDto"] {
  switch (action) {
    case "complete":
      return { completed: true };
    case "reopen":
      return { completed: false };
    case "reschedule":
      return { dueDate: value || null };
    case "priority":
      return { priority: Number(value) };
    default:
      return { listId: value };
  }
}

export function taskChanges(items: Item[], action: Action, value: string) {
  return items.filter((item) => {
    switch (action) {
      case "complete":
        return !item.completed;
      case "reopen":
        return item.completed;
      case "reschedule":
        // A repeating task needs a date, so removing dates leaves it as it is.
        return item.dueDate !== (value || null) && (!!value || !item.recurrence);
      case "priority":
        return !!value && Number(item.priority) !== Number(value);
      case "move":
        // A subtask is always in the list of its task and moves with it.
        return !!value && item.listId !== value && !item.parentId;
      default:
        return true;
    }
  });
}

// Select matching tasks across pages. A refreshed revision drops out before it can be changed.
export function useTaskSelection(
  matching: Item[],
  scope: string,
  today: string,
  selecting: boolean,
  lists: TaskList[],
) {
  const selection = useRowSelection(
    matching.filter((item) => !item.readOnly),
    scope,
    key,
    25,
  );
  const all = useContext(OriginalTasks);
  const remember = useUndo();
  const [review, setReview] = useReviewRoute<Review>("tasks");
  const [value, setValue] = useState("");
  const { selected } = selection;
  function start(action: Action) {
    setValue(action === "reschedule" ? shift(today, 1) : "");
    setReview({ action, items: selected }, action);
  }
  function offered(action: Action) {
    switch (action) {
      case "complete":
        return selected.some((item) => !item.completed);
      case "reopen":
        return selected.some((item) => item.completed);
      case "move":
        return lists.length > 1;
      default:
        return true;
    }
  }

  function dialog({ action, items }: Review) {
    const { title, button, done } = wording[action];
    const changes = taskChanges(items, action, value);
    const chosen = new Set(items.map(taskKey));
    const subtasks = all.filter(
      (item) =>
        item.parentId &&
        chosen.has(taskKey({ listId: item.listId, id: item.parentId })) &&
        !chosen.has(taskKey(item)),
    ).length;
    return (
      <BatchDialog
        title={title}
        action={button}
        rows={changes}
        danger={action === "delete"}
        changed={items.length !== selected.length || !items.every(selection.has)}
        describe={(item) =>
          item.title + " · " + item.listName + (item.dueDate ? " · " + item.dueDate : "")
        }
        apply={(api, rows) =>
          action === "delete" ? api.deleteTasks(rows) : api.patchTasks(rows, patch(action, value))
        }
        done={(count) => tasks(count) + " " + done}
        saved={remember}
        close={(submitted) => {
          setReview(undefined);
          if (submitted) selection.clear();
        }}
      >
        {action === "reschedule" && (
          <>
            <label>
              Scheduled date
              <input type="date" value={value} onChange={(e) => setValue(e.target.value)} />
            </label>
            <div className="actions">
              <button onClick={() => setValue(today)}>Today</button>
              <button onClick={() => setValue(shift(today, 1))}>Tomorrow</button>
              <button onClick={() => setValue("")}>Remove date</button>
            </div>
            <p>
              {value ? "Only scheduled dates will change." : "Scheduled dates will be removed."}{" "}
              Deadlines stay the same.
            </p>
          </>
        )}
        {action === "priority" && (
          <div className="actions" role="group" aria-label="Priority">
            {[0, 1, 2, 3].map((level) => (
              <button
                key={level}
                aria-pressed={value === String(level)}
                onClick={() => setValue(String(level))}
              >
                {priorityName(level)}
              </button>
            ))}
          </div>
        )}
        {action === "move" && (
          <SearchSelect
            label="List"
            description="Choose the list that will hold these tasks."
            options={lists.map((list) => ({ label: list.title, value: list.id }))}
            value={value}
            onChange={setValue}
            placeholder="Find a list"
          />
        )}
        {action === "delete" ? (
          <>
            <p role="alert">
              Delete {items.length === 1 ? "this task" : "these " + tasks(items.length)}
              {subtasks > 0 &&
                " and " + subtasks + (subtasks === 1 ? " more subtask" : " more subtasks")}
              ?
            </p>
            <p>Undo stays at the bottom of the page afterwards.</p>
          </>
        ) : (
          <p>
            {changes.length} of {items.length} selected tasks will change.
          </p>
        )}
        {action === "complete" && <p>A repeating task opens again on its next date.</p>}
        {action === "reschedule" && !value && items.some((item) => item.recurrence) && (
          <p>A repeating task keeps its date, because the next one is counted from it.</p>
        )}
        {action === "move" && items.some((item) => item.parentId) && (
          <p>A subtask moves with its task and never alone.</p>
        )}
      </BatchDialog>
    );
  }

  return {
    bar: selecting && (
      <SelectionBar selection={selection} label="Select matching tasks">
        {(Object.keys(wording) as Action[]).filter(offered).map((action) => {
          const { label, hint, icon: Icon } = wording[action];
          return (
            <ActionIcon
              key={action}
              label={label}
              hint={hint}
              tone={action === "delete" ? "danger" : "default"}
              aria-haspopup="dialog"
              onClick={() => start(action)}
            >
              <Icon aria-hidden />
            </ActionIcon>
          );
        })}
      </SelectionBar>
    ),
    check: selecting
      ? (item: Item) =>
          item.readOnly ? (
            <span className="row-check" aria-hidden />
          ) : (
            <RowCheck
              label={"Select task · " + item.title}
              checked={selection.has(item)}
              disabled={selection.full && !selection.has(item)}
              onChange={() => selection.toggle(item)}
            />
          )
      : undefined,
    dialog: review && dialog(review),
  };
}
