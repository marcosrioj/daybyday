import {
  useContext,
  createContext,
  useEffect,
  useState,
  type PropsWithChildren,
} from "react";
import {
  QueryClient,
  QueryClientProvider,
  useQueryClient,
} from "@tanstack/react-query";
import { toast } from "sonner";
import {
  ApiFailure,
  client,
  getSession,
  message,
  type Api,
} from "../platform/api";
import type { Session } from "../shared/types/contracts";
import { connect } from "../shared/realtime/connection";
import { useLocale } from "./preferences";

type Context = {
  api: Api;
  idleMinutes: number;
  lock: () => void;
  changed: () => void;
};
const Vault = createContext<Context | null>(null);
export function useVault() {
  return useContext(Vault)!;
}
export function useWrite() {
  const { api } = useVault();
  const qc = useQueryClient();
  const { t } = useLocale();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  async function write<T>(
    action: () => Promise<T>,
    success?: (result: T) => void,
    notice = true,
  ) {
    if (busy || api.locked()) return;
    setBusy(true);
    setError("");
    try {
      const result = await action();
      if (api.locked()) return;
      void qc.invalidateQueries();
      success?.(result);
      if (notice) toast.success(t("Salvo", "Saved"));
    } catch (e) {
      if (!api.locked()) {
        const text = message(e, t);
        setError(text);
        toast.error(text);
        void qc.invalidateQueries();
      }
    } finally {
      setBusy(false);
    }
  }
  return { api, busy, error, write };
}
export function VaultProvider({
  session,
  close,
  children,
}: PropsWithChildren<{ session: Session; close: (failed?: boolean) => void }>) {
  const [{ qc, api, lock, channel, drop }] = useState(() => {
    const qc = new QueryClient({
      defaultOptions: {
        queries: { retry: false, refetchInterval: 30000, staleTime: 5000 },
      },
    });
    const channel = new BroadcastChannel("daybyday-session");
    function drop(notify = true, manual = false) {
      if (api.locked()) return;
      if (notify) channel.postMessage("locked");
      api.dispose();
      qc.clear();
      toast.dismiss();
      document.documentElement.classList.remove("shield");
      close();
      if (manual)
        void api.lock().catch((error) => {
          if (!(error instanceof ApiFailure && error.status === 401))
            close(true);
        });
    }
    const api = client(session, () => drop(true, true));
    return { qc, api, lock: () => drop(true, true), channel, drop };
  });
  useEffect(() => {
    let checking = false;
    let activity = 0;
    const refresh = () => {
      if (!api.locked()) void qc.invalidateQueries();
    };
    const disconnect = connect(
      refresh,
      () => drop(),
      () => void check(),
    );
    channel.onmessage = (e) => {
      if (e.data === "locked") drop(false);
    };
    const shield = () => document.documentElement.classList.add("shield");
    async function check() {
      if (checking || api.locked()) return;
      checking = true;
      try {
        const result = await getSession();
        if (api.locked()) return;
        if (!result.unlocked || result.csrf !== session.csrf) drop(false);
        else if (!document.hidden)
          document.documentElement.classList.remove("shield");
      } catch {
        drop(true, true);
      } finally {
        checking = false;
      }
    }
    function visibility() {
      shield();
      if (!document.hidden) void check();
    }
    function human(e: Event) {
      if (
        !e.isTrusted ||
        document.hidden ||
        document.documentElement.classList.contains("shield") ||
        Date.now() - activity < 10000
      )
        return;
      activity = Date.now();
      void api.activity().catch(() => drop(true, true));
    }
    const timer = setInterval(check, 10000);
    window.addEventListener("pointerdown", human, true);
    window.addEventListener("keydown", human, true);
    document.addEventListener("visibilitychange", visibility);
    window.addEventListener("pagehide", shield);
    window.addEventListener("pageshow", visibility);
    window.addEventListener("focus", check);
    return () => {
      clearInterval(timer);
      disconnect();
      channel.close();
      window.removeEventListener("pointerdown", human, true);
      window.removeEventListener("keydown", human, true);
      document.removeEventListener("visibilitychange", visibility);
      window.removeEventListener("pagehide", shield);
      window.removeEventListener("pageshow", visibility);
      window.removeEventListener("focus", check);
    };
  }, [qc, api, channel, drop, session.csrf]);
  return (
    <QueryClientProvider client={qc}>
      <Vault.Provider
        value={{
          api,
          lock,
          changed: () => drop(),
          idleMinutes: session.idleMinutes,
        }}
      >
        {children}
      </Vault.Provider>
    </QueryClientProvider>
  );
}
