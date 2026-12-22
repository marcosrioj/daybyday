import { useState } from "react";
import { message } from "../../platform/api";
import type { Item } from "../../shared/types/contracts";
import { SearchField } from "../../shared/ui/controls";
import { RecordLink } from "./record-link";
import { Paged } from "./results";
import { describeRepeat } from "./task-repeat";
import { useOccurrences } from "./task-schedules";

// The dates that repeating tasks fall on. Each one leads to its task, where the rule and the current date are edited.
export default function Schedules({ today, items }: { today: string; items: Item[] }) {
  const [from, setFrom] = useState(today);
  const [days, setDays] = useState(30);
  const [search, setSearch] = useState("");
  const { valid, query } = useOccurrences(from, days);
  const rows = query.data?.occurrences ?? [];
  const filtered = rows.filter((row) =>
    row.title.toLowerCase().includes(search.trim().toLowerCase()),
  );
  return (
    <div className="stack">
      <div className="pair">
        <label>
          Starting date
          <input
            type="date"
            value={from}
            max="9999-12-30"
            onChange={(e) => setFrom(e.target.value)}
          />
        </label>
        <label>
          Show
          <select value={days} onChange={(e) => setDays(Number(e.target.value))}>
            <option value={1}>One day</option>
            <option value={7}>7 days</option>
            <option value={30}>30 days</option>
            <option value={62}>62 days</option>
          </select>
        </label>
      </div>
      <div className="actions">
        <SearchField
          label="Filter repeating tasks"
          placeholder="Find a task…"
          value={search}
          onChange={setSearch}
        />
        <button
          onClick={() => {
            setFrom(today);
            setDays(1);
          }}
        >
          Today
        </button>
        <button disabled={!valid || query.isFetching} onClick={() => void query.refetch()}>
          Refresh
        </button>
      </div>
      <p>Open a task to change its repeat. Completing it opens the task on its next date.</p>
      {!valid ? (
        <p>Choose a valid date range.</p>
      ) : query.isError ? (
        <p role="alert">{message(query.error)}</p>
      ) : query.isPending ? (
        <p role="status">Checking repeating tasks…</p>
      ) : !filtered.length ? (
        <p>No repeating tasks in this date range.</p>
      ) : (
        <Paged
          key={JSON.stringify([from, days, search])}
          items={filtered}
          name="schedules"
          label="Repeating task pages"
        >
          {(slice) => (
            <ul className="stack">
              {slice.map((row) => {
                const item = items.find((task) => task.id === row.id);
                const title = <strong>{row.title || "Untitled task"}</strong>;
                return (
                  <li className="panel" key={row.id + row.scheduledDate}>
                    {item ? <RecordLink item={item}>{title}</RecordLink> : title}
                    <p>
                      <time dateTime={row.scheduledDate}>{row.scheduledDate}</time> ·{" "}
                      {describeRepeat(row.recurrence)}
                    </p>
                  </li>
                );
              })}
            </ul>
          )}
        </Paged>
      )}
    </div>
  );
}
