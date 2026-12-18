import { useState } from "react";
import { ListChecks } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useReviewRoute } from "../../shared/lib/route";
import { shift } from "../../shared/lib/time";
import type { CalendarRecord } from "../../shared/types/contracts";
import { CopyRow } from "../../shared/ui/copy-row";
import { Dialog } from "../../shared/ui/controls";
import { RowCheck, SelectionBar, useRowSelection } from "../../shared/ui/selection";

export function useAgendaSelection(events: CalendarRecord[], scope: string) {
  const [selecting, setSelecting] = useState(false);
  const selection = useRowSelection(events, scope, (event) =>
    JSON.stringify([event.id, event.etag]),
  );
  const [preview, setPreview] = useReviewRoute<CalendarRecord[]>("agenda");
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

  return {
    toggle: (
      <button
        aria-pressed={selecting}
        disabled={!events.length && !selecting}
        onClick={() => {
          selection.clear();
          setSelecting(!selecting);
        }}
      >
        <ListChecks /> {selecting ? "Done selecting" : "Select events"}
      </button>
    ),
    bar: selecting && (
      <SelectionBar label="Select matching events" selection={selection}>
        <button onClick={() => setPreview(selection.selected)}>Preview agenda</button>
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
    dialog: preview && (
      <Dialog title="Copy agenda" close={() => setPreview(undefined)}>
        <div className="stack agenda-preview">
          <p>Check the titles and times before copying to your clipboard.</p>
          <CopyRow label="agenda" value={[zone, ...preview.map(line)].join("\n")} />
          <button onClick={() => setPreview(undefined)}>Done</button>
        </div>
      </Dialog>
    ),
  };
}
