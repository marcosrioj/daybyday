import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  type PropsWithChildren,
  type ReactNode,
} from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { State } from "../shared/ui/controls";
import { toast } from "sonner";
import { ApiFailure, client, getSession, message, type Api } from "../platform/api";
import type { Session } from "../shared/types/contracts";

type Context = {
  api: Api;
  session: Session;
  signOut: () => Promise<void>;
};

const Account = createContext<Context | null>(null);
export function useSession() {
  return useContext(Account)!;
}

export function useWrite() {
  const { api } = useSession();
  const qc = useQueryClient();
  const [busy, setBusy] = useState(false);
  // A handler of an earlier render still has the earlier state.
  const pending = useRef(false);
  const [failure, setFailure] = useState<{ text: string; code?: string }>();
  async function write<T>(action: () => Promise<T>, success?: (result: T) => void, notice = true) {
    if (pending.current || api.disposed()) return;
    pending.current = true;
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
      pending.current = false;
      setBusy(false);
    }
  }
  return { api, busy, error: failure?.text ?? "", errorCode: failure?.code, write };
}

const sessionKey = ["session"];
export function SessionProvider({ children, entry }: PropsWithChildren<{ entry: ReactNode }>) {
  const queries = useQueryClient();
  const session = useQuery({ queryKey: sessionKey, queryFn: getSession });
  const csrf = session.data?.csrf;
  const denied = session.error instanceof ApiFailure && session.error.status === 401;
  const authenticated = session.data?.authenticated === true && !denied;
  const wasAuthenticated = useRef(false);
  const expiresUtc = session.data?.expiresUtc;
  const channel = useRef<BroadcastChannel | null>(null);
  const reset = useCallback(() => {
    // Cancel a stale in-flight status response before checking for a new CSRF cookie.
    void queries.resetQueries({ queryKey: sessionKey });
  }, [queries]);
  const api = useMemo(() => {
    if (!csrf) return null;
    const instance = client(
      { csrf },
      (status) => {
        if (authenticated && status === 401) {
          instance.dispose();
          reset();
        } else void queries.invalidateQueries({ queryKey: sessionKey });
      },
      () => toast.warning("Change saved. DayByDay could not confirm the activity log entry."),
    );
    return instance;
  }, [csrf, authenticated, queries, reset]);
  useLayoutEffect(() => () => api?.dispose(), [api]);
  useLayoutEffect(() => {
    if (wasAuthenticated.current && !authenticated) {
      queries.removeQueries({ predicate: (query) => query.queryKey[0] !== "session" });
      toast.dismiss();
      history.replaceState(null, "", "/");
      document.title = "DayByDay";
    }
    wasAuthenticated.current = authenticated;
  }, [authenticated, queries]);
  useEffect(() => {
    if (!authenticated || !expiresUtc || !api) return;
    const expires = Date.parse(expiresUtc);
    let timer: number;
    function check() {
      window.clearTimeout(timer);
      const remaining = expires - Date.now();
      if (remaining <= 0) {
        api?.dispose();
        reset();
      } else {
        // A 30-day timeout exceeds the browser timer limit.
        timer = window.setTimeout(check, Math.min(remaining, 86_400_000));
      }
    }
    check();
    document.addEventListener("visibilitychange", check, true);
    if (typeof BroadcastChannel !== "undefined") {
      channel.current = new BroadcastChannel("daybyday-session");
      channel.current.onmessage = () => {
        api.dispose();
        reset();
      };
    }
    return () => {
      window.clearTimeout(timer);
      document.removeEventListener("visibilitychange", check, true);
      channel.current?.close();
      channel.current = null;
    };
  }, [authenticated, expiresUtc, api, reset]);
  async function signOut() {
    if (!api || api.disposed()) return;
    try {
      if (!(await api.logout())) throw new Error();
    } catch {
      if (!api.disposed())
        toast.error("Could not confirm sign-out. Keep this browser private and try again.");
      return;
    }
    api.dispose();
    channel.current?.postMessage("logout");
    reset();
  }
  if (!session.data || !api || denied) {
    return (
      <main className="entry">
        <State pending={session.isPending} error={session.isError} retry={session.refetch} />
      </main>
    );
  }
  return (
    <Account.Provider
      key={authenticated ? "user" : "login"}
      value={{ api, session: session.data, signOut }}
    >
      {authenticated ? children : entry}
    </Account.Provider>
  );
}
