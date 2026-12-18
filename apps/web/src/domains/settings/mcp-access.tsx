import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale } from "../../providers/preferences";
import { useVault } from "../../providers/vault";
import type { McpGrant } from "../../shared/types/contracts";
import { ContextHint, State } from "../../shared/ui/controls";
import { NewMcpKey } from "../security/mcp-dialogs";
import { CopyRow } from "./copy-row";
import { GrantEditor } from "./grant-editor";

function GrantStatus({ grant }: { grant: McpGrant }) {
  const { stamp } = useLocale();

  return (
    <div role="status">
      <div className="between panel-heading">
        <div>
          <h2>Client key</h2>
          <p>Local MCP is running.</p>
        </div>
        {grant.enabled ? (
          <span className="badge green">Key active</span>
        ) : grant.keyId ? (
          <span className="badge amber">Key expired</span>
        ) : (
          <span className="badge">No active key</span>
        )}
      </div>
      {grant.keyId && (
        <div className="mt-4">
          <p>
            Created {grant.createdUtc && stamp(grant.createdUtc)} ·{" "}
            {grant.expiresUtc
              ? (grant.enabled ? "Expires " : "Expired ") + stamp(grant.expiresUtc)
              : "No automatic expiry"}
          </p>
          <p className="muted">Key ID · {grant.keyId}</p>
          <p className="muted">{grant.scopes.join(" · ")}</p>
        </div>
      )}
    </div>
  );
}

function ClientSetup({ grant }: { grant?: McpGrant }) {
  return (
    <section className="panel">
      <div>
        <h2>Connect an MCP client</h2>
        <p>
          Use Streamable HTTP and keep the vault unlocked on this computer. Only one key can be
          active at a time.
        </p>
      </div>
      <div>
        <h3>Local endpoint</h3>
        <CopyRow label="local endpoint" value={`${location.origin}/api/mcp`} />
      </div>
      {grant && (
        <div>
          {grant.remoteEndpoint ? (
            <>
              <h3>Remote endpoint · Cloudflare Tunnel</h3>
              <CopyRow label="remote endpoint" value={grant.remoteEndpoint} />
              <ContextHint>
                Cloudflare forwards MCP requests to this computer. The web interface stays local.
                Locking the vault blocks remote access.
              </ContextHint>
            </>
          ) : (
            <>
              <h3>Optional remote access</h3>
              <ContextHint>
                To set up Cloudflare Tunnel, follow docs/integrations/cloudflare-tunnel.md and run
                this command from the project folder with your hostname.
              </ContextHint>
              <div className="copy-row mt-2">
                <code>./daybyday tunnel configure --hostname &lt;hostname&gt;</code>
              </div>
            </>
          )}
        </div>
      )}
      <div>
        <h3>Authorization header</h3>
        <div className="copy-row mt-2">
          <code>Authorization: Bearer &lt;your key&gt;</code>
        </div>
        <ContextHint>
          Keep the key in the client’s private settings. Never put it in the URL.
        </ContextHint>
      </div>
    </section>
  );
}

export function McpAccess() {
  const { api } = useVault();
  const query = useQuery({ queryKey: ["mcp-access"], queryFn: api.mcpAccess });
  const grant = query.data;
  const [secret, setSecret] = useState("");

  return (
    <>
      <section className="panel">
        <State pending={query.isPending} error={query.isError} retry={query.refetch}>
          {grant && (
            <>
              <GrantStatus grant={grant} />
              <GrantEditor key={grant.keyId} grant={grant} generated={setSecret} />
            </>
          )}
        </State>
      </section>
      <ClientSetup grant={query.isError ? undefined : grant} />
      {secret && <NewMcpKey secret={secret} close={() => setSecret("")} />}
    </>
  );
}
