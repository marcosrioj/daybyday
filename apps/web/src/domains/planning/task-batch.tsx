import { ListTable } from "../../shared/ui/list-controls";
import { useState } from "react";
import { CalendarClock, Check, RotateCcw } from "lucide-react";
import type { Item } from "../../shared/types/contracts";
import { useReviewRoute } from "../../shared/lib/route";
import { shift } from "../../shared/lib/time";
import { ActionIcon } from "../../shared/ui/action-icon";
import { BatchDialog } from "../../shared/ui/batch-dialog";
import { RowCheck, SelectionBar, useRowSelection } from "../../shared/ui/selection";
import { TaskRow, type PlanningProps } from "./rows";

type Action = "Complete" | "Reopen" | "Reschedule";
type Review = { action: Action; items: Item[] };
type Props = Pick<PlanningProps, "items" | "open" | "today"> & { page: number };

const key = (item: Item) => JSON.stringify([item.listId, item.id, item.etag]);

export function TaskPageRows({ items, open, today, page }: Props) {
  const selection = useRowSelection(
    items.filter((item) => !item.readOnly),
    String(page),
    key,
    25,
  );
  const [review, setReview] = useReviewRoute<Review>("tasks");
  const [date, setDate] = useState("");
  const { selected } = selection;
  function start(action: Action) {
    setDate(shift(today, 1));
    setReview({ action, items: selected }, action.toLowerCase());
  }
  const changes =
    review?.items.filter((item) =>
      review.action === "Reschedule"
        ? item.dueDate !== (date || null)
        : item.completed !== (review.action === "Complete"),
    ) ?? [];
  return (
    <>
      <SelectionBar selection={selection} label="Select this page">
        {selected.some((item) => !item.completed) && (
          <ActionIcon
            label="Complete"
            hint="Review and complete selected tasks"
            aria-haspopup="dialog"
            onClick={() => start("Complete")}
          >
            <Check aria-hidden />
          </ActionIcon>
        )}
        {selected.some((item) => item.completed) && (
          <ActionIcon
            label="Reopen"
            hint="Review and reopen selected tasks"
            aria-haspopup="dialog"
            onClick={() => start("Reopen")}
          >
            <RotateCcw aria-hidden />
          </ActionIcon>
        )}
        <ActionIcon
          label="Reschedule"
          hint="Choose a date for selected tasks"
          aria-haspopup="dialog"
          onClick={() => start("Reschedule")}
        >
          <CalendarClock aria-hidden />
        </ActionIcon>
      </SelectionBar>
      {!!items.length && (
        <ListTable
          label="Tasks"
          className="task-table"
          columns={["Task", "List", "Scheduled", "Deadline", "Actions"]}
        >
          {items.map((item) => (
            <TaskRow
              key={key(item)}
              item={item}
              open={open}
              today={today}
              check={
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
              }
            />
          ))}
        </ListTable>
      )}
      {review && (
        <BatchDialog
          title={review.action + " tasks"}
          action={review.action}
          rows={changes}
          changed={review.items.length !== selected.length || !review.items.every(selection.has)}
          describe={(item) =>
            item.title + " · " + item.listName + (item.dueDate ? " · " + item.dueDate : "")
          }
          apply={(api, item) =>
            review.action === "Reschedule"
              ? api.saveItem({ ...item, dueDate: date || null })
              : api.setTaskCompletion(item, review.action === "Complete")
          }
          close={(submitted) => {
            setReview(undefined);
            if (submitted) selection.clear();
          }}
        >
          {review.action === "Reschedule" && (
            <>
              <label>
                Scheduled date
                <input type="date" value={date} onChange={(e) => setDate(e.target.value)} />
              </label>
              <div className="actions">
                <button onClick={() => setDate(today)}>Today</button>
                <button onClick={() => setDate(shift(today, 1))}>Tomorrow</button>
                <button onClick={() => setDate("")}>Remove date</button>
              </div>
              <p>
                {date ? "Only scheduled dates will change." : "Scheduled dates will be removed."}{" "}
                Deadlines stay the same.
              </p>
            </>
          )}
          <p>
            {changes.length} of {review.items.length} selected tasks will change in Google Tasks.
          </p>
          {review.action === "Complete" && (
            <p>Google may create the next occurrence of a repeating task.</p>
          )}
        </BatchDialog>
      )}
    </>
  );
}
