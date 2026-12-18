import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { KeyRound } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useVault, useWrite } from "../../providers/vault";
import type { McpGrant } from "../../shared/types/contracts";
import { ContextHint, State } from "../../shared/ui/controls";
import { McpDialog, NewMcpKey } from "../security/mcp-dialogs";

const permissions = [
  [
    "today:read",
    "Today’s counts",
    "Read the daily summary without item details.",
  ],
  [
    "planning:read",
    "Read planning",
    "View tasks, events, notes and their history.",
  ],
  [
    "planning:write",
    "Edit planning",
    "Create or update tasks, events and notes.",
  ],
  [
    "automation:read",
    "Read automation",
    "View routines, schedule previews and runs.",
  ],
  [
    "automation:write",
    "Edit automation",
    "Create or update routines and request runs.",
  ],
] as const;

function GrantEditor({
  grant,
  generated,
}: {
  grant: McpGrant;
  generated: (key: string) => void;
}) {
  const { api, write, busy, error } = useWrite();
  const [selected, setSelected] = useState<string[]>(
    grant.keyId ? grant.scopes : ["today:read"],
  );
  const [days, setDays] = useState(1);
  const [action, setAction] = useState<"issue" | "revoke" | null>(null);
  const issue = grant.keyId ? "Replace key" : "Generate key";
  const scopes = permissions.filter(([scope]) => selected.includes(scope));
  const expiry =
    days === 0
      ? "No automatic expiry"
      : days === 1
        ? "24 hours"
        : days + " days";
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const enabled = action === "issue";
    const passphrase = String(
      new FormData(event.currentTarget).get("passphrase"),
    );
    setAction(null);
    void write(
      () =>
        api.configureMcpAccess({
          passphrase,
          enabled,
          expectedKeyId: grant.keyId,
          scopes: enabled ? scopes.map(([scope]) => scope) : [],
          expiresInDays: enabled ? days : 1,
        }),
      generated,
      !enabled,
    );
  }
  return (
    <>
      <fieldset disabled={busy} className="min-w-0">
        <legend>
          <strong>Permissions for the new key</strong>
        </legend>
        <ContextHint>
          Choose read and write access separately. Only you can approve
          proposals in the local app.
        </ContextHint>
        <div className="mcp-permissions">
          {permissions.map(([scope, label, detail]) => (
            <label key={scope}>
              <input
                type="checkbox"
                value={scope}
                checked={selected.includes(scope)}
                onChange={(e) =>
                  setSelected(
                    e.target.checked
                      ? [...selected, scope]
                      : selected.filter((value) => value !== scope),
                  )
                }
              />
              <span>
                {label}
                <small className="meta">{detail}</small>
              </span>
            </label>
          ))}
        </div>
      </fieldset>
      <label>
        Key expiry
        <select
          disabled={busy}
          value={days}
          onChange={(e) => setDays(Number(e.target.value))}
        >
          <option value="1">After 24 hours</option>
          <option value="30">After 30 days</option>
          <option value="90">After 90 days</option>
          <option value="365">After 365 days</option>
          <option value="0">No automatic expiry</option>
        </select>
      </label>
      {error && <p role="alert">{error}</p>}
      {scopes.length === 0 && (
        <p role="status">Select at least one permission to issue a key.</p>
      )}
      <div className="actions flex-wrap">
        <button
          className="primary"
          disabled={busy || !scopes.length}
          onClick={() => setAction("issue")}
        >
          {issue}
        </button>
        {grant.enabled && (
          <button
            className="danger"
            disabled={busy}
            onClick={() => setAction("revoke")}
          >
            Revoke key
          </button>
        )}
      </div>
      {action && (
        <McpDialog
          title={action === "issue" ? issue : "Revoke key"}
          close={() => setAction(null)}
        >
          <form className="stack" autoComplete="off" onSubmit={submit}>
            {action === "issue" ? (
              <>
                <p>
                  {grant.keyId
                    ? "Replacing this key stops the old key immediately. Update every connected client."
                    : "Anyone with this key can use the selected permissions while your vault is unlocked."}
                </p>
                <div className="notice flex-col">
                  <strong>{expiry}</strong>
                  {scopes.map(([, label]) => label).join(" · ")}
                </div>
              </>
            ) : (
              <p>
                Revoke the current key and block new MCP requests immediately?
                Changes already made will remain.
              </p>
            )}
            <label>
              Vault passphrase
              <input
                required
                data-focus
                type="password"
                name="passphrase"
                autoComplete="current-password"
                minLength={16}
                maxLength={256}
              />
            </label>
            <div className="actions flex-wrap">
              <button type="button" onClick={() => setAction(null)}>
                Cancel
              </button>
              <button className="primary" type="submit">
                {action === "issue" ? issue : "Revoke key"}
              </button>
            </div>
          </form>
        </McpDialog>
      )}
    </>
  );
}

export function McpAccess() {
  const { api } = useVault();
  const { stamp } = useLocale();
  const query = useQuery({ queryKey: ["mcp-access"], queryFn: api.mcpAccess });
  const grant = query.data;
  const [secret, setSecret] = useState("");
  return (
    <>
      <section className="stack">
        <h2>
          <KeyRound />
          MCP access
        </h2>
        <State
          pending={query.isPending}
          error={query.isError}
          retry={query.refetch}
        >
          {grant && (
            <>
              <div className="notice flex-col" role="status">
                <span>Local MCP is running.</span>
                <strong>
                  {grant.enabled
                    ? "Key active"
                    : grant.keyId
                      ? "Key expired"
                      : "No active key"}
                </strong>
                {grant.keyId && (
                  <>
                    <small>Key ID · {grant.keyId}</small>
                    <span>
                      Created {grant.createdUtc && stamp(grant.createdUtc)} ·{" "}
                      {grant.expiresUtc
                        ? (grant.enabled ? "Expires " : "Expired ") +
                          stamp(grant.expiresUtc)
                        : "No automatic expiry"}
                    </span>
                    <small>{grant.scopes.join(" · ")}</small>
                  </>
                )}
              </div>
              <GrantEditor
                key={grant.keyId}
                grant={grant}
                generated={setSecret}
              />
            </>
          )}
        </State>
      </section>
      <section className="stack">
        <h2>Connect an MCP client</h2>
        <p>
          Use Streamable HTTP and keep the vault unlocked on this computer. Only
          one key can be active at a time.
        </p>
        <div>
          <strong>Local endpoint</strong>
          <code>{location.origin}/api/mcp</code>
        </div>
        {grant && !query.isError && (
          <div>
            {grant.remoteEndpoint ? (
              <>
                <strong>Remote endpoint · Cloudflare Tunnel</strong>
                <code>{grant.remoteEndpoint}</code>
                <ContextHint>
                  Cloudflare forwards MCP requests to this computer. The web
                  interface stays local. Locking the vault blocks remote access.
                </ContextHint>
              </>
            ) : (
              <>
                <strong>Optional remote access</strong>
                <ContextHint>
                  To set up Cloudflare Tunnel, follow{" "}
                  docs/integrations/cloudflare-tunnel.md and run this command
                  from the project folder with your hostname.
                </ContextHint>
                <code>
                  ./daybyday tunnel configure --hostname &lt;hostname&gt;
                </code>
              </>
            )}
          </div>
        )}
        <div>
          <strong>Authorization header</strong>
          <code>Authorization: Bearer &lt;your key&gt;</code>
        </div>
        <ContextHint>
          Keep the key in the client’s private settings. Never put it in the
          URL.
        </ContextHint>
      </section>
      {secret && <NewMcpKey secret={secret} close={() => setSecret("")} />}
    </>
  );
}
