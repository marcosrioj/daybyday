import { useLocale } from "../../providers/preferences";
import type { Question } from "../../shared/types/contracts";
const sources = new Map([
  ["web", "Web"],
  ["mcp", "MCP"],
  ["api", "API"],
]);
export function Revision({ item }: { item: Question }) {
  const { intl } = useLocale();
  return (
    <small className="question-revision">
      <span>Updated via {sources.get(item.source) ?? item.source}</span>
      <time dateTime={item.updatedUtc}>
        {intl.formatDate(item.updatedUtc, { month: "short", day: "numeric", year: "numeric" })}
      </time>
    </small>
  );
}
