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
    queryKey: ["google-calendar", first, end, zone],
    queryFn: ({ signal }) => api.calendar(first, end, zone, signal),
    staleTime: 30_000,
    refetchInterval: 60_000,
  });
}

export function CalendarContent({
  calendar,
  children,
  connect,
}: {
  calendar: ReturnType<typeof useCalendar>;
  children: ReactNode;
  connect?: () => void;
}) {
  if (calendar.isPending) return <Skeleton label="Loading Google Calendar…" />;
  if (calendar.isError || !calendar.data.connected) {
    return (
      <div className="stack">
        {calendar.isError ? (
          <p role="alert">{message(calendar.error)}</p>
        ) : (
          <p>Connect your primary Google Calendar in Settings.</p>
        )}
        <div className="actions">
          {connect && (
            <button className="primary" onClick={connect}>
              Open Google settings
            </button>
          )}
          <button disabled={calendar.isFetching} onClick={() => void calendar.refetch()}>
            <RefreshCw />
            {calendar.isError ? "Retry" : "Check connection"}
          </button>
        </div>
      </div>
    );
  }
  return children;
}
