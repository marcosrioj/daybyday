import { useState, type FormEvent } from "react";
import { ListPlus, Trash2 } from "lucide-react";
import { useRoute } from "../../shared/lib/route";
import { useWrite } from "../../providers/session";
import { Field } from "../../shared/ui/form-fields";
import type { Item, TaskList } from "../../shared/types/contracts";

export function TaskListsLink() {
  const { path, navigate } = useRoute();
  return (
    <button className="inline-link" onClick={() => navigate([...path, "overlay", "lists"])}>
      <ListPlus /> Manage lists
    </button>
  );
}

type Props = { lists: TaskList[]; items: Item[] };

// Creates, renames and deletes the lists that hold tasks. A list that still has tasks is deleted only after
// choosing where its tasks go.
export function TaskListsDialogContent({ lists, items }: Props) {
  const { api, busy, error, write } = useWrite();
  const [name, setName] = useState("");
  const real = lists.filter((list) => list.id !== "@default");
  const counts = new Map<string, number>();
  for (const item of items) counts.set(item.listId, (counts.get(item.listId) ?? 0) + 1);
  function add(event: FormEvent) {
    event.preventDefault();
    if (!name.trim()) return;
    void write(
      () => api.createTaskList(name.trim()),
      () => setName(""),
    );
  }
  return (
    <div className="stack task-lists">
      <p className="hint">
        A task belongs to one list. Names differ from list to list and hold up to 200 characters.
      </p>
      <form className="field-form" onSubmit={add} aria-label="New list">
        <div className="pair">
          <Field label="New list" description="Name a list for a group of tasks, such as Work.">
            <input
              data-focus
              value={name}
              maxLength={200}
              onChange={(event) => setName(event.target.value)}
            />
          </Field>
          <div className="actions">
            <button type="submit" disabled={busy || !name.trim()}>
              Add list
            </button>
          </div>
        </div>
      </form>
      {error && <p role="alert">{error}</p>}
      {!real.length && (
        <p role="status">
          There are no lists yet. The first task creates My Tasks, or add a list above.
        </p>
      )}
      <ul className="list-rows">
        {real.map((list) => (
          <ListRow
            key={list.id}
            list={list}
            count={counts.get(list.id) ?? 0}
            others={real.filter((other) => other.id !== list.id)}
            busy={busy}
            rename={(title) => write(() => api.renameTaskList(list.id, title))}
            remove={(tasks, done) => write(() => api.deleteTaskList(list.id, tasks), done)}
          />
        ))}
      </ul>
    </div>
  );
}

function ListRow({
  list,
  count,
  others,
  busy,
  rename,
  remove,
}: {
  list: TaskList;
  count: number;
  others: TaskList[];
  busy: boolean;
  rename: (title: string) => Promise<void>;
  remove: (
    tasks: { moveTo: string } | { deleteTasks: true } | null,
    done: () => void,
  ) => Promise<void>;
}) {
  const [title, setTitle] = useState(list.title);
  const [deleting, setDeleting] = useState(false);
  const [choice, setChoice] = useState<"move" | "delete">(others.length ? "move" : "delete");
  const [target, setTarget] = useState(others[0]?.id ?? "");
  const moveTarget = others.some((other) => other.id === target) ? target : (others[0]?.id ?? "");
  const noun = count === 1 ? "task" : "tasks";
  function save(event: FormEvent) {
    event.preventDefault();
    if (title.trim() && title.trim() !== list.title) void rename(title.trim());
  }
  return (
    <li>
      <form className="field-form" onSubmit={save} aria-label={"List " + list.title}>
        <div className="pair">
          <Field label="List name" description={`${count} ${noun} in this list.`}>
            <input
              value={title}
              maxLength={200}
              onChange={(event) => setTitle(event.target.value)}
            />
          </Field>
          <div className="actions">
            <button type="submit" disabled={busy || !title.trim() || title.trim() === list.title}>
              Rename
            </button>
            <button
              type="button"
              disabled={busy}
              aria-expanded={deleting}
              onClick={() => setDeleting(!deleting)}
            >
              <Trash2 /> Delete
            </button>
          </div>
        </div>
      </form>
      {deleting && (
        <div className="notice stack" role="group" aria-label={"Delete " + list.title}>
          {count === 0 ? (
            <p>This list is empty.</p>
          ) : (
            <fieldset>
              <legend>
                {count} {noun} in {list.title}
              </legend>
              {others.length > 0 && (
                <label>
                  <input
                    type="radio"
                    name={"tasks-" + list.id}
                    checked={choice === "move"}
                    onChange={() => setChoice("move")}
                  />{" "}
                  Move them to another list
                </label>
              )}
              {choice === "move" && others.length > 0 && (
                <Field label="Move to" description="Choose the list that receives the tasks.">
                  <select value={moveTarget} onChange={(event) => setTarget(event.target.value)}>
                    {others.map((other) => (
                      <option key={other.id} value={other.id}>
                        {other.title}
                      </option>
                    ))}
                  </select>
                </Field>
              )}
              <label>
                <input
                  type="radio"
                  name={"tasks-" + list.id}
                  checked={choice === "delete" || !others.length}
                  onChange={() => setChoice("delete")}
                />{" "}
                Delete the {noun} with the list
              </label>
            </fieldset>
          )}
          <div className="actions">
            <button
              disabled={busy}
              onClick={() =>
                void remove(
                  count === 0
                    ? null
                    : choice === "move" && moveTarget
                      ? { moveTo: moveTarget }
                      : { deleteTasks: true },
                  () => setDeleting(false),
                )
              }
            >
              Delete list
            </button>
            <button type="button" disabled={busy} onClick={() => setDeleting(false)}>
              Keep list
            </button>
          </div>
        </div>
      )}
    </li>
  );
}
