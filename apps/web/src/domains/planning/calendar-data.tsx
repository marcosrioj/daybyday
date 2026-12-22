import { Skeleton } from "../../shared/ui/controls";
import { useQuery } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { RefreshCw } from "lucide-react";
import { useSession } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import { message } from "../../platform/api";
import { shift } from "../../shared/lib/time";

export function useCalendar(first: string, days: number) {
  const { zone } = useLocale();
  const { api } = useSession();
  const end = shift(first, days);
  return useQuery({
    queryKey: ["calendar", first, end, zone],
    queryFn: ({ signal }) => api.calendar(first, end, zone, signal),
    staleTime: 30_000,
    refetchInterval: 60_000,
  });
}

export function CalendarContent({
  calendar,
  children,
}: {
  calendar: ReturnType<typeof useCalendar>;
  children: ReactNode;
}) {
  if (calendar.isPending) return <Skeleton label="Loading calendar…" />;
  if (calendar.isError) {
    return (
      <div className="stack">
        <p role="alert">{message(calendar.error)}</p>
        <div className="actions">
          <button disabled={calendar.isFetching} onClick={() => void calendar.refetch()}>
            <RefreshCw />
            Retry
          </button>
        </div>
      </div>
    );
  }
  return children;
}
