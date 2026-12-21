import { EditorFrame } from "./edit-page";
import { useState, type FormEvent } from "react";
import { CalendarPlus } from "lucide-react";
import { ActionIcon } from "../../shared/ui/action-icon";
import { ContextHint } from "../../shared/ui/controls";
import { Field, FormSection, SetupProgress } from "../../shared/ui/form-fields";
import { SearchSelect } from "../../shared/ui/search-select";
import { useWrite } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import type { Entry, Item, TaskList } from "../../shared/types/contracts";
import { newEvent } from "./calendar";
import { EditorActions, EditorMode, ProviderLink, useDeleteRoute } from "./editor-controls";
import { EventEditor } from "./event-editor";
import { TaskDayAction } from "./task-day-action";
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
  const { api, busy, error, errorCode, write } = useWrite();
  const calendar = useCalendar(today, 1);
  const repeat = useTaskRepeat(item, items);
  const { stamp } = useLocale();
  const [detailed, setDetailed] = useState(false);
  const [deleting, setDeleting] = useDeleteRoute(item.id);
  const [daySubmitted, setDaySubmitted] = useState(false);
  const [title, setTitle] = useState(item.title);
  const [description, setDescription] = useState(item.description);
  const [listId, setListId] = useState(item.listId);
  const [parentId, setParentId] = useState("");
  const [deadline, setDeadline] = useState(item.deadline ?? "");
  const [completed, setCompleted] = useState(item.completed);
  const [date, setDate] = useState(item.dueDate ?? "");
  const [priority, setPriority] = useState(String(item.priority ?? 0));
  const siblings = items.filter((task) => task.listId === listId);
  const current = siblings.find((task) => task.id === item.id);
  const stale =
    !!item.id &&
    (errorCode === "revision_conflict" ||
      errorCode === "google_task_missing" ||
      current?.etag !== item.etag ||
      current.completed !== item.completed ||
      current.dueDate !== item.dueDate ||
      current.readOnly !== item.readOnly);
  const readOnly = item.readOnly || stale || busy;
  const eligible = siblings.filter((task) => !task.parentId && !task.readOnly && !task.completed);
  const validList = !!item.id || lists.some((list) => list.id === listId);
  const validParent = !parentId || eligible.some((task) => task.id === parentId);
  const parent = item.parentId && siblings.find((task) => task.id === item.parentId);
  const children = item.id ? siblings.filter((task) => task.parentId === item.id).length : 0;
  const detailsChanged =
    title !== item.title ||
    description !== item.description ||
    listId !== item.listId ||
    date !== (item.dueDate ?? "") ||
    deadline !== (item.deadline ?? "") ||
    priority !== String(item.priority ?? 0);
  const close = () => open(null);
  // Only an unchanged form can submit this action. Keep the original date visible
  // after an error without offering another write against the old snapshot.
  if (daySubmitted && error) {
    return (
      <EditorFrame key="day-result" item={item} close={close} busy={busy}>
        <div className="stack">
          <strong>
            {item.title} · {item.dueDate}
          </strong>
          <p role="alert">{error}</p>
          <ProviderLink href={item.webLink}>Open Google Tasks</ProviderLink>
          <button data-focus onClick={close}>
            Back to planner
          </button>
        </div>
      </EditorFrame>
    );
  }
  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (deleting || readOnly || !title.trim() || !validList || !validParent) return;
    const draft = {
      ...item,
      title: title.trim(),
      description,
      listId,
      parentId: item.id ? item.parentId : parentId || null,
      dueDate: date || null,
      deadline: deadline || null,
      completed,
      priority: Number(priority),
    };
    const changedDeadline = deadline === (item.deadline ?? "") ? undefined : draft.deadline;
    const completionOnly = item.id && completed !== item.completed && !detailsChanged;
    void write(
      () =>
        completionOnly
          ? api.setTaskCompletion(item, completed)
          : api.saveItem(draft, changedDeadline),
      close,
    );
  }
  const schedule = (
    <div className="pair">
      <SearchSelect
        label="List"
        description={
          item.id ? "A saved task stays in its original list." : "Choose the list for this task."
        }
        placeholder="Find a list"
        options={lists.map((list) => ({
          value: list.id,
          label: list.title || "Untitled list",
        }))}
        value={listId}
        onChange={(next) => {
          if (next !== listId) setParentId("");
          setListId(next);
        }}
        disabled={!!item.id || readOnly}
        required
      />
      <Field
        label="Scheduled date"
        description="Choose when to work on the task. Leave it blank for an undated task."
      >
        <input
          type="date"
          name="date"
          value={date}
          onChange={(event) => setDate(event.target.value)}
          readOnly={readOnly}
        />
      </Field>
    </div>
  );
  return (
    <EditorFrame
      item={item}
      close={close}
      busy={busy}
      dirty={detailsChanged || completed !== item.completed}
    >
      <form
        aria-label="Task"
        className="stack planning-editor field-form"
        onSubmit={save}
        autoComplete="off"
      >
        <div className="between">
          <EditorMode detailed={detailed} change={setDetailed} />
          {item.id && item.webLink && (
            <ProviderLink href={item.webLink}>Open Google Tasks</ProviderLink>
          )}
        </div>
        {item.readOnly && <p className="notice">This task is read-only in DayByDay.</p>}
        {stale && (
          <p role="alert">
            This task changed or is unavailable. Copy any edits you want to keep, then close and
            reopen the task.
          </p>
        )}
        {item.parentId && (
          <ContextHint>Subtask of {parent ? parent.title : "a task in this list"}</ContextHint>
        )}
        <div className="edit-columns">
          <FormSection title="Task details">
            <Field label="Title" description="Give the task a short name you can find later.">
              <input
                data-focus={!deleting || undefined}
                value={title}
                onChange={(e) => setTitle(e.target.value)}
                maxLength={1024}
                required
                readOnly={readOnly}
              />
            </Field>
            {repeat && !deleting && !stale && (
              <TaskDayAction
                item={item}
                occurrence={repeat.occurrence}
                busy={busy || repeat.checking}
                dirty={detailsChanged || completed !== item.completed}
                complete={(draft) => {
                  setDaySubmitted(true);
                  void write(() => api.completeTaskDay(item.id, draft), close);
                }}
              />
            )}

            {!item.id && schedule}
            <Field
              label="Description"
              description="Add notes, links or instructions for this task."
            >
              <textarea
                name="description"
                value={description}
                onChange={(event) => setDescription(event.target.value)}
                rows={3}
                maxLength={200000}
                readOnly={readOnly}
              />
            </Field>
          </FormSection>
          <div className="task-schedule">
            {item.id && <FormSection title="Schedule">{schedule}</FormSection>}
            <fieldset className="editor-details" hidden={!detailed}>
              <FormSection
                title="Status and deadline"
                description="The earlier of the scheduled date and deadline determines when the task appears in Today."
              >
                <div className="pair">
                  <Field
                    label="Status"
                    description="Mark this task complete or reopen it for its scheduled date."
                  >
                    <select
                      name="status"
                      disabled={readOnly}
                      value={completed ? "completed" : "open"}
                      onChange={(event) => setCompleted(event.target.value === "completed")}
                    >
                      <option value="open">Open</option>
                      <option value="completed">Completed</option>
                    </select>
                  </Field>
                  <Field
                    label="Deadline"
                    description="Set the last day to finish. A repeating task cannot have a deadline."
                  >
                    <input
                      type="date"
                      value={deadline}
                      onChange={(event) => setDeadline(event.target.value)}
                      readOnly={readOnly}
                    />
                  </Field>
                </div>

                <Field
                  label="Priority"
                  description="Mark how urgent the task is. Priority never changes the scheduled date."
                >
                  <select
                    name="priority"
                    disabled={readOnly}
                    value={priority}
                    onChange={(event) => setPriority(event.target.value)}
                  >
                    <option value="0">None</option>
                    <option value="1">Low</option>
                    <option value="2">Medium</option>
                    <option value="3">High</option>
                  </select>
                </Field>

                {!item.id && (
                  <SearchSelect
                    label="Parent task"
                    description="Choose an open top-level task in this list to create a subtask."
                    placeholder="Find a task"
                    clearLabel="No parent"
                    options={eligible.map((task) => ({
                      value: task.id,
                      label: task.title || "Untitled task",
                      description: task.dueDate ?? task.deadline ?? undefined,
                    }))}
                    value={parentId}
                    onChange={setParentId}
                    disabled={item.readOnly}
                  />
                )}
              </FormSection>
            </fieldset>
          </div>
        </div>
        {!detailed && (deadline || completed) && (
          <ContextHint>
            {[deadline && "Deadline " + deadline, completed && "Completed"]
              .filter(Boolean)
              .join(" · ")}
          </ContextHint>
        )}
        {detailed && (
          <>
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
          </>
        )}
        {!validParent && (
          <p role="alert">
            The parent task is no longer available. Choose another parent or select No parent in
            Detailed.
          </p>
        )}
        {!item.readOnly && !deleting && (
          <SetupProgress steps={{ Title: !!title.trim(), List: validList }} />
        )}
        <ContextHint>
          {repeat ? (
            <>
              <strong>{repeat.occurrence.recurrence}</strong> · Completing or reopening affects only
              this occurrence.
            </>
          ) : item.id ? (
            "Complete or reopen this task only. Check schedules in Tasks."
          ) : (
            "Save the task, then add checklist items and attachments from its page."
          )}
        </ContextHint>
        {item.readOnly || stale ? (
          <div className="actions">
            <button type="button" disabled={busy} onClick={close}>
              Cancel
            </button>
          </div>
        ) : (
          <EditorActions
            item={item}
            close={close}
            busy={busy}
            error={error}
            saveLabel="Save"
            disabled={!title.trim() || !validList || !validParent}
            deleting={deleting}
            setDeleting={setDeleting}
            remove={
              item.id ? () => void write(() => api.deleteTask(item), close, false) : undefined
            }
          >
            {item.id && (
              <ActionIcon
                label="Block time"
                hint="Draft a calendar event from this task. Save the event separately."
                disabled={busy || !calendar.data?.connected || calendar.isError || !title.trim()}
                onClick={() => open(newEvent(date || today, title.trim().slice(0, 240)))}
              >
                <CalendarPlus aria-hidden />
              </ActionIcon>
            )}
          </EditorActions>
        )}
      </form>
    </EditorFrame>
  );
}
