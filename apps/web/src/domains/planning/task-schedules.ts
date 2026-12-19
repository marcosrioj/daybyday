import { createContext } from "react";
import { useIsFetching, useQuery } from "@tanstack/react-query";
import { useSession } from "../../providers/session";
import { shift } from "../../shared/lib/time";
import type { Item, Schema } from "../../shared/types/contracts";
import { isDay } from "./planning-route";
import { isTaskLink, mergeScheduledItems } from "./scheduled-items";

export const OriginalTasks = createContext<Item[]>([]);

type Occurrence = Schema["GoogleTaskOccurrenceDto"];

export function useOccurrences(from: string, days: number, enabled = true) {
  const { session, api } = useSession();
  const to = isDay(from) ? shift(from, days) : "";
  const valid = isDay(to);
  const query = useQuery({
    queryKey: ["google-task-occurrences", from, to],
    queryFn: ({ signal }) => api.taskOccurrences(from, to, signal),
    enabled: enabled && valid && !!session.connected && !!session.occurrencesConnected,
    staleTime: 30_000,
    refetchInterval: 60_000,
    retry: false,
    retryOnMount: false,
  });
  return { valid, query };
}

// Share one bounded read across the dashboard, task filters and workspace search.
// Editors and writes continue to receive only the original Google Tasks records.
export function useTaskOutlook(items: Item[], today: string, enabled: boolean) {
  const { query } = useOccurrences(today, 62, enabled);
  const available = query.isEnabled && query.isSuccess && query.data.connected;
  return {
    items: available ? mergeScheduledItems(items, query.data.occurrences, today) : items,
    checking: query.isEnabled && query.isPending,
    unavailable: query.isEnabled && !query.isPending && !available,
    retry: query.refetch,
    fetching: query.isFetching,
  };
}

// The two Google APIs use different identifiers. Only a unique task link on
// the same day can lead back to a writable, versioned Tasks record.
export function matchingTask(row: Occurrence, rows: Occurrence[], items: Item[]) {
  if (!isTaskLink(row.webLink)) return;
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

// Rows share the workspace's current 62-day query. Group outlying dates by month
// so a list of tasks on different days does not request every day separately.
export function useTaskRepeat(item: Item, items: Item[], today?: string) {
  const day = item.id && item.webLink && item.dueDate ? item.dueDate : "";
  const inOutlook = today && day >= today && day < shift(today, 62);
  const from = inOutlook ? today : today && day ? day.slice(0, 7) + "-01" : day;
  const { query } = useOccurrences(from, inOutlook ? 62 : today ? 31 : 1);
  const checkingTasks = useIsFetching({ queryKey: ["google-tasks"] }) > 0;
  if (!query.isEnabled || !query.isSuccess || !query.data.connected) return;
  const rows = query.data.occurrences;
  const occurrence = rows.find(
    (row) => row.webLink === item.webLink && row.scheduledDate === item.dueDate,
  );
  if (!occurrence?.recurrence) return;
  const match = matchingTask(occurrence, rows, items);
  if (match?.id === item.id && match.listId === item.listId && match.etag === item.etag)
    return { occurrence, checking: query.isFetching || checkingTasks };
}
