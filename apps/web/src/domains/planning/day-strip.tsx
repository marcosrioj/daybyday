import { useLocale } from "../../providers/preferences";
import type { daysWithEvents } from "./outlook";

type Props = {
  days: ReturnType<typeof daysWithEvents>;
  today: string;
  selected?: string;
  choose: (day: string) => void;
};

export function DayStrip({ days, today, selected, choose }: Props) {
  const { date, intl } = useLocale();
  return (
    <div className="day-strip" role="group" aria-label="Browse dates">
      {days.map(({ day, entries }) => {
        const count = entries.length;
        const label = date(day, true) + " · " + count + (count === 1 ? " event" : " events");
        return (
          <button
            key={day}
            aria-label={label}
            title={label}
            aria-pressed={selected === day}
            aria-current={day === today ? "date" : undefined}
            onClick={() => choose(day)}
          >
            <span>
              {intl.formatDate(day + "T12:00:00Z", { timeZone: "UTC", weekday: "short" })}
            </span>
            <strong>{Number(day.slice(-2))}</strong>
            <span className="day-dots" aria-hidden>
              {Array.from({ length: Math.min(count, 3) }, (_, index) => (
                <i key={index} />
              ))}
            </span>
          </button>
        );
      })}
    </div>
  );
}
