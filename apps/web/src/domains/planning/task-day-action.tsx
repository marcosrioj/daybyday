import { CalendarCheck2 } from "lucide-react";
import { ActionIcon } from "../../shared/ui/action-icon";
import { useId } from "react";
import type { Item, Schema } from "../../shared/types/contracts";
import { isDay } from "./planning-route";

type Props = {
  item: Item;
  occurrence: Schema["GoogleTaskOccurrenceDto"];
  busy: boolean;
  dirty?: boolean;
  compact?: boolean;
  complete: (request: Schema["GoogleTaskDayRequestDto"]) => void;
};

// Only use the date supplied by the server. Never parse the displayed repeat text.
export function TaskDayAction({ item, occurrence, busy, dirty, compact, complete }: Props) {
  const hint = useId();
  const { etag, listId, dueDate } = item;
  const { nextDate } = occurrence;
  if (
    item.completed ||
    item.readOnly ||
    item.parentId ||
    item.deadline ||
    !item.title.trim() ||
    !occurrence.recurrence ||
    !dueDate ||
    !nextDate ||
    !isDay(nextDate) ||
    nextDate <= dueDate
  )
    return null;
  const button = (
    <ActionIcon
      label="Mark this day’s task as done"
      hint={"Complete only " + dueDate + " after checking that " + nextDate + " is open."}
      tone="primary"
      aria-describedby={compact ? undefined : hint}
      disabled={busy || dirty}
      onClick={() => complete({ etag, listId, dueDate, nextDate })}
    >
      <CalendarCheck2 aria-hidden />
    </ActionIcon>
  );
  if (compact) return button;
  return (
    <div className="actions task-day-action">
      <p className="hint" id={hint}>
        {dirty ? (
          "Save or discard your edits before completing this day."
        ) : (
          <>
            Scheduled · <time dateTime={dueDate}>{dueDate}</time> · Next date ·{" "}
            <strong>
              <time dateTime={nextDate}>{nextDate}</time>
            </strong>
            <br />
            DayByDay checks the next occurrence in Google Tasks, then completes only the selected
            date. It won’t create a copy.
          </>
        )}
      </p>
      {button}
    </div>
  );
}
