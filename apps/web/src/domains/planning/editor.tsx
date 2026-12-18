import { useState, type FormEvent } from "react";
import { CalendarPlus, Save, Trash2 } from "lucide-react";
import { Dialog, ContextHint } from "../../shared/ui/controls";
import { useWrite } from "../../providers/session";
import type { Entry, Item, TaskList } from "../../shared/types/contracts";
import { newEvent } from "./calendar";
import { EventEditor } from "./event-editor";
import { useCalendar } from "./google-calendar";

type EditorProps = {
  open: (item: Entry | null) => void;
  today: string;
  lists: TaskList[];
};

export function Editor({ item, ...props }: EditorProps & { item: Entry }) {
  if (item.kind === "event") return <EventEditor item={item} close={() => props.open(null)} />;
  return <TaskEditor item={item} {...props} />;
}

function TaskEditor({ item, open, today, lists }: EditorProps & { item: Item }) {
  const { api, busy, error, write } = useWrite();
  const calendar = useCalendar(today, 1);
  const [deleting, setDeleting] = useState(false);
  const [title, setTitle] = useState(item.title);
  const close = () => open(null);
  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (deleting || busy || item.readOnly || !title.trim()) return;
    const data = new FormData(event.currentTarget);
    const draft = {
      ...item,
      title: title.trim(),
      description: String(data.get("description")),
      listId: item.id ? item.listId : String(data.get("listId")),
      dueDate: String(data.get("date")) || null,
    };
    void write(() => api.saveItem(draft), close);
  }
  return (
    <Dialog title="Google task" close={close}>
      <form className="stack" onSubmit={save} autoComplete="off">
        <label>
          Title
          <input
            data-focus
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            maxLength={1024}
            required
            readOnly={item.readOnly}
          />
        </label>
        <label>
          Description
          <textarea
            name="description"
            defaultValue={item.description}
            rows={4}
            maxLength={8192}
            readOnly={item.readOnly}
          />
        </label>
        <div className="pair">
          <label>
            List
            <select name="listId" defaultValue={item.listId} disabled={!!item.id} required>
              {lists.map((list) => (
                <option key={list.id} value={list.id}>
                  {list.title}
                </option>
              ))}
            </select>
          </label>
          <label>
            Due date
            <input
              type="date"
              name="date"
              defaultValue={item.dueDate ?? ""}
              readOnly={item.readOnly}
            />
          </label>
        </div>
        <ContextHint>
          {item.readOnly
            ? "This task is read-only in DayByDay."
            : "Google Tasks stores a due date without a time."}
        </ContextHint>
        {error && <p role="alert">{error}</p>}
        {!deleting && !item.readOnly && (
          <div className="actions">
            <button className="primary" disabled={busy || !title.trim()}>
              <Save />
              Save
            </button>
            {item.id && (
              <>
                <button
                  type="button"
                  disabled={busy || !calendar.data?.connected || calendar.isError}
                  onClick={() => open(newEvent(item.dueDate ?? today, item.title.slice(0, 240)))}
                >
                  <CalendarPlus /> Block time
                </button>
                <button
                  className="danger"
                  type="button"
                  disabled={busy}
                  onClick={() => setDeleting(true)}
                >
                  <Trash2 /> Delete
                </button>
              </>
            )}
          </div>
        )}
        {deleting && (
          <div className="stack">
            <p role="alert">Delete this task from Google Tasks?</p>
            <div className="actions">
              <button type="button" onClick={() => setDeleting(false)} disabled={busy}>
                Cancel
              </button>
              <button
                type="button"
                className="danger"
                disabled={busy}
                onClick={() => void write(() => api.deleteTask(item), close, false)}
              >
                Confirm deletion
              </button>
            </div>
          </div>
        )}
      </form>
    </Dialog>
  );
}
