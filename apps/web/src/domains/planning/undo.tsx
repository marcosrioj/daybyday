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
import type { Receipt } from "../../platform/api";
import type { SavedChange } from "../../shared/ui/batch-dialog";
import { IconButton } from "../../shared/ui/controls";
import { useWrite } from "../../providers/session";

const UndoContext = createContext<(change: Receipt | SavedChange) => void>(() => {});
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

// An undo names the operation of the change and never writes the old values again, so everything that the change did goes
// back with it. Never put an item (including in an action closure) in global toast history.
export function UndoProvider({ children }: PropsWithChildren) {
  const { api, write, busy } = useWrite();
  const [single, setSingle] = useState<SavedChange | null>(null);
  // Several records changed together can always go back while the notice is there, so it stays until it is closed.
  const [batch, setBatch] = useState<SavedChange | null>(null);
  useEffect(() => {
    if (!single) return;
    const timer = setTimeout(() => setSingle(null), 10000);
    return () => clearTimeout(timer);
  }, [single]);
  const remember = useCallback((change: Receipt | SavedChange) => {
    const { kind, operation } = change;
    if ("label" in change) setBatch(change);
    else if (operation) setSingle({ label: "Saved", kind, operation });
  }, []);
  // A newer change may have taken the place of this one.
  function close(change: SavedChange) {
    const clear = (current: SavedChange | null) => (current === change ? null : current);
    setSingle(clear);
    setBatch(clear);
  }
  function undo(change: SavedChange) {
    void write(
      () => api.undoChange(change.kind, change.operation),
      () => {
        close(change);
        toast.success("Undone");
      },
      false,
    );
  }
  return (
    <UndoContext.Provider value={remember}>
      {children}
      <div className="undo-notices">
        {[batch, single].map(
          (change) =>
            change && (
              <Notice
                key={change.operation}
                label={change.label}
                name={change === batch ? "Undo · " + change.label : undefined}
                busy={busy}
                undo={() => undo(change)}
                close={() => close(change)}
              />
            ),
        )}
      </div>
    </UndoContext.Provider>
  );
}
