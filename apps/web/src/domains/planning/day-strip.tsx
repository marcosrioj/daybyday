import { CalendarClock, CircleAlert, ListChecks, Sparkles } from "lucide-react";
import { useLocale } from "../../providers/preferences";

export type DayCount = {
  day: string;
  events: number;
  tasks: number;
  overdue: number;
  fresh: number;
};
type Props = {
  days: DayCount[];
  today: string;
  selected?: string;
  choose: (day: string) => void;
};

const plural = (count: number, word: string) => count + " " + word + (count === 1 ? "" : "s");

// One button per day. Choosing a day narrows the list to that date. Choosing it again clears it.
export function DayStrip({ days, today, selected, choose }: Props) {
  const { date, intl } = useLocale();
  return (
    <div className="day-strip" role="group" aria-label="Days of this week">
      {days.map(({ day, events, tasks, overdue, fresh }) => {
        const parts = [
          plural(events, "event"),
          plural(tasks, "task"),
          ...(overdue ? [overdue + " overdue"] : []),
          ...(fresh ? [fresh + " new"] : []),
        ];
        const label = date(day, true) + " · " + parts.join(" · ");
        const counts = [
          { kind: "event", count: events, Icon: CalendarClock },
          { kind: "task", count: tasks, Icon: ListChecks },
          { kind: "overdue", count: overdue, Icon: CircleAlert },
          { kind: "new", count: fresh, Icon: Sparkles },
        ].filter(({ count }) => count > 0);
        return (
          <button
            key={day}
            aria-label={label}
            title={selected === day ? "Show the whole week" : "Show only this day"}
            aria-pressed={selected === day}
            aria-current={day === today ? "date" : undefined}
            data-busy={counts.length > 0 || undefined}
            onClick={() => choose(day)}
          >
            <span className="day-name">
              {day === today
                ? "Today"
                : intl.formatDate(day + "T12:00:00Z", { timeZone: "UTC", weekday: "short" })}
            </span>
            <strong>{Number(day.slice(-2))}</strong>
            <span className="day-counts" aria-hidden>
              {counts.length ? (
                counts.map(({ kind, count, Icon }) => (
                  <span className="count-pill" data-kind={kind} key={kind}>
                    <Icon />
                    {count}
                  </span>
                ))
              ) : (
                <span className="day-free">Free</span>
              )}
            </span>
          </button>
        );
      })}
    </div>
  );
}
