import { useState, type FormEvent } from "react";
import { CalendarPlus } from "lucide-react";
import { Dialog, ContextHint } from "../../shared/ui/controls";
import { useWrite } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import type { Entry, Item, TaskList } from "../../shared/types/contracts";
import { newEvent } from "./calendar";
import { EditorActions, EditorMode, ProviderLink, useDeleteRoute } from "./editor-controls";
import { EventEditor } from "./event-editor";
import { useTaskRepeat } from "./task-schedules";
import { useCalendar } from "./google-calendar";

type EditorProps = {
  open: (item: Entry | null) => void;
  today: string;
  lists: TaskList[];
  items: Item[];
};

export function Editor({ item, ...props }: EditorProps & { item: Entry }) {
  if (item.kind === "event") return <EventEditor item={item} close={() => props.open(null)} />;
  return <TaskEditor item={item} {...props} />;
}

function TaskEditor({ item, open, today, lists, items }: EditorProps & { item: Item }) {
  const { api, busy, error, write } = useWrite();
  const calendar = useCalendar(today, 1);
  const repeat = useTaskRepeat(item, items);
  const { stamp } = useLocale();
  const [detailed, setDetailed] = useState(false);
  const [deleting, setDeleting] = useDeleteRoute(item.id);
  const [title, setTitle] = useState(item.title);
  const [listId, setListId] = useState(item.listId);
  const [deadline, setDeadline] = useState(item.deadline ?? "");
  const [completed, setCompleted] = useState(item.completed);
  const [date, setDate] = useState(item.dueDate ?? "");
  const siblings = items.filter((task) => task.listId === listId);
  const parent = item.parentId && siblings.find((task) => task.id === item.parentId);
  const children = item.id ? siblings.filter((task) => task.parentId === item.id).length : 0;
  const close = () => open(null);
  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (deleting || busy || item.readOnly || !title.trim()) return;
    const data = new FormData(event.currentTarget);
    const draft = {
      ...item,
      title: title.trim(),
      description: String(data.get("description")),
      listId,
      parentId: item.id ? item.parentId : String(data.get("parentId") ?? "") || null,
      dueDate: date || null,
      deadline: deadline || null,
      completed,
    };
    const changedDeadline = deadline === (item.deadline ?? "") ? undefined : draft.deadline;
    const completionOnly =
      item.id &&
      completed !== item.completed &&
      title === item.title &&
      draft.description === item.description &&
      draft.listId === item.listId &&
      draft.dueDate === item.dueDate &&
      changedDeadline === undefined;
    void write(
      () =>
        completionOnly
          ? api.setTaskCompletion(item, completed)
          : api.saveItem(draft, changedDeadline),
      close,
    );
  }
  return (
    <Dialog title="Google task" close={deleting ? () => setDeleting(false) : close}>
      <form className="stack planning-editor" onSubmit={save} autoComplete="off">
        <div className="between">
          <EditorMode detailed={detailed} change={setDetailed} />
          {item.id && (
            <ProviderLink href={item.webLink || "https://tasks.google.com/"}>
              Open Google Tasks
            </ProviderLink>
          )}
        </div>
        {item.readOnly && <p className="notice">This task is read-only in DayByDay.</p>}
        {item.parentId && (
          <ContextHint>Subtask of {parent ? parent.title : "a task in this list"}</ContextHint>
        )}
        <label>
          Title
          <input
            data-focus={!deleting || undefined}
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            maxLength={1024}
            required
            readOnly={item.readOnly}
          />
        </label>
        <div className="pair">
          <label>
            List
            <select
              name="listId"
              value={listId}
              onChange={(event) => setListId(event.target.value)}
              disabled={!!item.id || item.readOnly}
              required
            >
              {lists.map((list) => (
                <option key={list.id} value={list.id}>
                  {list.title}
                </option>
              ))}
            </select>
          </label>
          <label>
            Scheduled date
            <input
              type="date"
              name="date"
              value={date}
              onChange={(event) => setDate(event.target.value)}
              readOnly={item.readOnly}
            />
          </label>
        </div>
        <label>
          Description
          <textarea
            name="description"
            defaultValue={item.description}
            rows={3}
            maxLength={8192}
            readOnly={item.readOnly}
          />
        </label>
        {!detailed && (deadline || completed) && (
          <ContextHint>
            {[deadline && "Deadline " + deadline, completed && "Completed"]
              .filter(Boolean)
              .join(" · ")}
          </ContextHint>
        )}
        <fieldset className="editor-details" hidden={!detailed}>
          <div className="pair">
            <label>
              Status
              <select
                name="status"
                disabled={item.readOnly}
                value={completed ? "completed" : "open"}
                onChange={(event) => setCompleted(event.target.value === "completed")}
              >
                <option value="open">Open</option>
                <option value="completed">Completed</option>
              </select>
            </label>
            <label>
              Deadline
              <input
                type="date"
                value={deadline}
                onChange={(event) => setDeadline(event.target.value)}
                readOnly={item.readOnly}
              />
            </label>
          </div>
          <ContextHint>
            The scheduled date puts this task on your calendar. A deadline sets the last day to
            finish it. Google only accepts deadlines for tasks that don’t repeat.
          </ContextHint>
          {!item.id && (
            <label>
              Parent task
              <select name="parentId" key={listId} disabled={item.readOnly}>
                <option value="">No parent</option>
                {siblings
                  .filter((task) => !task.parentId && !task.readOnly && !task.completed)
                  .map((task) => (
                    <option key={task.id} value={task.id}>
                      {task.title || "Untitled task"}
                    </option>
                  ))}
              </select>
            </label>
          )}
          {(item.completedUtc || item.updatedUtc || !!children) && (
            <dl className="data">
              {item.updatedUtc && (
                <div>
                  <dt>Last updated</dt>
                  <dd>{stamp(item.updatedUtc)}</dd>
                </div>
              )}
              {item.completedUtc && (
                <div>
                  <dt>Completed</dt>
                  <dd>{stamp(item.completedUtc)}</dd>
                </div>
              )}
              {!!children && (
                <div>
                  <dt>Subtasks</dt>
                  <dd>{children}</dd>
                </div>
              )}
            </dl>
          )}
          {item.links?.map((link, index) => (
            <ProviderLink key={index} href={link.url} resource>
              {link.description || link.type || "Resource"}
            </ProviderLink>
          ))}
        </fieldset>
        <ContextHint>
          {repeat ? (
            <>
              <strong>{repeat}</strong> · Completing or reopening affects only this occurrence.
            </>
          ) : item.id ? (
            "Complete or reopen this task only. Check schedules in Tasks or change repeats in Google Tasks."
          ) : (
            "Save the task, then set repeats in Google Tasks."
          )}
        </ContextHint>
        {!item.readOnly && (
          <EditorActions
            busy={busy}
            error={error}
            saveLabel="Save"
            disabled={!title.trim()}
            deleting={deleting}
            setDeleting={setDeleting}
            confirm={
              children
                ? "Delete this task and its subtasks from Google Tasks?"
                : "Delete this task from Google Tasks?"
            }
            remove={
              item.id ? () => void write(() => api.deleteTask(item), close, false) : undefined
            }
          >
            {item.id && (
              <button
                type="button"
                disabled={busy || !calendar.data?.connected || calendar.isError || !title.trim()}
                onClick={() => open(newEvent(date || today, title.trim().slice(0, 240)))}
              >
                <CalendarPlus aria-hidden /> Block time
              </button>
            )}
          </EditorActions>
        )}
      </form>
    </Dialog>
  );
}
