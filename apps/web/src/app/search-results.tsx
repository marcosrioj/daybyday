import { useEffect, type ReactNode } from "react";
import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import { CalendarClock, ListChecks, RefreshCw, type LucideIcon } from "lucide-react";
import { useCalendar } from "../domains/planning/calendar-data";
import { RecordLink } from "../domains/planning/record-link";
import { Rows, type PlanningProps } from "../domains/planning/rows";
import { knowledgePath } from "../domains/questions/knowledge-route";
import { message, searchLimit } from "../platform/api";
import { useLocale } from "../providers/preferences";
import { useSession } from "../providers/session";
import { useSearchTerm } from "../shared/lib/search-term";
import type { Schema } from "../shared/types/contracts";
import { ContextHint, Skeleton } from "../shared/ui/controls";
import { RouteLink } from "../shared/ui/route-link";
import { screens } from "./navigation";

type Hit = Schema["SearchHitDto"];

function Group({
  title,
  hits,
  children,
}: {
  title: string;
  hits: Hit[];
  children: (hit: Hit) => ReactNode;
}) {
  if (!hits.length) return null;
  return (
    <section aria-label={title}>
      <h3>{title}</h3>
      {hits.map(children)}
      {hits.length === searchLimit && (
        <ContextHint>
          Only the first {searchLimit} are shown. Type more to narrow them down.
        </ContextHint>
      )}
    </section>
  );
}

function HitRow({ icon: Icon, children }: { icon: LucideIcon; children: ReactNode }) {
  return (
    <div className="row item-row">
      <span className="icon-block" aria-hidden>
        <Icon />
      </span>
      {children}
    </div>
  );
}

const amount = (count: number, one: string) => count + " " + one + (count === 1 ? "" : "s");

// The server searches every task, question and answer, and the events of the next 62 days. A task or an event that is
// loaded here too keeps the actions of its row.
export function SearchResults({
  text,
  items,
  today,
  open,
}: Pick<PlanningProps, "items" | "today" | "open"> & { text: string }) {
  const { api } = useSession();
  const { zone } = useLocale();
  const queries = useQueryClient();
  const term = useSearchTerm(text);
  const calendar = useCalendar(today, 62);
  const query = useQuery({
    queryKey: ["search", term, zone],
    queryFn: ({ signal }) => api.search(term, zone, signal),
    enabled: !!term,
    placeholderData: keepPreviousData,
    gcTime: 0,
  });
  const found = term ? query.data : undefined;
  const tasks = new Map(items.map((item) => [item.id, item]));
  const events = new Map(calendar.data?.events.map((event) => [event.id, event]));
  const unknown = !!found?.tasks.some((hit) => !tasks.has(hit.id));
  useEffect(() => {
    // An assistant may have added the task a moment ago, after the list was loaded.
    if (unknown) void queries.invalidateQueries({ queryKey: ["tasks"] });
  }, [unknown, found, queries]);

  if (!text.trim())
    return (
      <ContextHint>
        Finds words in tasks, in questions and their answers, and in the events of the next 62 days.
      </ContextHint>
    );
  if (query.isError)
    return (
      <div className="stack">
        <p role="alert">{message(query.error)}</p>
        <div className="actions">
          <button disabled={query.isFetching} onClick={() => void query.refetch()}>
            <RefreshCw aria-hidden />
            Retry
          </button>
        </div>
      </div>
    );
  if (!found) return <Skeleton label="Searching…" />;
  const counts = [
    found.tasks.length && amount(found.tasks.length, "task"),
    found.events.length && amount(found.events.length, "event"),
    found.questions.length && amount(found.questions.length, "question"),
  ].filter(Boolean);
  return (
    <div className="stack search-results" aria-busy={query.isPlaceholderData}>
      <p className="hint" role="status">
        {counts.length ? counts.join(" · ") : "No tasks, events or questions match."}
      </p>
      <Group title="Tasks" hits={found.tasks}>
        {({ id, title }) => {
          const item = tasks.get(id);
          return item ? (
            <Rows key={id} items={[item]} today={today} open={open} />
          ) : (
            <HitRow key={id} icon={ListChecks}>
              <RecordLink item={{ kind: "task", listId: "@default", id }}>
                <strong>{title || "Untitled task"}</strong>
              </RecordLink>
            </HitRow>
          );
        }}
      </Group>
      <Group title="Events" hits={found.events}>
        {({ id, title }) => {
          const event = events.get(id);
          return event ? (
            <Rows key={id} items={[{ ...event, kind: "event" }]} today={today} open={open} />
          ) : (
            <HitRow key={id} icon={CalendarClock}>
              <RecordLink item={{ kind: "event", id }}>
                <strong>{title || "Untitled event"}</strong>
              </RecordLink>
            </HitRow>
          );
        }}
      </Group>
      <Group title="Questions and answers" hits={found.questions}>
        {({ id, title, snippet }) => (
          <HitRow key={id} icon={screens.questions.icon}>
            <RouteLink
              className="title record-title"
              page="questions"
              path={[...knowledgePath("question", id)]}
              replace
            >
              <strong>{title}</strong>
              {/* The text around the match is the question itself when its answer does not match. */}
              {!title.includes(snippet.replace(/^…|…$/g, "")) && (
                <span className="search-excerpt">{snippet}</span>
              )}
            </RouteLink>
          </HitRow>
        )}
      </Group>
    </div>
  );
}
