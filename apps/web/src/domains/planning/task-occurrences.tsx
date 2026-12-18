import { useState } from "react";
import { message } from "../../platform/api";
import { useSession, useWrite } from "../../providers/session";
import type { Item } from "../../shared/types/contracts";
import { SearchField } from "../../shared/ui/controls";
import { ProviderLink } from "./editor-controls";
import { TaskDayAction } from "./task-day-action";
import { matchingTask, useOccurrences } from "./task-schedules";
import { Paged } from "./results";

type Props = { today: string; items: Item[]; connect: () => void };

export default function Schedules({ today, items, connect }: Props) {
  const { session } = useSession();
  const { api, busy, write, error } = useWrite();
  const [from, setFrom] = useState(today);
  const [days, setDays] = useState(30);
  const [pageSize, setPageSize] = useState(5);
  const [search, setSearch] = useState("");
  const { valid, query } = useOccurrences(from, days);
  if (!session.occurrencesConnected || query.data?.connected === false) {
    return (
      <div className="stack">
        <p>
          Connect task schedules in Google settings to check dates and repeat rules. Your regular
          task list works without this extra access.
        </p>
        <button onClick={connect}>Open Google settings</button>
        <ProviderLink href="https://tasks.google.com/">Check repeats in Google Tasks</ProviderLink>
      </div>
    );
  }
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
          label="Filter schedules"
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
        <button disabled={!valid || query.isFetching || busy} onClick={() => void query.refetch()}>
          Refresh
        </button>
      </div>
      <p>
        Only dates shared by Google appear here. You can complete a task when its link and date
        match one editable record.
      </p>
      {error && <p role="alert">{error}</p>}
      {!valid ? (
        <p>Choose a valid date range.</p>
      ) : query.isError ? (
        <p role="alert">{message(query.error)}</p>
      ) : query.isPending ? (
        <p role="status">Checking Google Tasks…</p>
      ) : !filtered.length ? (
        <p>No matching tasks in this date range.</p>
      ) : (
        <Paged
          key={JSON.stringify([from, days, search])}
          items={filtered}
          child={{ size: pageSize, resize: setPageSize }}
        >
          {(slice) => (
            <div className="stack">
              {slice.map((row) => {
                const item = matchingTask(row, rows, items);
                return (
                  <article
                    className="stack panel"
                    key={JSON.stringify([row.id, row.scheduledDate])}
                  >
                    <div>
                      <strong>{row.title || "Untitled task"}</strong>
                      <p>
                        <time dateTime={row.scheduledDate}>{row.scheduledDate}</time> ·{" "}
                        {row.completed ? "Completed" : "Open"}
                      </p>
                      <p>{row.recurrence ?? "No repeat rule returned"}</p>
                    </div>
                    {item && (
                      <TaskDayAction
                        item={item}
                        occurrence={row}
                        busy={busy || query.isFetching}
                        complete={(draft) => void write(() => api.completeTaskDay(item.id, draft))}
                      />
                    )}
                    <div className="actions">
                      {item ? (
                        <button
                          disabled={busy || query.isFetching}
                          onClick={() =>
                            void write(() => api.setTaskCompletion(item, !item.completed))
                          }
                        >
                          {row.completed ? "Reopen this occurrence" : "Complete this occurrence"}
                        </button>
                      ) : (
                        <span className="badge">Read-only</span>
                      )}
                      <ProviderLink href={row.webLink || "https://tasks.google.com/"}>
                        Open Google Tasks
                      </ProviderLink>
                    </div>
                  </article>
                );
              })}
            </div>
          )}
        </Paged>
      )}
    </div>
  );
}
