import { createContext } from "react";
import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../providers/session";
import { shift } from "../../shared/lib/time";
import type { Item } from "../../shared/types/contracts";
import { isDay } from "./planning-route";
import { mergeScheduledItems } from "./scheduled-items";

export const OriginalTasks = createContext<Item[]>([]);

export function useOccurrences(from: string, days: number, enabled = true) {
  const { api } = useSession();
  const to = isDay(from) ? shift(from, days) : "";
  const valid = isDay(to);
  const query = useQuery({
    queryKey: ["task-occurrences", from, to],
    queryFn: ({ signal }) => api.taskOccurrences(from, to, signal),
    enabled: enabled && valid,
    staleTime: 30_000,
    refetchInterval: 60_000,
    retry: false,
    retryOnMount: false,
  });
  return { valid, query };
}

// Share one bounded read of the coming dates across the dashboard and task filters. Editors, writes and the workspace
// search continue to receive only the tasks themselves. Without a repeating task there is nothing to ask for.
export function useTaskOutlook(items: Item[], today: string, enabled: boolean) {
  const repeating = items.some((item) => item.recurrence && !item.completed);
  const { query } = useOccurrences(today, 62, enabled && repeating);
  const available = query.isEnabled && query.isSuccess;
  return {
    items: available ? mergeScheduledItems(items, query.data.occurrences, today) : items,
    checking: query.isEnabled && query.isPending,
    unavailable: query.isEnabled && query.isError,
    retry: query.refetch,
    fetching: query.isFetching,
  };
}
