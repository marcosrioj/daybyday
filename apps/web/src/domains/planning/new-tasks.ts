import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../providers/session";
import { activityRecord } from "./record-route";

export const newTaskHours = 2;
const lookup = { action: "task_create", status: "succeeded", offset: 0, limit: 100 };

// Google Tasks does not report when a task was created. DayByDay does: every task made from the
// web app, MCP or Gmail sorting leaves a successful create entry in Activity. A task is new for
// two hours after that entry.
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
    for (const entry of query.data ?? []) {
      const record = activityRecord(entry);
      if (record?.kind === "task" && Date.parse(entry.startedUtc) >= since)
        keys.add(record.listId + ":" + record.id);
    }
    return keys;
  }, [query.data, minute]);
}
