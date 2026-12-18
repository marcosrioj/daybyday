import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { Archive, ArchiveRestore, CalendarPlus, Save } from "lucide-react";
import { asInstant, local, when, dayOf } from "../../shared/lib/time";
import { Dialog, ContextHint, State } from "../../shared/ui/controls";
import { useWrite } from "../../providers/vault";
import { useLocale } from "../../providers/preferences";
import type { Item } from "../../shared/types/contracts";
import { label, createItem } from "./items";

const fields = z.object({
  title: z.string().trim().min(1).max(240),
  description: z.string().max(10000),
  listName: z.string().max(80),
  tags: z.string().max(256),
  priority: z.number().int().min(0).max(3),
  date: z.string(),
  start: z.string(),
  end: z.string(),
  endDate: z.string(),
  recurrence: z.enum(["none", "daily", "weekly", "monthly"]),
});
type Fields = z.infer<typeof fields>;
export function Editor({
  item,
  open,
  today,
  lists,
}: {
  item: Item;
  open: (item: Item | null) => void;
  today: string;
  lists: string[];
}) {
  const { api, busy, error, write } = useWrite();
  const { zone } = useLocale();
  const [history, setHistory] = useState(false);
  const versions = useQuery({
    queryKey: ["history", item.id],
    queryFn: () => api.history(item.id),
    enabled: history,
  });
  const close = () => open(null);
  const time = (iso: string | null) =>
    iso
      ? local(iso, zone).toPlainTime().toString({ smallestUnit: "minute" })
      : "";
  const event = item.kind === "event";
  const task = item.kind === "task";
  const {
    register,
    handleSubmit,
    formState: { errors },
    setError,
    watch,
  } = useForm<Fields>({
    resolver: zodResolver(fields),
    defaultValues: {
      title: item.title,
      description: item.description,
      listName: item.listName,
      tags: item.tags,
      priority: item.priority,
      recurrence: item.recurrence,
      date: when(item, zone) ?? "",
      start: time(item.startUtc),
      end: time(item.endUtc),
      endDate: item.endUtc ? dayOf(item.endUtc, zone) : "",
    },
  });
  const timed = Boolean(watch("start"));
  function save(data: Fields) {
    const { date, start, end, endDate, ...rest } = data;
    let startUtc = null,
      endUtc = null;
    if (start) {
      try {
        startUtc = asInstant(date, start, zone);
        if (event) {
          endUtc = asInstant(endDate || date, end, zone);
          if (Date.parse(endUtc) <= Date.parse(startUtc))
            throw new RangeError();
        }
      } catch {
        setError("start", {
          message:
            "Check the duration and avoid repeated or missing times in this zone.",
        });
        return;
      }
    }
    void write(
      () =>
        api.saveItem({
          ...item,
          ...rest,
          dueDate: date || null,
          startUtc,
          endUtc,
        }),
      close,
    );
  }
  function toggleArchive() {
    void write(
      () => api.saveItem({ ...item, archived: !item.archived }),
      close,
    );
  }
  return (
    <Dialog title={label(item.kind)} close={close}>
      <form className="stack" onSubmit={handleSubmit(save)} autoComplete="off">
        <label>
          Title
          <input data-focus {...register("title")} maxLength={240} required />
        </label>
        <label>
          Content
          <textarea {...register("description")} rows={4} maxLength={10000} />
        </label>
        <div className="pair">
          <label>
            List
            <input
              {...register("listName")}
              maxLength={80}
              list="lists"
              placeholder="Inbox"
            />
          </label>
          <datalist id="lists">
            {lists.map((value) => (
              <option key={value} value={value} />
            ))}
          </datalist>
          <label>
            Tags
            <input
              {...register("tags")}
              maxLength={256}
              placeholder="Separate with commas"
            />
          </label>
        </div>
        {item.kind !== "note" && (
          <>
            <div className="pair">
              <label>
                {event ? "Date" : "Due date"}
                <input
                  type="date"
                  {...register("date")}
                  required={event || timed || watch("recurrence") !== "none"}
                />
              </label>
              <label>
                Optional time
                <input type="time" {...register("start")} />
              </label>
              {event && timed && (
                <>
                  <label>
                    End date
                    <input type="date" {...register("endDate")} />
                  </label>
                  <label>
                    End
                    <input type="time" {...register("end")} required />
                  </label>
                </>
              )}
              <label>
                Repeat
                <select {...register("recurrence")}>
                  <option value="none">Never</option>
                  <option value="daily">Daily</option>
                  <option value="weekly">Weekly</option>
                  <option value="monthly">Monthly</option>
                </select>
              </label>
              {task && (
                <label>
                  Priority
                  <select {...register("priority", { valueAsNumber: true })}>
                    <option value={0}>None</option>
                    <option value={1}>Low</option>
                    <option value={2}>Medium</option>
                    <option value={3}>High</option>
                  </select>
                </label>
              )}
            </div>
            <ContextHint>
              {zone} · Leave the time empty for an all-day entry.
            </ContextHint>
          </>
        )}
        {Object.keys(errors).length > 0 && (
          <p role="alert">{errors.start?.message || "Review the fields."}</p>
        )}
        {error && <p role="alert">{error}</p>}
        <div className="bar flex-wrap">
          <button className="primary" disabled={busy}>
            <Save />
            Save
          </button>
          {item.version > 0 && (
            <>
              {task && (
                <button
                  type="button"
                  onClick={() =>
                    open(
                      createItem(
                        "event",
                        when(item, zone) ?? today,
                        item.title,
                      ),
                    )
                  }
                >
                  <CalendarPlus />
                  Block time
                </button>
              )}
              <button type="button" onClick={toggleArchive} disabled={busy}>
                {item.archived ? (
                  <>
                    <ArchiveRestore />
                    Restore
                  </>
                ) : (
                  <>
                    <Archive />
                    Archive
                  </>
                )}
              </button>
            </>
          )}
        </div>
      </form>
      {item.version > 0 && (
        <details onToggle={(e) => setHistory(e.currentTarget.open)}>
          <summary>Version history</summary>
          {history && (
            <State
              pending={versions.isPending}
              error={versions.isError}
              retry={versions.refetch}
            >
              {versions.data?.map((v) => (
                <div key={v.version} className="row">
                  <div>
                    <strong>
                      v{v.version} · {v.title}
                    </strong>
                    <p>{v.description}</p>
                    <small>
                      {v.listName} {v.tags} {v.dueDate}
                    </small>
                  </div>
                </div>
              ))}
            </State>
          )}
        </details>
      )}
    </Dialog>
  );
}
