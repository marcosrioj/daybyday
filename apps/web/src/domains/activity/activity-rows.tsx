import { ChevronRight, Diff } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { sourceLabel } from "../../shared/lib/source";
import type { Activity } from "../../shared/types/contracts";
import { Status } from "../../shared/ui/controls";
import { actionIcon, actions } from "./activity-labels";

// A row reads left to right on a wide screen and stacks on a phone. Its edge, icon and status word
// all follow the outcome, so a failed call stands out without relying on colour.
export function ActivityRows({
  entries,
  open,
}: {
  entries: Activity[];
  open: (entry: Activity) => void;
}) {
  const { stamp } = useLocale();
  return (
    <ul className="activity-list" aria-label="Interaction log">
      {entries.map((entry) => {
        const Icon = actionIcon(entry.action);
        return (
          <li key={entry.id} className="a-row" data-status={entry.status}>
            <button type="button" className="a-open" onClick={() => open(entry)}>
              <span className="a-icon" aria-hidden>
                <Icon />
              </span>
              <span className="a-title">
                <strong>{actions.get(entry.action) ?? entry.action}</strong>
                {entry.hasChanges && (
                  <span className="kind-tag" data-kind="changes">
                    <Diff aria-hidden />
                    Changes
                  </span>
                )}
              </span>
              <span className="a-detail">
                {entry.detail || entry.outcome || entry.target || "—"}
              </span>
              <span className="a-meta">
                <span>{sourceLabel(entry)}</span>
                <time dateTime={entry.startedUtc}>{stamp(entry.startedUtc)}</time>
              </span>
              <span className="a-status">
                <Status status={entry.status} />
              </span>
              <ChevronRight className="a-chevron" aria-hidden />
            </button>
          </li>
        );
      })}
    </ul>
  );
}
