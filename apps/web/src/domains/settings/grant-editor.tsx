import { useState, type FormEvent } from "react";
import { KeyRound } from "lucide-react";
import { useWrite } from "../../providers/vault";
import type { McpGrant } from "../../shared/types/contracts";
import { ContextHint } from "../../shared/ui/controls";
import { McpDialog } from "../security/mcp-dialogs";

const permissions = [
  ["today:read", "Today’s counts", "Read the daily summary without item details."],
  ["planning:read", "Read planning", "View tasks, events, notes and their history."],
  ["planning:write", "Edit planning", "Create or update tasks, events and notes."],
  ["automation:read", "Read automation", "View routines, schedule previews and runs."],
  ["automation:write", "Edit automation", "Create or update routines and request runs."],
] as const;

export function GrantEditor({
  grant,
  generated,
}: {
  grant: McpGrant;
  generated: (key: string) => void;
}) {
  const { api, write, busy, error } = useWrite();
  const [selected, setSelected] = useState<string[]>(grant.keyId ? grant.scopes : ["today:read"]);
  const [days, setDays] = useState(1);
  const [action, setAction] = useState<"issue" | "revoke" | null>(null);
  const issue = grant.keyId ? "Replace key" : "Generate key";
  const scopes = permissions.filter(([scope]) => selected.includes(scope));
  const expiry = days === 0 ? "No automatic expiry" : days === 1 ? "24 hours" : days + " days";

  function toggleScope(scope: string, checked: boolean) {
    setSelected((current) =>
      checked ? [...current, scope] : current.filter((value) => value !== scope),
    );
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const enabled = action === "issue";
    const passphrase = String(new FormData(event.currentTarget).get("passphrase"));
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
          Choose read and write access separately. Only you can approve proposals in the local app.
        </ContextHint>
        <div className="mcp-permissions">
          {permissions.map(([scope, label, detail]) => (
            <label className="check" key={scope}>
              <input
                type="checkbox"
                value={scope}
                checked={selected.includes(scope)}
                onChange={(event) => toggleScope(scope, event.target.checked)}
              />
              <span>
                {label}
                <small>{detail}</small>
              </span>
            </label>
          ))}
        </div>
      </fieldset>
      {error && <p role="alert">{error}</p>}
      {scopes.length === 0 && <p role="status">Select at least one permission to issue a key.</p>}
      <div className="actions mcp-actions">
        <label>
          Key expiry
          <select disabled={busy} value={days} onChange={(e) => setDays(Number(e.target.value))}>
            <option value="1">After 24 hours</option>
            <option value="30">After 30 days</option>
            <option value="90">After 90 days</option>
            <option value="365">After 365 days</option>
            <option value="0">No automatic expiry</option>
          </select>
        </label>
        <button
          className="primary"
          disabled={busy || !scopes.length}
          onClick={() => setAction("issue")}
        >
          <KeyRound aria-hidden="true" />
          {issue}
        </button>
        {grant.enabled && (
          <button className="danger" disabled={busy} onClick={() => setAction("revoke")}>
            Revoke key
          </button>
        )}
      </div>
      {action && (
        <McpDialog title={action === "issue" ? issue : "Revoke key"} close={() => setAction(null)}>
          <form className="stack" autoComplete="off" onSubmit={submit}>
            {action === "issue" ? (
              <>
                <p>
                  {grant.keyId
                    ? "Replacing this key stops the old key immediately. Update every connected client."
                    : "Anyone with this key can use the selected permissions while your vault is unlocked."}
                </p>
                <div className="notice">
                  <strong className="block">{expiry}</strong>
                  {scopes.map(([, label]) => label).join(" · ")}
                </div>
              </>
            ) : (
              <p>
                Revoke the current key and block new MCP requests immediately? Changes already made
                will remain.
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
            <div className="actions">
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
