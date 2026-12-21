import { Unplug } from "lucide-react";
import { useQueryClient } from "@tanstack/react-query";
import { useSession, useWrite } from "../../providers/session";
import { googleConsentUrl } from "../../platform/google";
import { ContextHint } from "../../shared/ui/controls";
import { GoogleImport } from "./google-import";
import { GoogleSync } from "./google-sync";

// A member connects their own Google account for Tasks, Calendar and Gmail. The Google client and its setup stay with
// the owner. The grant is stored encrypted and only this member's sync, mail and assistant connections use it.
export function MemberGoogle() {
  const { session } = useSession();
  const queries = useQueryClient();
  const { api, write, busy, error } = useWrite();
  const connect = () =>
    void write(
      async () => googleConsentUrl(await api.connectGoogle({})),
      (url) => location.assign(url),
      false,
    );
  return (
    <>
      <section className="panel stack" aria-label="Your Google account">
        <div>
          <h2>Your Google account</h2>
          <p>
            {session.connected
              ? `Connected as ${session.email ?? "your Google account"}. Tasks and Calendar sync with it.`
              : "Connect your own Google account to import and sync your Tasks and Calendar and to use Gmail. Nothing of yours is shared with the owner."}
          </p>
        </div>
        <div className="actions">
          {!session.connected && (
            <button className="primary" disabled={busy || import.meta.env.DEV} onClick={connect}>
              Connect Google
            </button>
          )}
          {session.connected && !session.mailConnected && (
            <button disabled={busy || import.meta.env.DEV} onClick={connect}>
              Allow Gmail
            </button>
          )}
          {session.connected && (
            <button
              className="danger"
              disabled={busy}
              onClick={() =>
                void write(
                  () => api.disconnectGoogle(),
                  () => {
                    queries.setQueryData(["session"], {
                      ...session,
                      connected: false,
                      email: null,
                    });
                    void queries.resetQueries({ queryKey: ["google-tasks"] });
                  },
                )
              }
            >
              <Unplug />
              Disconnect
            </button>
          )}
        </div>
        <ContextHint>
          DayByDay asks for Tasks and Calendar, and for Gmail so email can become tasks and events.
          Disconnecting stops syncing and removes your Gmail access. It keeps the records already in
          DayByDay.
        </ContextHint>
        {error && <p role="alert">{error}</p>}
      </section>
      {!import.meta.env.DEV && session.connected && <GoogleImport />}
      {!import.meta.env.DEV && session.connected && <GoogleSync />}
    </>
  );
}
