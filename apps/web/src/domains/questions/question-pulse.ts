import { useQuery } from "@tanstack/react-query";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import { dayOf, shift } from "../../shared/lib/time";
import type { Question } from "../../shared/types/contracts";

export const pulseDays = 7;
const recentLimit = 100;
const openLimit = 25;

// What the owner has been saving: questions added per day and the ones still waiting for an answer.
// Questions list newest edit first, and an edit never precedes the creation date, so one page
// holds every question created within the window unless more than 100 were edited in it.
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
  const added = new Map(days.map((day) => [day, [] as Question[]]));
  for (const item of recent.data?.items ?? []) added.get(dayOf(item.createdUtc, zone))?.push(item);
  const week = days.flatMap((day) => added.get(day)!);
  // A full page whose last entry is still inside the window may hide older additions.
  const last = recent.data?.items.at(-1);
  const truncated = !!recent.data?.hasMore && !!last && dayOf(last.updatedUtc, zone) >= days[0];
  return {
    days: days.map((day) => ({ day, added: added.get(day)!.length })),
    latest: week.toSorted((a, b) => b.createdUtc.localeCompare(a.createdUtc)),
    addedToday: added.get(today)!.length,
    addedWeek: week.length,
    truncated,
    unanswered: open.data?.items ?? [],
    unansweredCount: open.data ? open.data.items.length : null,
    moreUnanswered: !!open.data?.hasMore,
    pending: recent.isPending || open.isPending,
    error: recent.isError || open.isError,
    retry: () => void Promise.all([recent.refetch(), open.refetch()]),
  };
}
export type QuestionPulse = ReturnType<typeof useQuestionPulse>;
