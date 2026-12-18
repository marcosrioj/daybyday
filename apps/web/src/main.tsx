import { createRoot } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { Toaster } from "sonner";
import { Workspace } from "./app/workspace";
import { UndoProvider } from "./domains/planning/undo";
import { PreferencesProvider, usePreferences } from "./providers/preferences";
import { SessionProvider } from "./providers/session";
import { visit } from "./shared/lib/route";
import { consumeGoogleResult } from "./platform/google";
import "./css/app.css";

const googleResult = consumeGoogleResult();
if (googleResult) visit("settings", ["google"], true);
const queries = new QueryClient({
  defaultOptions: {
    queries: { retry: false, refetchInterval: 30_000, staleTime: 5000 },
  },
});

function App() {
  const { theme } = usePreferences();
  return (
    <QueryClientProvider client={queries}>
      <SessionProvider>
        <UndoProvider>
          <Workspace googleResult={googleResult} />
        </UndoProvider>
        <Toaster theme={theme} position="bottom-right" closeButton />
      </SessionProvider>
    </QueryClientProvider>
  );
}

createRoot(document.getElementById("root")!).render(
  <PreferencesProvider>
    <App />
  </PreferencesProvider>,
);
