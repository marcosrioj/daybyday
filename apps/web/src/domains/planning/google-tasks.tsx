import { Skeleton } from "../../shared/ui/controls";
import { Repeat2 } from "lucide-react";
import { useRoute } from "../../shared/lib/route";
import { useQuery } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { useSession } from "../../providers/session";
import { message } from "../../platform/api";
import { ProviderLink } from "./editor-controls";

export function TaskSchedules() {
  const { path, navigate } = useRoute();
  return (
    <button className="inline-link" onClick={() => navigate([...path, "overlay", "schedules"])}>
      <Repeat2 /> Check schedules
    </button>
  );
}

export function TaskRepeatHint() {
  const { session } = useSession();
  return (
    <div>
      <p>
        {session.occurrencesConnected
          ? "DayByDay also checks 62 days of Google schedules starting today. Dates without an editable task are read-only."
          : "Google Tasks may show future repeats before it shares them with DayByDay."}
      </p>
      <ProviderLink href="https://tasks.google.com/">Check repeats in Google Tasks</ProviderLink>
    </div>
  );
}

export function useTasks(enabled = true) {
  const { api } = useSession();
  return useQuery({
    queryKey: ["google-tasks"],
    queryFn: ({ signal }) => api.tasks(signal),
    staleTime: 30_000,
    refetchInterval: 60_000,
    enabled,
  });
}

export function TaskContent({ children, connect }: { children: ReactNode; connect: () => void }) {
  const query = useTasks();
  if (query.isPending) return <Skeleton label="Loading Google Tasks…" />;
  if (query.isError || !query.data.connected) {
    return (
      <div className="stack">
        {query.isError ? (
          <p role="alert">{message(query.error)}</p>
        ) : (
          <p>Connect Google in Settings to view and edit your tasks.</p>
        )}
        <div className="actions">
          <button className="primary" onClick={connect}>
            Open Google settings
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
