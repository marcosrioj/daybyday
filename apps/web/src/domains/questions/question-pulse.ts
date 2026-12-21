import { useQueries, useQuery } from "@tanstack/react-query";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import { shift, startOfDay } from "../../shared/lib/time";

export const pulseDays = 7;
const latestLimit = 3;
const openLimit = 25;

// What the owner has been saving: questions created or edited per day and the ones still waiting
// for an answer. Creating a question also stamps its update time, so one date covers both. The
// server counts each day and the whole week, so no number depends on how many rows are listed.
export function useQuestionPulse(today: string) {
  const { api } = useSession();
  const { zone } = useLocale();
  const days = Array.from({ length: pulseDays }, (_, i) => shift(today, i - (pulseDays - 1)));
  const range = (from: string, to?: string) => ({
    updatedFrom: startOfDay(from, zone),
    updatedBefore: to ? startOfDay(shift(to, 1), zone) : undefined,
    offset: 0,
  });
  const perDay = useQueries({
    queries: days.map((day) => {
      const filters = { ...range(day, day), limit: 1 };
      return {
        queryKey: ["questions", filters],
        queryFn: ({ signal }: { signal: AbortSignal }) => api.questions(filters, signal),
        staleTime: 30_000,
        refetchInterval: 60_000,
      };
    }),
  });
  const weekFilters = { ...range(days[0]), limit: latestLimit };
  const week = useQuery({
    queryKey: ["questions", weekFilters],
    queryFn: ({ signal }) => api.questions(weekFilters, signal),
    staleTime: 30_000,
    refetchInterval: 60_000,
  });
  const open = useQuery({
    queryKey: ["questions", { unanswered: true, offset: 0, limit: openLimit }],
    queryFn: ({ signal }) =>
      api.questions({ unanswered: true, offset: 0, limit: openLimit }, signal),
    staleTime: 30_000,
    refetchInterval: 60_000,
  });
  const counts = days.map((day, i) => ({ day, updated: Number(perDay[i].data?.total ?? 0) }));
  const queries = [...perDay, week, open];
  return {
    days: counts,
    latest: week.data?.items ?? [],
    updatedToday: counts[pulseDays - 1].updated,
    updatedWeek: Number(week.data?.total ?? 0),
    // The server counts every unanswered question, not only the ones listed.
    unanswered: open.data?.items ?? [],
    unansweredCount: open.data ? Number(open.data.total) : null,
    pending: queries.some((query) => query.isPending),
    error: queries.some((query) => query.isError),
    retry: () => void Promise.all(queries.map((query) => query.refetch())),
  };
}
export type QuestionPulse = ReturnType<typeof useQuestionPulse>;
