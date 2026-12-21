import { useQuery } from "@tanstack/react-query";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import { dayOf, shift } from "../../shared/lib/time";
import type { Question } from "../../shared/types/contracts";

export const pulseDays = 7;
const recentLimit = 100;
const openLimit = 25;

// What the owner has been saving: questions created or edited per day and the ones still waiting
// for an answer. Creating a question also stamps its update time, so one date covers both. Questions
// list newest edit first, so one page holds every question changed within the window unless more
// than 100 were.
export function useQuestionPulse(today: string) {
  const { api } = useSession();
  const { zone } = useLocale();
  const recent = useQuery({
    queryKey: ["questions", { offset: 0, limit: recentLimit }],
    queryFn: ({ signal }) => api.questions({ offset: 0, limit: recentLimit }, signal),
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
  const days = Array.from({ length: pulseDays }, (_, i) => shift(today, i - (pulseDays - 1)));
  const updated = new Map(days.map((day) => [day, [] as Question[]]));
  for (const item of recent.data?.items ?? [])
    updated.get(dayOf(item.updatedUtc, zone))?.push(item);
  const week = days.flatMap((day) => updated.get(day)!);
  // A full page whose last entry is still inside the window may hide older changes.
  const last = recent.data?.items.at(-1);
  const truncated = !!recent.data?.hasMore && !!last && dayOf(last.updatedUtc, zone) >= days[0];
  return {
    days: days.map((day) => ({ day, updated: updated.get(day)!.length })),
    latest: week.toSorted((a, b) => b.updatedUtc.localeCompare(a.updatedUtc)),
    updatedToday: updated.get(today)!.length,
    updatedTodayTruncated: truncated && dayOf(last!.updatedUtc, zone) === today,
    updatedWeek: week.length,
    truncated,
    unanswered: open.data?.items ?? [],
    // The server counts every unanswered question, not only the ones listed.
    unansweredCount: open.data ? Number(open.data.total) : null,
    pending: recent.isPending || open.isPending,
    error: recent.isError || open.isError,
    retry: () => void Promise.all([recent.refetch(), open.refetch()]),
  };
}
export type QuestionPulse = ReturnType<typeof useQuestionPulse>;
