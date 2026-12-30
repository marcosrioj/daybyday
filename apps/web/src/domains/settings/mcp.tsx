import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../providers/session";
import { localOrigin } from "../../shared/constants/app";
import { useRoute } from "../../shared/lib/route";
import { ContextHint, State } from "../../shared/ui/controls";
import { CopyRow } from "../../shared/ui/copy-row";
import { EncryptionNote } from "./encryption-notice";
import { AssistantRules } from "./mcp-memory";
import { OAuthConnections, OAuthConsent } from "./mcp-oauth";

// Every user has one MCP address, made of the MCP hostname and their ID. The ID says whose data the address reaches. It
// is not a secret, because an assistant also needs a token that this user approved.
export function McpSettings() {
  const { api } = useSession();
  const { path } = useRoute();
  const access = useQuery({ queryKey: ["mcp-access"], queryFn: api.mcpAccess });
  const current = access.data;
  // An assistant that signs in sends its user here to approve it.
  if (path[1] === "connect" && path[2]) return <OAuthConsent id={path[2]} />;
  return (
    <>
      <State pending={access.isPending} error={access.isError} retry={access.refetch}>
        {current && (
          <section className="panel stack" aria-label="Your MCP address">
            <div className="between">
              <div>
                <h2>Your MCP address</h2>
                <p>
                  Add this address to an assistant such as ChatGPT or Claude. The assistant asks you
                  to sign in and to choose what it may do, and it reaches only your data.
                </p>
              </div>
              <span className={current.oAuthEnabled ? "badge green" : "badge"}>
                {current.oAuthEnabled ? "On" : "Off"}
              </span>
            </div>
            <CopyRow label="MCP address" value={current.address} />
            {!current.oAuthEnabled && (
              <p role="status">An admin turned assistant access off for this installation.</p>
            )}
            {current.address.startsWith(localOrigin + "/") && (
              <p role="status">
                Only programs on the computer that runs DayByDay can reach this address. It becomes
                public when whoever runs the host sets up an MCP hostname.
              </p>
            )}
            <ContextHint>
              An assistant can work with records in DayByDay and your saved messages. Email access
              also reaches the connected mailbox. Choose reading, writing drafts and sending
              separately for email and SMS.
            </ContextHint>
            <EncryptionNote>
              DayByDay opens your questions and answers for the assistants you approve.
            </EncryptionNote>
          </section>
        )}
      </State>
      {current?.oAuthEnabled && (
        <>
          <OAuthConnections />
          <AssistantRules />
        </>
      )}
    </>
  );
}
