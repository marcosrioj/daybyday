import {
  createContext,
  useContext,
  useEffect,
  useMemo,
  useState,
  type PropsWithChildren,
} from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { State } from "../shared/ui/controls";
import { toast } from "sonner";
import { ApiFailure, client, getSession, message, type Api } from "../platform/api";
import type { Session } from "../shared/types/contracts";

type Context = {
  api: Api;
  session: Session;
};

const Account = createContext<Context | null>(null);
export function useSession() {
  return useContext(Account)!;
}

export function useWrite() {
  const { api } = useSession();
  const qc = useQueryClient();
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState<{ text: string; code?: string }>();
  async function write<T>(action: () => Promise<T>, success?: (result: T) => void, notice = true) {
    if (busy || api.disposed()) return;
    setBusy(true);
    setFailure(undefined);
    try {
      const result = await action();
      if (api.disposed()) return;
      void qc.invalidateQueries();
      success?.(result);
      if (notice) toast.success("Saved");
    } catch (e) {
      if (!api.disposed()) {
        const text = message(e);
        setFailure({ text, code: e instanceof ApiFailure ? e.code : undefined });
        toast.error(text);
        void qc.invalidateQueries();
      }
    } finally {
      setBusy(false);
    }
  }
  return { api, busy, error: failure?.text ?? "", errorCode: failure?.code, write };
}

export function SessionProvider({ children }: PropsWithChildren) {
  const queries = useQueryClient();
  const session = useQuery({ queryKey: ["session"], queryFn: getSession });
  const csrf = session.data?.csrf;
  const api = useMemo(
    () =>
      csrf
        ? client(
            { csrf },
            () => void queries.invalidateQueries({ queryKey: ["session"] }),
            () => toast.warning("Change saved. DayByDay could not confirm the activity log entry."),
          )
        : null,
    [csrf, queries],
  );
  useEffect(() => () => api?.dispose(), [api]);
  if (!session.data || !api) {
    return (
      <main className="entry">
        <State pending={session.isPending} error={session.isError} retry={session.refetch} />
      </main>
    );
  }
  return <Account.Provider value={{ api, session: session.data }}>{children}</Account.Provider>;
}
