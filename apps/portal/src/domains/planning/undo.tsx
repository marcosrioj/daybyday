import {
  createContext,
  useContext,
  useEffect,
  useState,
  type PropsWithChildren,
} from "react";
import { X } from "lucide-react";
import { IconButton } from "../../shared/ui/controls";
import type { Item } from "../../shared/types/contracts";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/vault";

const UndoContext = createContext<(item: Item) => void>(() => {});
export function useUndo() {
  return useContext(UndoContext);
}

// Never put an item (including in an action closure) in global toast history.
export function UndoProvider({ children }: PropsWithChildren) {
  const { api, write, busy } = useWrite();
  const { t } = useLocale();
  const [previous, remember] = useState<Item | null>(null);
  useEffect(() => {
    if (!previous) return;
    const timer = setTimeout(() => remember(null), 10000);
    return () => clearTimeout(timer);
  }, [previous]);
  return (
    <UndoContext.Provider value={remember}>
      {children}
      {previous && (
        <div className="undo bar" role="status">
          {t("Salvo", "Saved")}
          <button
            disabled={busy}
            onClick={() =>
              void write(
                () =>
                  api.saveItem({ ...previous, version: previous.version + 1 }),
                () => remember(null),
              )
            }
          >
            {t("Desfazer", "Undo")}
          </button>
          <IconButton
            label={t("Fechar", "Close")}
            onClick={() => remember(null)}
          >
            <X />
          </IconButton>
        </div>
      )}
    </UndoContext.Provider>
  );
}
