import { Trash2 } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useReviewRoute } from "../../shared/lib/route";
import { shift } from "../../shared/lib/time";
import type { CalendarRecord } from "../../shared/types/contracts";
import { ActionIcon } from "../../shared/ui/action-icon";
import { BatchDialog } from "../../shared/ui/batch-dialog";
import { CopyRow } from "../../shared/ui/copy-row";
import { Dialog } from "../../shared/ui/controls";
import { RowCheck, SelectionBar, useRowSelection } from "../../shared/ui/selection";
import { GuestNote } from "./editor-controls";
import { useUndo } from "./undo";

const most = 25;
const eventCount = (count: number) => count + (count === 1 ? " event" : " events");

// One selection mode serves events and tasks. The page owns the switch.
export function useAgendaSelection(events: CalendarRecord[], scope: string, selecting: boolean) {
  const selection = useRowSelection(events, scope, (event) =>
    JSON.stringify([event.id, event.etag]),
  );
  const { selected } = selection;
  const remember = useUndo();
  const [preview, setPreview] = useReviewRoute<CalendarRecord[]>("agenda");
  const [deleting, setDeleting] = useReviewRoute<CalendarRecord[]>("events");
  const { zone, stamp } = useLocale();

  function line(event: CalendarRecord) {
    const schedule =
      event.startUtc && event.endUtc
        ? stamp(event.startUtc) + " – " + stamp(event.endUtc)
        : event.dueDate +
          (event.endDate && shift(event.endDate, -1) !== event.dueDate
            ? " – " + shift(event.endDate, -1)
            : "") +
          " · All day";
    return schedule + " · " + (event.title || "Untitled event");
  }

  function deletion(items: CalendarRecord[]) {
    const rows = items.filter((event) => !event.readOnly);
    const kept = items.length - rows.length;
    return (
      <BatchDialog
        title="Delete events"
        action="Delete"
        danger
        rows={rows}
        changed={items.length !== selected.length || !items.every(selection.has)}
        disabled={rows.length > most}
        describe={line}
        apply={(api, rows) => api.deleteEvents(rows)}
        done={(count) => eventCount(count) + " deleted"}
        saved={remember}
        close={(submitted) => {
          setDeleting(undefined);
          if (submitted) selection.clear();
        }}
      >
        {rows.length > most ? (
          <p role="alert">
            Delete up to {most} events at once. Cancel and select fewer of the {rows.length}.
          </p>
        ) : (
          <>
            <p role="alert">
              Delete {rows.length === 1 ? "this event" : "these " + eventCount(rows.length)}?
            </p>
            <p>Undo stays at the bottom of the page afterwards.</p>
          </>
        )}
        {kept > 0 && (
          <p>{kept === 1 ? "1 read-only event stays." : kept + " read-only events stay."}</p>
        )}
        {rows.some((event) => event.recurring) && <p>Other dates of a repeating event stay.</p>}
        {rows.some((event) => Number(event.attendeeCount) > 0) && <GuestNote />}
      </BatchDialog>
    );
  }

  return {
    bar: selecting && (
      <SelectionBar label="Select matching events" selection={selection}>
        <button onClick={() => setPreview(selected)}>Preview agenda</button>
        {selected.some((event) => !event.readOnly) && (
          <ActionIcon
            label="Delete events"
            hint="Review and delete selected events"
            tone="danger"
            aria-haspopup="dialog"
            onClick={() => setDeleting(selected, "delete")}
          >
            <Trash2 aria-hidden />
          </ActionIcon>
        )}
      </SelectionBar>
    ),
    check: selecting
      ? (event: CalendarRecord) => (
          <RowCheck
            checked={selection.has(event)}
            label={"Select event · " + event.title}
            onChange={() => selection.toggle(event)}
          />
        )
      : undefined,
    dialog: preview ? (
      <Dialog title="Copy agenda" close={() => setPreview(undefined)}>
        <div className="stack agenda-preview">
          <p>Check the titles and times before copying to your clipboard.</p>
          <CopyRow label="agenda" value={[zone, ...preview.map(line)].join("\n")} />
          <button onClick={() => setPreview(undefined)}>Done</button>
        </div>
      </Dialog>
    ) : (
      deleting && deletion(deleting)
    ),
  };
}
