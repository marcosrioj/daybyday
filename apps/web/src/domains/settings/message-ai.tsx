import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../providers/session";
import { canLeaveDraft, useRoute } from "../../shared/lib/route";
import type { MessageAi, MessageAiScope } from "../../shared/types/contracts";
import { State } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import { RouteLink } from "../../shared/ui/route-link";
import { channelName, useAccountName } from "../messages/accounts";
import { MessageAiForm } from "./message-ai-form";

const keyOf = (scope: MessageAiScope) => scope.accountId ?? (scope.channel || "personal");

function useScopeName() {
  const accountName = useAccountName();
  return ({ channel, accountId, provider, account }: MessageAiScope) =>
    accountId
      ? accountName({
          id: accountId,
          channel,
          provider: provider ?? "",
          label: account ?? "",
          sender: "",
        })
      : channel
        ? channelName(channel) + " defaults"
        : "Personal defaults";
}

const uses = new Map([
  ["replies", "Replies understood"],
  ["sorting", "Messages sorted"],
]);

function Limits({ limits }: { limits: MessageAi["limits"] }) {
  return (
    <section className="panel stack" aria-label="Used today">
      <div>
        <h2>Used today</h2>
        <p>
          These limits hold for all your accounts together, and another account or channel gives you
          no more. A single sender also has a limit of their own. The day ends at midnight UTC. What
          arrives after a limit is saved and not read by OpenAI.
        </p>
      </div>
      <dl className="data">
        {limits.map(({ channel, operation, used, limit }) => (
          <div key={channel + operation}>
            <dt>
              {uses.get(operation) ?? "Other uses"}
              {channel && ` · ${channelName(channel)} only`}
            </dt>
            <dd>
              {Number(used)} of {Number(limit)}{" "}
              {Number(used) >= Number(limit) && <span className="badge amber">Limit reached</span>}
            </dd>
          </div>
        ))}
      </dl>
      <RouteLink page="settings" path={["messages", "activity"]} className="record-link">
        See what came of your messages
      </RouteLink>
    </section>
  );
}

// What OpenAI may do with messages. A choice for everything comes first, then one for a channel, then one for an account,
// and the closest one counts. Each account needs a permission of its own, so a new one never gets one by itself.
export function MessageAiSettings() {
  const { path, navigate } = useRoute();
  const { api } = useSession();
  const scopeName = useScopeName();
  const query = useQuery({
    queryKey: ["messages", "ai"],
    queryFn: ({ signal }) => api.messageAi(signal),
  });
  const settings = query.data;
  const active = path[2] ?? "personal";
  const scope = settings?.scopes.find((row) => keyOf(row) === active);
  // The accounts that take a choice from here, as long as they have none of their own.
  const below =
    scope && !scope.accountId
      ? (settings?.scopes ?? []).filter(
          (row) => row.accountId && (!scope.channel || row.channel === scope.channel),
        )
      : [];
  return (
    <State pending={query.isPending} error={query.isError} retry={query.refetch} keep={!!settings}>
      {settings && (
        <>
          <section className="panel stack" aria-label="AI for Messages">
            <div>
              <h2>AI for Messages</h2>
              <p>
                OpenAI can understand replies and find tasks and events in your messages. The choice
                closest to an account counts: its own, then the one of its channel, then your
                personal one. OpenAI reads nothing of an account until you allow it there.
              </p>
            </div>
            <Field
              label="Settings of"
              description="Choose where the choices below hold: everywhere, for one channel or for one account."
            >
              <select
                value={scope ? active : ""}
                onChange={(event) => {
                  if (canLeaveDraft()) navigate(["messages", "ai", event.target.value]);
                }}
              >
                {!scope && <option value="">Choose one</option>}
                {settings.scopes.map((row) => (
                  <option key={keyOf(row)} value={keyOf(row)}>
                    {scopeName(row)}
                  </option>
                ))}
              </select>
            </Field>
            {scope ? (
              !scope.accountId && (
                <p>
                  {below.length
                    ? `A change here also counts for ${below.map((row) => row.account).join(", ")}, except where that account has a choice of its own.`
                    : "No account uses these choices yet."}
                </p>
              )
            ) : (
              <p role="alert">This account is not here any more. Choose another one.</p>
            )}
          </section>
          {scope && (
            <MessageAiForm
              key={active + ":" + scope.version}
              scope={scope}
              settings={settings}
              name={scopeName(scope)}
            />
          )}
          <Limits limits={settings.limits} />
        </>
      )}
    </State>
  );
}
