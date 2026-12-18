import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../providers/session";
import { shift } from "../../shared/lib/time";
import type { Item, Schema } from "../../shared/types/contracts";
import { isDay } from "./planning-route";

type Occurrence = Schema["GoogleTaskOccurrenceDto"];

export function useOccurrences(from: string, days: number) {
  const { session, api } = useSession();
  const to = isDay(from) ? shift(from, days) : "";
  const valid = isDay(to);
  const query = useQuery({
    queryKey: ["google-task-occurrences", from, to],
    queryFn: ({ signal }) => api.taskOccurrences(from, to, signal),
    enabled: valid && !!session.occurrencesConnected,
    staleTime: 30_000,
    retry: false,
  });
  return { valid, query };
}

// The two Google APIs use different identifiers. Only a unique task link on
// the same day can lead back to a writable, versioned Tasks record.
export function matchingTask(row: Occurrence, rows: Occurrence[], items: Item[]) {
  if (!row.webLink || !/^https:\/\/tasks\.google\.com\/task\/[^/?#]+/.test(row.webLink)) return;
  const matches = items.filter(
    (item) => item.webLink === row.webLink && item.dueDate === row.scheduledDate,
  );
  const [item] = matches;
  if (
    matches.length !== 1 ||
    item.readOnly ||
    !item.id ||
    item.id.includes("/") ||
    !item.listId ||
    !item.etag ||
    item.completed !== row.completed ||
    item.title !== row.title
  )
    return;
  if (
    rows.some(
      (other) =>
        other !== row && other.webLink === row.webLink && other.scheduledDate === row.scheduledDate,
    )
  )
    return;
  return item;
}

export function useTaskRepeat(item: Item, items: Item[]) {
  const { query } = useOccurrences(item.id && item.webLink && item.dueDate ? item.dueDate : "", 1);
  if (!query.isEnabled || !query.isSuccess || !query.data.connected) return;
  const rows = query.data.occurrences;
  const occurrence = rows.find(
    (row) => row.webLink === item.webLink && row.scheduledDate === item.dueDate,
  );
  if (!occurrence?.recurrence) return;
  const match = matchingTask(occurrence, rows, items);
  if (match?.id === item.id && match.listId === item.listId && match.etag === item.etag)
    return { occurrence, checking: query.isFetching };
}
