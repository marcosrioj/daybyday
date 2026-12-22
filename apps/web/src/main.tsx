import { createRoot } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { Workspace } from "./app/workspace";
import { UndoProvider } from "./domains/planning/undo";
import { publicPage } from "./domains/settings/public-page";
import { SignIn } from "./domains/settings/sign-in";
import { PreferencesProvider } from "./providers/preferences";
import { SessionProvider } from "./providers/session";
import { consumeConsentOutcome } from "./platform/providers";
import "./css/app.css";

const outcome = consumeConsentOutcome();
const queries = new QueryClient({
  defaultOptions: {
    queries: { retry: false, refetchInterval: 30_000, staleTime: 5000 },
  },
});

function App() {
  return (
    <QueryClientProvider client={queries}>
      <SessionProvider entry={<SignIn outcome={outcome} />}>
        <UndoProvider>
          <Workspace outcome={outcome} />
        </UndoProvider>
      </SessionProvider>
    </QueryClientProvider>
  );
}

const root = createRoot(document.getElementById("root")!);
root.render(<PreferencesProvider>{publicPage(location.pathname) ?? <App />}</PreferencesProvider>);

// A history snapshot must never restore a private workspace after this browser signed out.
window.addEventListener("pagehide", (event) => {
  if (event.persisted) {
    root.unmount();
    queries.clear();
  }
});
window.addEventListener("pageshow", (event) => {
  if (event.persisted) location.reload();
});
