import { useQuery } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { RefreshCw } from "lucide-react";
import { useVault } from "../../providers/vault";
import { useLocale } from "../../providers/preferences";
import { message } from "../../platform/api";
import { shift } from "../../shared/lib/time";

export function useCalendar(first: string, days: number) {
  const { zone } = useLocale();
  const { api } = useVault();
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
  if (calendar.isPending) return <p role="status">Loading Google Calendar…</p>;
  if (calendar.isError || !calendar.data.connected) {
    return (
      <div className="stack">
        {calendar.isError ? (
          <p role="alert">{message(calendar.error)}</p>
        ) : (
          <>
            <p>Connect Google Calendar to view and edit events.</p>
            {connect ? (
              <div className="actions">
                <button className="primary" onClick={connect}>
                  Google settings
                </button>
              </div>
            ) : (
              <p className="hint">See Settings → Integrations.</p>
            )}
          </>
        )}
        <div className="actions">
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
