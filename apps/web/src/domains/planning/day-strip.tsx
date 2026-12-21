import { useLocale } from "../../providers/preferences";
type Props = {
  days: { day: string; entries: unknown[]; tasks?: number }[];
  today: string;
  selected?: string;
  choose: (day: string) => void;
};

export function DayStrip({ days, today, selected, choose }: Props) {
  const { date, intl } = useLocale();
  return (
    <div className="day-strip" role="group" aria-label="Browse dates">
      {days.map(({ day, entries, tasks }) => {
        const count = entries.length + (tasks ?? 0);
        const label =
          date(day, true) +
          " · " +
          entries.length +
          (entries.length === 1 ? " event" : " events") +
          (tasks === undefined ? "" : " · " + tasks + (tasks === 1 ? " task" : " tasks"));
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
