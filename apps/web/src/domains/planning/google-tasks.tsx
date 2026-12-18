import { useQuery } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { useVault } from "../../providers/vault";
import { message } from "../../platform/api";

export function useTasks(enabled = true) {
  const { api } = useVault();
  return useQuery({
    queryKey: ["google-tasks"],
    queryFn: ({ signal }) => api.tasks(signal),
    staleTime: 30_000,
    refetchInterval: 60_000,
    enabled,
  });
}

export function TaskContent({ connect, children }: { connect: () => void; children: ReactNode }) {
  const query = useTasks();
  if (query.isPending) return <p role="status">Loading Google Tasks…</p>;
  if (query.isError || !query.data.connected) {
    return (
      <div className="stack">
        {query.isError ? (
          <p role="alert">{message(query.error)}</p>
        ) : (
          <p>Connect your Google account to see your tasks and calendar.</p>
        )}
        <div className="actions">
          <button className="primary" onClick={connect}>
            Google settings
          </button>
          <button disabled={query.isFetching} onClick={() => void query.refetch()}>
            Refresh
          </button>
        </div>
      </div>
    );
  }
  if (!query.data.lists.length) return <p>Create a list in Google Tasks, then refresh.</p>;
  return children;
}
