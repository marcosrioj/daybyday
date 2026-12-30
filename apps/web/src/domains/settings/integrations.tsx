import {
  CalendarDays,
  Check,
  Link2,
  ListChecks,
  Mail,
  MailCheck,
  Minus,
  Plug,
  Unplug,
  type LucideIcon,
} from "lucide-react";
import { consentUrl, type ConsentOutcome } from "../../platform/providers";
import { useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type { Integration } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { ProviderImport } from "./provider-import";
import { ProviderSync } from "./provider-sync";
import { stillReviewing } from "./settings-route";
import { useIntegrations } from "./use-integrations";
import { SmsCard } from "../sms/sms-card";

// What a connection can do. The server lists the ones each provider offers and the ones the user allowed.
const capabilities = new Map<string, { title: string; detail: string; icon: LucideIcon }>([
  [
    "tasks",
    {
      title: "Tasks",
      detail: "Copy your task lists, tasks, due dates and completion both ways.",
      icon: ListChecks,
    },
  ],
  [
    "calendar",
    {
      title: "Calendar",
      detail: "Copy the events of your main calendar both ways.",
      icon: CalendarDays,
    },
  ],
  [
    "mail",
    {
      title: "Mail",
      detail:
        "Read and send email. Saving it here and letting OpenAI read it are choices of their own.",
      icon: Mail,
    },
  ],
  [
    "mail_manage",
    {
      title: "Mail organization",
      detail: "Use drafts, labels, stars, archive and Trash. Nothing is deleted permanently.",
      icon: MailCheck,
    },
  ],
]);

function status({ configured, connected, needsReconnect }: Integration): [string, string] {
  if (needsReconnect) return ["Sign in again", "badge amber"];
  if (connected) return ["Connected", "badge green"];
  return configured ? ["Not connected", "badge"] : ["Not available", "badge"];
}

const granted = (item: Integration, id: string) =>
  item.capabilities.some((capability) => capability.id === id && capability.granted);

function ProviderCard({
  item,
  busy,
  connect,
}: {
  item: Integration;
  busy: boolean;
  connect: () => void;
}) {
  const { navigate } = useRoute();
  const [text, badge] = status(item);
  const missing = item.connected && item.capabilities.some((capability) => !capability.granted);
  return (
    <section className="panel stack" aria-label={item.name}>
      <div className="between">
        <div>
          <h2>{item.name}</h2>
          <p>
            {item.needsReconnect
              ? `${item.name} no longer accepts the saved access. Sign in again to resume.`
              : item.connected
                ? item.email
                : item.configured
                  ? `Connect your own ${item.name} account.`
                  : `${item.name} is not set up on this host.`}
          </p>
        </div>
        <span className={badge}>{text}</span>
      </div>
      <ul className="capabilities">
        {item.capabilities.map(({ id, granted }) => {
          const {
            title,
            detail,
            icon: Icon,
          } = capabilities.get(id) ?? {
            title: id,
            detail: "",
            icon: Plug,
          };
          return (
            <li key={id}>
              <Icon aria-hidden />
              <div>
                <h3>{title}</h3>
                <p>{detail}</p>
              </div>
              {item.connected && (
                <span className={granted ? "badge green" : "badge"}>
                  {granted ? <Check aria-hidden /> : <Minus aria-hidden />}
                  {granted ? "Allowed" : "Not allowed"}
                </span>
              )}
            </li>
          );
        })}
      </ul>
      {import.meta.env.DEV ? (
        <ContextHint>
          The demo uses sample data. Connect an account on the installed app.
        </ContextHint>
      ) : (
        <div className="actions">
          {(!item.connected || item.needsReconnect || missing) && (
            <button className="primary" disabled={busy || !item.configured} onClick={connect}>
              <Link2 />
              {item.needsReconnect
                ? "Sign in again"
                : missing
                  ? "Allow the rest"
                  : `Connect ${item.name}`}
            </button>
          )}
          {item.connected && (
            <button
              className="danger"
              disabled={busy}
              onClick={() => navigate(["integrations", "disconnect", item.provider])}
            >
              <Unplug />
              Disconnect
            </button>
          )}
        </div>
      )}
    </section>
  );
}

const outcomes = {
  connected: "Account connected.",
  failed: "The account could not be connected. Check the account you chose and its permissions.",
  "in-use": "That account is already connected to another user of this installation.",
} as const;

// Everything a user can connect. Tasks, events and questions live in DayByDay's own database. A connection moves data
// between it and the provider.
export function IntegrationSettings({
  outcome,
  dismiss,
}: {
  outcome: ConsentOutcome | null;
  dismiss: () => void;
}) {
  const { path, navigate } = useRoute();
  const { api, write, busy, error } = useWrite();
  const query = useIntegrations();
  const items = query.data ?? [];
  const leaving =
    !import.meta.env.DEV && path[1] === "disconnect" && path.length === 3
      ? items.find((item) => item.connected && item.provider === path[2])
      : undefined;
  const close = () => navigate(["integrations"], true);
  function connect(provider: string) {
    if (busy || import.meta.env.DEV) return;
    dismiss();
    void write(
      async () => consentUrl(provider, await api.connectIntegration(provider)),
      (url) => location.assign(url),
      false,
    );
  }
  function disconnect({ provider }: Integration) {
    if (busy || !stillReviewing("integrations", "disconnect", provider)) return;
    close();
    dismiss();
    void write(() => api.disconnectIntegration(provider));
  }
  return (
    <>
      {outcome?.kind === "integration" &&
        (outcome.result === "connected" ? (
          <p className="notice" role="status">
            {outcomes.connected}
          </p>
        ) : (
          <p role="alert">{outcomes[outcome.result]}</p>
        ))}
      <section className="panel">
        <h2>Integrations</h2>
        <p>
          DayByDay keeps your tasks, events and questions in its own database and works without any
          connection. Connect an account to copy tasks and events both ways and to read and write
          its email under Messages. Only you use the accounts you connect.
        </p>
      </section>
      {error && <p role="alert">{error}</p>}
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        {items.map((item) => (
          <ProviderCard
            key={item.provider}
            item={item}
            busy={busy}
            connect={() => connect(item.provider)}
          />
        ))}
        {items.some((item) => item.connected && granted(item, "mail")) && (
          <RouteLink page="settings" path={["messages"]} className="record-link">
            <Mail aria-hidden /> Manage email in Messages
          </RouteLink>
        )}
        <SmsCard />
      </State>
      {!import.meta.env.DEV &&
        items
          .filter((item) => item.connected && (granted(item, "tasks") || granted(item, "calendar")))
          .map((item) => (
            <div className="stack" key={item.provider}>
              <ProviderImport name={item.name} />
              <ProviderSync name={item.name} />
            </div>
          ))}
      {leaving && (
        <Dialog title={`Disconnect ${leaving.name}`} close={close}>
          <p>
            DayByDay and your assistants lose access to your {leaving.name} account. Everything
            already in DayByDay stays, your {leaving.name} records remain unchanged, and you stay
            signed in.
          </p>
          <div className="actions mt-5">
            <button data-focus onClick={close}>
              Cancel
            </button>
            <button className="danger" disabled={busy} onClick={() => disconnect(leaving)}>
              Confirm disconnection
            </button>
          </div>
        </Dialog>
      )}
    </>
  );
}
