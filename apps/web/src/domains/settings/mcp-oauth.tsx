import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Check, Unplug, X } from "lucide-react";
import { ApiFailure, message } from "../../platform/api";
import { useSession, useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { manual, permissions } from "./permissions";

const titles = permissions;

function when(value?: string | null) {
  return value ? new Date(value).toLocaleString() : "Never";
}

const events = new Map([
  ["client_registered", "A client registered"],
  ["approved", "You approved a connection"],
  ["denied", "You declined a request"],
  ["token_issued", "Tokens issued"],
  ["token_refreshed", "Tokens renewed"],
  ["token_revoked", "A token was revoked"],
  ["revoked", "You disconnected a connection"],
  ["code_reused", "A used code came back, so the connection was closed"],
  ["refresh_reused", "A used refresh token came back, so the connection was closed"],
]);

// The page an assistant sends the user to. Nothing is shared until they answer.
export function OAuthConsent({ id }: { id: string }) {
  const { api } = useSession();
  const { navigate } = useRoute();
  const { write, busy, error } = useWrite();
  const request = useQuery({
    queryKey: ["oauth-request", id],
    queryFn: () => api.oauthRequest(id),
    retry: false,
  });
  const [chosen, setChosen] = useState<string[] | null>(null);
  const data = request.data;
  const selected = chosen ?? data?.requested.filter((scope) => !manual.has(scope)) ?? [];
  function answer(approve: boolean) {
    void write(
      () => api.decideOAuth(id, { approve, scopes: approve ? selected : [] }),
      (location) => {
        // Only an address with a scheme the client registered can come back. Open it as given.
        if (typeof location === "string" && /^[a-z][a-z0-9+.-]*:/i.test(location))
          window.location.assign(location);
      },
      false,
    );
  }
  // An address belongs to one user. Another account can neither read nor answer the request.
  if (request.error instanceof ApiFailure && request.error.code === "oauth_address_mismatch")
    return (
      <section className="panel stack" aria-label="Connect an assistant">
        <h2>This request is for another address</h2>
        <p role="alert">{message(request.error)}</p>
        <div className="actions">
          <button onClick={() => navigate(["mcp"], true)}>Close</button>
        </div>
      </section>
    );
  // A request lives for ten minutes and is answered once, so a missing one is the usual failure.
  if (request.isError)
    return (
      <section className="panel stack" aria-label="Connect an assistant">
        <h2>This request is no longer open</h2>
        <p role="alert">
          It expired or was already answered. Start the connection again from the assistant.
        </p>
        <div className="actions">
          <button onClick={() => navigate(["mcp"], true)}>Close</button>
        </div>
      </section>
    );
  return (
    <State pending={request.isPending} error={false} retry={request.refetch}>
      {data && (
        <section className="panel stack" aria-label="Connect an assistant">
          <h2>Connect {data.clientName}?</h2>
          <p>
            After you answer, your browser returns to <strong>{data.redirectHost}</strong>. Only
            continue if you started this from that assistant.
          </p>
          <fieldset disabled={busy} className="min-w-0">
            <legend>
              <strong>What it may do</strong>
            </legend>
            <div className="permissions">
              {data.available.map((scope) => (
                <label key={scope} className="check">
                  <input
                    type="checkbox"
                    checked={selected.includes(scope)}
                    onChange={(e) =>
                      setChosen(
                        e.target.checked
                          ? [...selected, scope]
                          : selected.filter((s) => s !== scope),
                      )
                    }
                  />
                  <span>
                    {titles.get(scope) ?? scope}
                    <small>
                      {scope}
                      {data.requested.includes(scope) ? " · requested" : ""}
                    </small>
                  </span>
                </label>
              ))}
            </div>
          </fieldset>
          {data.requested.some((scope) => manual.has(scope) && !selected.includes(scope)) && (
            <p role="status">
              {data.clientName} also asked to send and delete email. Select it only if you want
              that.
            </p>
          )}
          {!selected.length && <p role="status">Select at least one permission, or decline.</p>}
          <ContextHint>
            You can disconnect it at any time in Settings → MCP access. This request expires at{" "}
            {when(data.expiresUtc)}.
          </ContextHint>
          {error && <p role="alert">{error}</p>}
          <div className="actions">
            <button
              className="primary"
              disabled={busy || !selected.length}
              onClick={() => answer(true)}
            >
              <Check />
              Allow
            </button>
            <button disabled={busy} onClick={() => answer(false)}>
              <X />
              Decline
            </button>
            <button disabled={busy} onClick={() => navigate(["mcp"], true)}>
              Close
            </button>
          </div>
        </section>
      )}
    </State>
  );
}

// Every assistant the user approved, with a way to end each connection and a short log of what happened.
export function OAuthConnections() {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const [ending, setEnding] = useState<string | null>(null);
  const connections = useQuery({ queryKey: ["oauth-connections"], queryFn: api.oauthConnections });
  const audit = useQuery({ queryKey: ["oauth-audit"], queryFn: api.oauthAudit });
  const items = Array.isArray(connections.data?.items) ? connections.data.items : [];
  const log = Array.isArray(audit.data?.items) ? audit.data.items : [];
  const target = items.find((item) => item.id === ending);
  return (
    <section className="panel stack" aria-label="Connected assistants">
      <h2>Connected assistants</h2>
      <p>
        Assistants that sign in with OAuth appear here. Tokens last 15 minutes and renew until you
        disconnect them.
      </p>
      <State
        pending={connections.isPending}
        error={connections.isError}
        retry={connections.refetch}
      >
        {items.length === 0 ? (
          <p>No assistant is connected.</p>
        ) : (
          <ul className="stack">
            {items.map((item) => (
              <li key={item.id} className="between">
                <div>
                  <h3>{item.clientName}</h3>
                  <p>{item.scopes.join(" · ")}</p>
                  <small>
                    Connected {when(item.createdUtc)} · Last used {when(item.lastUsedUtc)}
                  </small>
                </div>
                <button className="danger" disabled={busy} onClick={() => setEnding(item.id)}>
                  <Unplug />
                  Disconnect
                </button>
              </li>
            ))}
          </ul>
        )}
      </State>
      {error && <p role="alert">{error}</p>}
      {log.length > 0 && (
        <details>
          <summary>Recent activity</summary>
          <ul>
            {log.map((entry, index) => (
              <li key={index}>
                {when(entry.timeUtc)} · {events.get(entry.event) ?? entry.event}
                {entry.clientName ? ` · ${entry.clientName}` : ""}
              </li>
            ))}
          </ul>
        </details>
      )}
      {target && (
        <Dialog title={`Disconnect ${target.clientName}`} close={() => setEnding(null)}>
          <div className="stack">
            <p>Its tokens stop working at once. It must ask for your approval again to return.</p>
            <div className="actions">
              <button data-focus onClick={() => setEnding(null)}>
                Cancel
              </button>
              <button
                className="danger"
                onClick={() => {
                  setEnding(null);
                  void write(() => api.disconnectOAuth(target.id));
                }}
              >
                Disconnect
              </button>
            </div>
          </div>
        </Dialog>
      )}
    </section>
  );
}
