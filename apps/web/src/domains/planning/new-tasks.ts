import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../providers/session";
import { changedRecently } from "../../shared/lib/recent";
import type { Item } from "../../shared/types/contracts";
import { taskKey } from "./items";
import { activityRecord } from "./record-route";
import { isScheduledItem } from "./scheduled-items";

export const newTaskHours = 2;
const lookup = {
  action: "task_create",
  status: "succeeded",
  changesOnly: true,
  offset: 0,
  limit: 100,
};

// Every task made from the web app, an assistant or email sorting leaves a successful create entry in Activity. A task is
// new for two hours after that entry. One that a connected account brought in is not. A create that found the task already
// there changed nothing.
export function useNewTasks(enabled = true) {
  const { api } = useSession();
  const query = useQuery({
    queryKey: ["activity", "new-tasks"],
    queryFn: ({ signal }) => api.activity(lookup, signal),
    enabled,
    staleTime: 30_000,
    refetchInterval: 60_000,
  });
  // The workspace renders every 30 seconds, so a task stops being new without another request.
  const minute = Math.floor(Date.now() / 60_000);
  return useMemo(() => {
    const since = minute * 60_000 - newTaskHours * 3_600_000;
    const keys = new Set<string>();
    for (const entry of query.data?.items ?? []) {
      const record = activityRecord(entry);
      if (record?.kind === "task" && Date.parse(entry.startedUtc) >= since)
        keys.add(record.listId + ":" + record.id);
    }
    return keys;
  }, [query.data, minute]);
}

// A task is recently updated when it changed in the last 2 hours and was not just created here.
export function useRecentTasks(enabled = true) {
  const fresh = useNewTasks(enabled);
  const updated = (item: Item) =>
    !item.completed &&
    !isScheduledItem(item) &&
    !fresh.has(taskKey(item)) &&
    changedRecently(item.updatedUtc);
  return { fresh, updated };
}
