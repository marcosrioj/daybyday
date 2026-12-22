import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Copy, KeyRound, RotateCcw, Trash2 } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type { McpAccess } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { CopyRow } from "../../shared/ui/copy-row";
import { permissions } from "./permissions";
import { stillReviewing } from "./settings-route";
import { OAuthConnections, OAuthConsent } from "./mcp-oauth";

function NewKey({ value, close }: { value: string; close: () => void }) {
  const [feedback, setFeedback] = useState("");
  const [show, setShow] = useState(false);
  async function copy() {
    try {
      await navigator.clipboard.writeText(value);
      setFeedback("Copied to clipboard.");
    } catch {
      setShow(true);
      setFeedback("Clipboard unavailable. Select and copy the key manually.");
    }
  }
  return (
    <Dialog title="Save your MCP key" close={close}>
      <div className="stack">
        <p>
          This key is shown once. Store it privately in your client’s credential settings before
          closing this window.
        </p>
        {show && (
          <label>
            MCP key
            <input
              type="text"
              autoComplete="off"
              readOnly
              spellCheck={false}
              value={value}
              onFocus={(e) => e.currentTarget.select()}
            />
          </label>
        )}
        <div className="actions">
          <button className="primary" data-focus onClick={copy}>
            <Copy />
            Copy key
          </button>
          <button aria-pressed={show} onClick={() => setShow(!show)}>
            {show ? "Hide key" : "Show key"}
          </button>
          <button onClick={close}>Done</button>
        </div>
        <p role="status">{feedback}</p>
      </div>
    </Dialog>
  );
}

function Grant({ access, generated }: { access: McpAccess; generated: (key: string) => void }) {
  const { api, write, busy, error } = useWrite();
  const [selected, setSelected] = useState(
    access.enabled
      ? access.scopes.filter((scope) => permissions.has(scope))
      : ["planning:read", "activity:read"],
  );
  const { path, navigate } = useRoute();
  const issue = access.enabled ? "rotate" : "generate";
  const action =
    path.length === 2 && (path[1] === issue || (access.enabled && path[1] === "revoke"))
      ? path[1]
      : null;
  const close = () => navigate(["mcp"], true);
  const label = access.enabled ? "Rotate key" : "Generate key";
  function confirm() {
    if (busy || !action || !stillReviewing("mcp", action) || (action === issue && !selected.length))
      return;
    close();
    if (action === "revoke") {
      const keyId = access.keyId;
      if (keyId) void write(() => api.revokeMcpKey(keyId));
      return;
    }
    void write(
      async () => {
        const key = await api.issueMcpKey({ expectedKeyId: access.keyId, scopes: selected });
        if (typeof key !== "string" || !/^[0-9a-f]{64}$/.test(key))
          throw new Error("Invalid MCP key");
        return key;
      },
      generated,
      false,
    );
  }
  return (
    <>
      <fieldset disabled={busy} className="min-w-0">
        <legend>
          <strong>Permissions for the new key</strong>
        </legend>
        <ContextHint>
          Select read and write permissions separately. Changes take effect when you issue the new
          key.
        </ContextHint>
        <div className="permissions">
          {[...permissions].map(([scope, title]) => (
            <label key={scope} className="check">
              <input
                type="checkbox"
                checked={selected.includes(scope)}
                onChange={(e) =>
                  setSelected(
                    e.target.checked ? [...selected, scope] : selected.filter((s) => s !== scope),
                  )
                }
              />
              <span>
                {title}
                <small>{scope}</small>
              </span>
            </label>
          ))}
        </div>
      </fieldset>
      {!selected.length && <p role="status">Select at least one permission.</p>}
      {error && <p role="alert">{error}</p>}
      <div className="actions">
        <button
          className="primary"
          disabled={busy || !selected.length}
          onClick={() => navigate(["mcp", issue])}
        >
          {access.enabled ? <RotateCcw /> : <KeyRound />}
          {label}
        </button>
        {access.enabled && (
          <button className="danger" disabled={busy} onClick={() => navigate(["mcp", "revoke"])}>
            <Trash2 />
            Revoke key
          </button>
        )}
      </div>
      {action && !busy && (action === "revoke" || selected.length > 0) && (
        <Dialog key={action} title={action === issue ? label : "Revoke key"} close={close}>
          <div className="stack">
            {action === issue ? (
              <>
                <p>
                  {access.enabled
                    ? "The current key will stop working immediately. Replace it in every connected client."
                    : "Anyone with the new key can use the selected permissions on configured endpoints."}
                </p>
                <ul className="steps">
                  {selected.map((scope) => (
                    <li key={scope}>{permissions.get(scope)}</li>
                  ))}
                </ul>
              </>
            ) : (
              <p>
                All clients using this key will lose access immediately. Earlier changes will
                remain.
              </p>
            )}
            <div className="actions">
              <button data-focus onClick={close}>
                Cancel
              </button>
              <button className={action === issue ? "primary" : "danger"} onClick={confirm}>
                Confirm
              </button>
            </div>
          </div>
        </Dialog>
      )}
    </>
  );
}

// The address of the signed-in user: the MCP hostname and their ID. The ID names whose connection it is. It is not a
// secret, because a key or token must also belong to that user.
function Address({ access, member }: { access: McpAccess; member?: boolean }) {
  return access.remoteEndpoint ? (
    <CopyRow label="remote endpoint" value={access.remoteEndpoint} />
  ) : (
    <p>
      No tunnel configured.{" "}
      {member
        ? "Ask the owner to configure the MCP hostname on the host computer to allow remote access."
        : "Configure the MCP hostname on the host computer to allow remote access."}
    </p>
  );
}

export function McpSettings() {
  const { api } = useSession();
  const { path, navigate } = useRoute();
  const { session } = useSession();
  // The key belongs to the owner. A member sees their own address and their own assistant connections.
  const member = session.role === "member";
  const access = useQuery({ queryKey: ["mcp-access"], queryFn: api.mcpAccess });
  const current = access.data;
  const previousKey = useRef(current?.keyId);
  const [secret, setSecret] = useState<string | null>(null);
  const reviewing = path.length > 1;
  useLayoutEffect(() => {
    // A refreshed key needs a new review. One-time credentials cannot be reopened from history.
    if (reviewing && previousKey.current !== undefined && previousKey.current !== current?.keyId)
      navigate(["mcp"], true);
    previousKey.current = current?.keyId;
    if (reviewing && secret) setSecret(null);
  }, [current?.keyId, navigate, reviewing, secret]);
  useEffect(() => {
    const clear = () => setSecret(null);
    window.addEventListener("pagehide", clear);
    return () => window.removeEventListener("pagehide", clear);
  }, []);
  // An assistant that signs in with OAuth sends the owner here to approve it.
  if (path[1] === "connect" && path[2]) return <OAuthConsent id={path[2]} />;
  const staticKey = current?.staticKeyEnabled !== false;
  if (member)
    return (
      <>
        <State pending={access.isPending} error={access.isError} retry={access.refetch}>
          {current && (
            <section className="panel stack">
              <h2>Your MCP address</h2>
              <p>
                Give an assistant this address. It is yours alone, and an assistant that signs in
                with OAuth at it reaches only your data.
              </p>
              <Address access={current} member />
            </section>
          )}
        </State>
        {current?.oAuthEnabled !== false && <OAuthConnections />}
      </>
    );
  return (
    <>
      <State pending={access.isPending} error={access.isError} retry={access.refetch}>
        {current && (
          <>
            <section className="panel stack">
              <div className="between">
                <div>
                  <h2>MCP access</h2>
                  <p>
                    {staticKey
                      ? "Use Streamable HTTP and send the same key as a Bearer token for both MCP endpoints."
                      : "Use Streamable HTTP. Assistants sign in with OAuth, because the static key is switched off."}
                  </p>
                </div>
                <span className={current.enabled && staticKey ? "badge green" : "badge"}>
                  {!staticKey ? "Static key off" : current.enabled ? "Key active" : "No active key"}
                </span>
              </div>
              <div>
                <h3>Local endpoint</h3>
                <CopyRow label="local endpoint" value="https://localhost:7443/api/mcp" />
              </div>
              <div>
                <h3>Remote endpoint</h3>
                <Address access={current} />
              </div>
              <ContextHint>
                The tunnel accepts MCP requests and Gmail notifications. Gmail uses separate Google
                authentication. Browser access through the tunnel is configured separately. The
                hostname without the ID in the path still reaches your account, so existing
                connections keep working. Use the address with your ID in new ones.
              </ContextHint>
            </section>
            {staticKey && (
              <section className="panel stack">
                {current.keyId && (
                  <div>
                    <h3>Active key · {current.keyId}</h3>
                    <p>{current.scopes.join(" · ")}</p>
                  </div>
                )}
                {import.meta.env.DEV ? (
                  <ContextHint>Manage keys in the installed app.</ContextHint>
                ) : (
                  <Grant key={current.keyId} access={current} generated={setSecret} />
                )}
              </section>
            )}
            {current.oAuthEnabled !== false && <OAuthConnections />}
          </>
        )}
      </State>
      {secret && !reviewing && <NewKey value={secret} close={() => setSecret(null)} />}
    </>
  );
}
