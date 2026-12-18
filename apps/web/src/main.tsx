import { useEffect, useState, lazy, Suspense } from "react";
import { createRoot } from "react-dom/client";
import { Toaster } from "sonner";
import { UndoProvider } from "./domains/planning/undo";
import { PreferencesProvider, usePreferences } from "./providers/preferences";
import { VaultProvider } from "./providers/vault";
import { Access } from "./domains/security/access";
import { NewMcpKey } from "./domains/security/mcp-dialogs";
import { takeGoogleRedirect, finishGoogleRedirect } from "./platform/google";
import { getSession } from "./platform/api";
import type { Session } from "./shared/types/contracts";
import { State } from "./shared/ui/controls";
import "./css/app.css";

let googleRedirect = takeGoogleRedirect();
const Workspace = lazy(() => import("./app/workspace").then((mod) => ({ default: mod.Workspace })));
function App() {
  const { theme } = usePreferences();
  const [googleFeedback, setGoogleFeedback] = useState("");
  const [session, setSession] = useState<Session>();
  const [initialMcpKey, setInitialMcpKey] = useState<string>();
  const [error, setError] = useState(false);
  const [failed, setFailed] = useState(false);
  function refresh() {
    setError(false);
    const redirect = googleRedirect;
    googleRedirect = undefined;
    void getSession()
      .then(async (current) => {
        if (redirect) {
          setGoogleFeedback(await finishGoogleRedirect(current, redirect));
          return getSession();
        }
        return current;
      })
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
        open={(next, key) => {
          setFailed(false);
          setInitialMcpKey(key);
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
        setGoogleFeedback("");
        setInitialMcpKey(undefined);
        setSession({ ...session, unlocked: false, csrf: "" });
      }}
    >
      <Suspense fallback={<State pending error={false} retry={refresh} />}>
        <UndoProvider>
          <Workspace googleFeedback={googleFeedback} />
        </UndoProvider>
      </Suspense>
      {initialMcpKey && (
        <NewMcpKey initial secret={initialMcpKey} close={() => setInitialMcpKey(undefined)} />
      )}
      <Toaster theme={theme} position="bottom-right" closeButton />
    </VaultProvider>
  );
}

createRoot(document.getElementById("root")!).render(
  <PreferencesProvider>
    <App />
  </PreferencesProvider>,
);
