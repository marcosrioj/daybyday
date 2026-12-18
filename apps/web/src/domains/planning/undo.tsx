import { createContext, useContext, useEffect, useState, type PropsWithChildren } from "react";
import { X } from "lucide-react";
import { IconButton } from "../../shared/ui/controls";
import type { Item } from "../../shared/types/contracts";
import { useWrite } from "../../providers/session";

import { useTasks } from "./google-tasks";
type Change = { previous: Item; next: Item };
const UndoContext = createContext<(change: Change) => void>(() => {});
export function useUndo() {
  return useContext(UndoContext);
}

// Never put an item (including in an action closure) in global toast history.
export function UndoProvider({ children }: PropsWithChildren) {
  const { api, write, busy } = useWrite();
  const [change, remember] = useState<Change | null>(null);
  const query = useTasks(!!change);
  const previous = change?.previous;
  const latest = query.data?.tasks.find(
    (task) => task.id === previous?.id && task.listId === previous.listId,
  );
  // Only use the fresh revision when it still matches the fields we just wrote.
  const undo =
    change &&
    latest &&
    !query.isError &&
    latest.etag !== change.previous.etag &&
    latest.completed === change.next.completed &&
    latest.dueDate === change.next.dueDate &&
    latest.title === change.next.title &&
    latest.description === change.next.description
      ? { ...change.previous, etag: latest.etag }
      : null;
  useEffect(() => {
    if (!previous) return;
    const timer = setTimeout(() => remember(null), 10000);
    return () => clearTimeout(timer);
  }, [previous]);
  return (
    <UndoContext.Provider value={remember}>
      {children}
      {undo && (
        <div className="undo bar" role="status">
          Saved
          <button
            disabled={busy}
            onClick={() =>
              void write(
                () =>
                  undo.completed !== latest?.completed
                    ? api.setTaskCompletion(undo, undo.completed)
                    : api.saveItem(undo),
                () => remember(null),
              )
            }
          >
            Undo
          </button>
          <IconButton label="Close" onClick={() => remember(null)}>
            <X />
          </IconButton>
        </div>
      )}
    </UndoContext.Provider>
  );
}
