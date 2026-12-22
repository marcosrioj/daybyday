import { Repeat2 } from "lucide-react";
import { useQuery } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { message } from "../../platform/api";
import { useSession } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import { Skeleton } from "../../shared/ui/controls";

export function TaskSchedules() {
  const { path, navigate } = useRoute();
  return (
    <button className="inline-link" onClick={() => navigate([...path, "overlay", "schedules"])}>
      <Repeat2 /> Repeating tasks
    </button>
  );
}

export function useTasks(enabled = true) {
  const { api } = useSession();
  return useQuery({
    queryKey: ["tasks"],
    queryFn: ({ signal }) => api.tasks(signal),
    staleTime: 30_000,
    refetchInterval: 60_000,
    enabled,
  });
}

export function TaskContent({ children }: { children: ReactNode }) {
  const query = useTasks();
  if (query.isPending) return <Skeleton label="Loading tasks…" />;
  if (query.isError) {
    return (
      <div className="stack">
        <p role="alert">{message(query.error)}</p>
        <div className="actions">
          <button disabled={query.isFetching} onClick={() => void query.refetch()}>
            Refresh
          </button>
        </div>
      </div>
    );
  }
  return children;
}
