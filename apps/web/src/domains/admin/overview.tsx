import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../providers/session";
import { ContextHint, State } from "../../shared/ui/controls";

const on = (value: boolean) => (value ? "On" : "Off");

// What the installation is doing now, and the settings of the host that Admin shows but cannot change.
export function Overview({ open }: { open: (tab: string) => void }) {
  const { api } = useSession();
  const overview = useQuery({ queryKey: ["admin", "overview"], queryFn: api.adminOverview });
  const data = overview.data;
  return (
    <section className="panel stack" aria-label="Overview">
      <div>
        <h2>Overview</h2>
        <p>The state of this installation. Only you can see this page.</p>
      </div>
      <State pending={overview.isPending} error={overview.isError} retry={overview.refetch}>
        {data && (
          <>
            <dl className="data">
              <div>
                <dt>Members</dt>
                <dd>
                  {data.members}
                  {Number(data.disabledMembers) > 0 && ` (${data.disabledMembers} disabled)`}
                </dd>
              </div>
              <div>
                <dt>Sign-up</dt>
                <dd>{on(data.signupOpen)}</dd>
              </div>
              <div>
                <dt>Assistant connections</dt>
                <dd>{data.assistantConnections}</dd>
              </div>
              <div>
                <dt>OAuth sign-in for assistants</dt>
                <dd>{on(data.oAuthEnabled)}</dd>
              </div>
              <div>
                <dt>Static MCP key</dt>
                <dd>{on(data.staticKeyEnabled)}</dd>
              </div>
              <div>
                <dt>Google sync</dt>
                <dd>{on(data.syncEnabled)}</dd>
              </div>
              <div>
                <dt>Saved variables</dt>
                <dd>{data.savedVariables}</dd>
              </div>
              <div>
                <dt>File storage</dt>
                <dd>
                  {data.storage.provider === "none"
                    ? "Not configured"
                    : data.storage.reachable
                      ? `Ready (${data.storage.location})`
                      : "Not answering"}
                </dd>
              </div>
            </dl>
            <div className="actions">
              <button onClick={() => open("variables")}>Variables</button>
              <button onClick={() => open("people")}>People</button>
              <button onClick={() => open("storage")}>Storage</button>
            </div>
            <h3>Host settings</h3>
            <dl className="data" aria-label="Host settings">
              <div>
                <dt>Browser address</dt>
                <dd>{data.deployment.webOrigin}</dd>
              </div>
              <div>
                <dt>Assistant address</dt>
                <dd>{data.deployment.mcpOrigin}</dd>
              </div>
              <div>
                <dt>Private assistant port</dt>
                <dd>{data.deployment.mcpPort}</dd>
              </div>
              <div>
                <dt>ChatGPT sign-in callback</dt>
                <dd>
                  {data.deployment.openAiCallbackOpen ? "Open to the host" : "This computer only"}
                </dd>
              </div>
            </dl>
            <ContextHint>
              The addresses, the port and the storage keys belong to the host, so they need a
              restart or a new tunnel. Change them with the daybyday command on the host computer.
            </ContextHint>
          </>
        )}
      </State>
    </section>
  );
}
