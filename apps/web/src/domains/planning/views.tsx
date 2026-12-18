import { ContextHint } from "../../shared/ui/controls";
import { search } from "./items";
import { CalendarContent, useCalendar } from "./google-calendar";
import { Results } from "./results";
import type { PlanningProps } from "./rows";

export function PlanningSearchResults({
  items,
  today,
  open,
  query,
}: PlanningProps & { query: string }) {
  const calendar = useCalendar(today, 30);
  const events = (calendar.data?.connected && !calendar.isError ? calendar.data.events : []).map(
    (entry) => ({ ...entry, kind: "event" as const }),
  );
  const results = query.trim() ? search([...items, ...events], query) : [];
  return (
    <div className="stack">
      <CalendarContent calendar={calendar}>
        <ContextHint>Google Tasks and the next 30 days in Google Calendar.</ContextHint>
      </CalendarContent>
      {query.trim() &&
        !calendar.isPending &&
        (results.length ? (
          <Results key={query} items={results} today={today} open={open} />
        ) : (
          <p role="status">No matches in the loaded items.</p>
        ))}
    </div>
  );
}
