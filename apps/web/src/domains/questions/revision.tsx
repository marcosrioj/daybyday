import { useLocale } from "../../providers/preferences";
import { sourceLabel } from "../../shared/lib/source";
import type { Question } from "../../shared/types/contracts";

export function Revision({ item }: { item: Question }) {
  const { intl } = useLocale();
  return (
    <small className="question-revision">
      <span>Updated via {sourceLabel(item)}</span>
      <time dateTime={item.updatedUtc}>
        {intl.formatDate(item.updatedUtc, { month: "short", day: "numeric", year: "numeric" })}
      </time>
    </small>
  );
}
