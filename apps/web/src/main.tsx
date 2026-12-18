import { useEffect, useState, lazy, Suspense } from "react";
import { createRoot } from "react-dom/client";
import { Toaster } from "sonner";
import { UndoProvider } from "./domains/planning/undo";
import { PreferencesProvider } from "./providers/preferences";
import { VaultProvider } from "./providers/vault";
import { Access } from "./domains/security/access";
import { getSession } from "./platform/api";
import type { Session } from "./shared/types/contracts";
import { State } from "./shared/ui/controls";
import "./css/app.css";

const Workspace = lazy(() =>
  import("./app/workspace").then((mod) => ({ default: mod.Workspace })),
);
function App() {
  const [session, setSession] = useState<Session>();
  const [error, setError] = useState(false);
  const [failed, setFailed] = useState(false);
  function refresh() {
    setError(false);
    void getSession()
      .then(setSession)
      .catch(() => setError(true));
  }
  useEffect(refresh, []);
  if (!session)
    return (
      <main className="entry">
        <State pending={!error} error={error} retry={refresh} />
      </main>
    );
  if (!session.unlocked)
    return (
      <Access
        session={session}
        open={(next) => {
          setFailed(false);
          setSession(next);
        }}
        failed={failed}
      />
    );
  return (
    <VaultProvider
      session={session}
      close={(failed) => {
        setFailed(Boolean(failed));
        setSession({ ...session, unlocked: false, csrf: "" });
      }}
    >
      <Suspense fallback={<State pending error={false} retry={refresh} />}>
        <UndoProvider>
          <Workspace />
        </UndoProvider>
      </Suspense>
      <Toaster theme="system" position="bottom-center" />
    </VaultProvider>
  );
}

createRoot(document.getElementById("root")!).render(
  <PreferencesProvider>
    <App />
  </PreferencesProvider>,
);
