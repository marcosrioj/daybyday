import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useState,
  type PropsWithChildren,
} from "react";
import { X } from "lucide-react";
import { toast } from "sonner";
import type { BatchChange } from "../../shared/ui/batch-dialog";
import { IconButton } from "../../shared/ui/controls";
import type { Item } from "../../shared/types/contracts";
import { useWrite } from "../../providers/session";

import { useTasks } from "./tasks";
type Change = { previous: Item; next: Item };
const UndoContext = createContext<(change: Change | BatchChange) => void>(() => {});
export function useUndo() {
  return useContext(UndoContext);
}

type NoticeProps = { label: string; name?: string; undo: () => void; close: () => void };

function Notice({ label, name, busy, undo, close }: NoticeProps & { busy: boolean }) {
  return (
    <div className="undo bar" role="status">
      {label}
      <button disabled={busy} aria-label={name} onClick={undo}>
        Undo
      </button>
      <IconButton label="Close" onClick={close}>
        <X />
      </IconButton>
    </div>
  );
}

// Never put an item (including in an action closure) in global toast history.
export function UndoProvider({ children }: PropsWithChildren) {
  const { api, write, busy } = useWrite();
  const [change, setChange] = useState<Change | null>(null);
  // Several records changed together can always go back while the notice is there, so it stays until it is closed.
  const [batch, setBatch] = useState<BatchChange | null>(null);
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
    const timer = setTimeout(() => setChange(null), 10000);
    return () => clearTimeout(timer);
  }, [previous]);
  const remember = useCallback((next: Change | BatchChange) => {
    if ("operation" in next) setBatch(next);
    else setChange(next);
  }, []);
  return (
    <UndoContext.Provider value={remember}>
      {children}
      <div className="undo-notices">
        {batch && (
          <Notice
            key={batch.operation}
            label={batch.label}
            name={"Undo · " + batch.label}
            busy={busy}
            undo={() =>
              void write(
                () => api.undoChange(batch.kind, batch.operation),
                () => {
                  setBatch((current) => (current === batch ? null : current));
                  toast.success("Undone");
                },
                false,
              )
            }
            close={() => setBatch(null)}
          />
        )}
        {undo && (
          <Notice
            label="Saved"
            busy={busy}
            undo={() =>
              void write(
                () =>
                  undo.completed !== latest?.completed
                    ? api.setTaskCompletion(undo, undo.completed)
                    : api.saveItem(undo),
                () => setChange(null),
              )
            }
            close={() => setChange(null)}
          />
        )}
      </div>
    </UndoContext.Provider>
  );
}
