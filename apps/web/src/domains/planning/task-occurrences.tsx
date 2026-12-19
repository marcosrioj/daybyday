import { CircleCheck, RotateCcw } from "lucide-react";
import { ActionIcon } from "../../shared/ui/action-icon";
import { RecordLink } from "./record-link";
import { useState } from "react";
import { message } from "../../platform/api";
import { useSession, useWrite } from "../../providers/session";
import type { Item } from "../../shared/types/contracts";
import { SearchField } from "../../shared/ui/controls";
import { ProviderLink } from "./editor-controls";
import { useTasks } from "./google-tasks";
import { TaskDayAction } from "./task-day-action";
import { matchingTask, useOccurrences } from "./task-schedules";
import { Paged } from "./results";

type Props = { today: string; items: Item[]; connect: () => void };

export default function Schedules({ today, items, connect }: Props) {
  const { session } = useSession();
  const { api, busy, write, error } = useWrite();
  const [from, setFrom] = useState(today);
  const [days, setDays] = useState(30);
  const [search, setSearch] = useState("");
  const { valid, query } = useOccurrences(from, days);
  const tasks = useTasks();
  const pending = busy || query.isFetching || tasks.isFetching;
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
        <button
          disabled={!valid || pending}
          onClick={() => {
            void tasks.refetch();
            void query.refetch();
          }}
        >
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
          name="schedules"
          label="Schedule pages"
        >
          {(slice) => (
            <div className="stack">
              {slice.map((row) => {
                const item =
                  tasks.isSuccess && tasks.data.connected
                    ? matchingTask(row, rows, items)
                    : undefined;
                // This is a review hint only. Separate records must retain separate links and actions.
                const sharesDateWithRepeat =
                  !row.recurrence &&
                  !!row.title &&
                  !!row.webLink &&
                  rows.some(
                    (other) =>
                      other.recurrence &&
                      other.webLink &&
                      other.webLink !== row.webLink &&
                      other.title === row.title &&
                      other.scheduledDate === row.scheduledDate,
                  );
                return (
                  <article
                    className="stack panel"
                    key={JSON.stringify([row.id, row.scheduledDate])}
                  >
                    <div>
                      {item ? (
                        <RecordLink item={item}>
                          <strong>{row.title || "Untitled task"}</strong>
                        </RecordLink>
                      ) : (
                        <strong>{row.title || "Untitled task"}</strong>
                      )}
                      <p>
                        <time dateTime={row.scheduledDate}>{row.scheduledDate}</time> ·{" "}
                        {row.completed ? "Completed" : "Open"}
                      </p>
                      <p>{row.recurrence ?? "No repeat rule returned"}</p>
                      {sharesDateWithRepeat && (
                        <p className="hint">
                          A repeating task has the same title and date. Review both in Google Tasks
                          before making changes.
                        </p>
                      )}
                    </div>
                    {item && (
                      <TaskDayAction
                        item={item}
                        occurrence={row}
                        busy={pending}
                        complete={(draft) => void write(() => api.completeTaskDay(item.id, draft))}
                      />
                    )}
                    <div className="actions">
                      {item ? (
                        <ActionIcon
                          label={
                            row.completed ? "Reopen this occurrence" : "Complete this occurrence"
                          }
                          hint={
                            (row.completed ? "Reopen " : "Complete ") +
                            "only the task for " +
                            row.scheduledDate
                          }
                          disabled={pending}
                          onClick={() =>
                            void write(() => api.setTaskCompletion(item, !item.completed))
                          }
                        >
                          {row.completed ? <RotateCcw aria-hidden /> : <CircleCheck aria-hidden />}
                        </ActionIcon>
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
