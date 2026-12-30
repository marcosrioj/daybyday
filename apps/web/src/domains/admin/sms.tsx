import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  ArrowDown,
  CircleCheck,
  CircleDashed,
  ClipboardCheck,
  MessageSquareText,
  OctagonX,
  Play,
  RefreshCw,
  SlidersHorizontal,
  TriangleAlert,
} from "lucide-react";
import { smsProvider } from "../../platform/providers";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import type { SmsAdmin } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { CopyRow } from "../../shared/ui/copy-row";
import { SectionTitle } from "../../shared/ui/section-title";
import { reasonText } from "../messages/message-text";
import { SmsCosts } from "./sms-costs";
import { SmsLines } from "./sms-lines";
import { useVariables, VariableList } from "./variables";

const stopVariable = "ENV_SMS_STOP";
const modes = new Map([
  ["disabled", ["Off", "badge"]],
  ["simulation", ["Simulation", "badge blue"]],
  ["live", ["Live", "badge green"]],
]);

// The address fragment belongs to the router. Move focus with the viewport within this page.
function SmsShortcuts() {
  return (
    <nav className="sms-shortcuts" aria-label="SMS sections">
      {["Readiness", "Numbers", "Costs", "Settings"].map((name) => {
        const id = "sms-" + name.toLowerCase();
        return (
          <button
            key={id}
            className="quiet"
            aria-controls={id}
            onClick={() => {
              const section = document.getElementById(id);
              section?.focus({ preventScroll: true });
              section?.scrollIntoView({ block: "start" });
            }}
          >
            {name}
            <ArrowDown aria-hidden />
          </button>
        );
      })}
    </nav>
  );
}

// The state of the whole installation and the switch that stops every message at once.
function Installation({ admin }: { admin: SmsAdmin }) {
  const { api, write, busy, error } = useWrite();
  const { stamp } = useLocale();
  const [releasing, setReleasing] = useState(false);
  const [mode, badge] = modes.get(admin.mode) ?? [admin.mode, "badge"];
  const { backlog } = admin;
  return (
    <section className="panel stack" aria-label="Text messages">
      <SectionTitle icon={MessageSquareText} title="Text messages">
        <span className={badge}>{mode}</span>
      </SectionTitle>
      {admin.stopped && (
        <p role="alert" className="notice">
          <OctagonX aria-hidden />
          Every message is stopped. Incoming texts and opt-outs still reach DayByDay.
        </p>
      )}
      {admin.held && (
        <div role="alert" className="problem-card amber">
          <OctagonX aria-hidden />
          <div>
            <strong>This installation sends nothing until you confirm it</strong>
            <p>
              This copy has cancelled pending messages. Each person must reconnect their phone.
              Confirm only after the previous installation stops sending to avoid duplicate
              messages.
            </p>
            <button disabled={busy} onClick={() => setReleasing(true)}>
              Let this installation send
            </button>
          </div>
        </div>
      )}
      <dl className="data sms-backlog">
        <div>
          <dt>Waiting to be sent</dt>
          <dd>{Number(backlog.queued)}</dd>
        </div>
        <div>
          <dt>Arrived, not read yet</dt>
          <dd>{Number(backlog.received)}</dd>
        </div>
        <div>
          <dt>Uncertain in the last week</dt>
          <dd>{Number(backlog.uncertain)}</dd>
        </div>
        <div>
          <dt>Oldest that is due</dt>
          <dd>{backlog.oldestUtc ? stamp(backlog.oldestUtc) : "None"}</dd>
        </div>
      </dl>
      <div className="actions sms-controls">
        <button disabled={busy} onClick={() => void write(() => api.maintainSms())}>
          <RefreshCw aria-hidden />
          Check with the provider
        </button>
        <button
          className={admin.stopped ? "primary" : "danger"}
          disabled={busy}
          onClick={() =>
            void write(() => api.saveVariable(stopVariable, admin.stopped ? "0" : "1"))
          }
        >
          {admin.stopped ? <Play aria-hidden /> : <OctagonX aria-hidden />}
          {admin.stopped ? "Resume messages" : "Stop every message"}
        </button>
      </div>
      {error && <p role="alert">{error}</p>}
      <SmsShortcuts />
      {releasing && (
        <Dialog title="Let this installation send" close={() => setReleasing(false)}>
          <div className="stack">
            <p>
              Make sure no other installation uses these numbers. DayByDay checks for missed
              opt-outs before sending anything new. Old messages stay cancelled.
            </p>
            <div className="actions">
              <button data-focus onClick={() => setReleasing(false)}>
                Cancel
              </button>
              <button
                className="primary"
                disabled={busy}
                onClick={() => {
                  setReleasing(false);
                  void write(() => api.releaseSms());
                }}
              >
                Let it send
              </button>
            </div>
          </div>
        </Dialog>
      )}
    </section>
  );
}

function Readiness({ admin }: { admin: SmsAdmin }) {
  const { checks, endpoints } = admin;
  const missing = checks.filter((check) => !check.ready).length;
  return (
    <section
      className="panel stack"
      id="sms-readiness"
      tabIndex={-1}
      aria-label="Readiness for live messages"
    >
      <SectionTitle icon={ClipboardCheck} title="Readiness for live messages" tone="cyan">
        <span className={missing ? "badge amber" : "badge green"}>
          {missing ? `${missing} of ${checks.length} missing` : "All checks passed"}
        </span>
      </SectionTitle>
      <p>
        {missing
          ? "Live messaging requires all checks to pass. Simulation can run without them."
          : "Choose which messages to allow under Settings."}
      </p>
      <ul className="sms-checks">
        {checks.map((check) => (
          <li key={check.code} className="sms-check" data-ready={check.ready}>
            <span className={check.ready ? "badge green" : "badge amber"}>
              {check.ready ? <CircleCheck aria-hidden /> : <CircleDashed aria-hidden />}
              {check.ready ? "Ready" : "Missing"}
            </span>
            {check.summary}
          </li>
        ))}
      </ul>
      <h4>Addresses for {smsProvider}</h4>
      {endpoints.inboundUrl ? (
        <>
          <div>
            <p>Under Integration, use this webhook for incoming messages.</p>
            <CopyRow label="address for incoming messages" value={endpoints.inboundUrl} />
          </div>
          {endpoints.statusUrl && (
            <p>
              DayByDay includes the delivery report address automatically with each message.{" "}
              <code>{endpoints.statusUrl}</code>
            </p>
          )}
        </>
      ) : (
        <p>Set up the tunnel for assistants to give this installation a public address.</p>
      )}
      <ContextHint>
        Set the account ID, API key and signing secret on the host with{" "}
        <code>./daybyday twilio configure</code> and restart DayByDay.
      </ContextHint>
    </section>
  );
}

function Failures({ admin }: { admin: SmsAdmin }) {
  const { stamp } = useLocale();
  if (!admin.errors.length) return null;
  return (
    <section className="panel stack" aria-label="Delivery problems">
      <SectionTitle icon={TriangleAlert} title="Delivery problems of the last week" tone="amber" />
      <ul className="failure-list sms-failures">
        {admin.errors.map((error) => (
          <li key={error.reason + (error.code ?? "")}>
            <div>
              <strong>{reasonText(error.reason)}</strong>
              <small>
                {error.code != null && `Code ${error.code} · `}Last {stamp(error.lastUtc)}
              </small>
            </div>
            <span className="badge">{Number(error.count)}</span>
          </li>
        ))}
      </ul>
    </section>
  );
}

function SmsVariables() {
  const { query, items } = useVariables();
  return (
    <section
      className="panel stack"
      id="sms-settings"
      tabIndex={-1}
      aria-label="Settings for text messages"
    >
      <SectionTitle icon={SlidersHorizontal} title="Settings" tone="violet" />
      <p>
        Changing modes cancels pending texts. In live mode, enable each kind of message separately.
        Verification codes and replies to STOP and HELP can still go out.
      </p>
      <State
        pending={query.isPending}
        error={query.isError}
        retry={query.refetch}
        keep={!!query.data}
      >
        <VariableList items={items.filter((item) => item.group === "Text messages")} />
      </State>
    </section>
  );
}

// Everything an admin needs to run text messages, without a single conversation.
export function SmsAdminPage() {
  const { api } = useSession();
  const query = useQuery({
    queryKey: ["admin", "sms"],
    queryFn: api.adminSms,
    refetchInterval: 30_000,
  });
  return (
    <State
      pending={query.isPending}
      error={query.isError}
      retry={query.refetch}
      keep={!!query.data}
    >
      {query.data && (
        <>
          <Installation admin={query.data} />
          <Failures admin={query.data} />
          <Readiness admin={query.data} />
          <SmsLines admin={query.data} />
          <SmsCosts admin={query.data} />
          <SmsVariables />
        </>
      )}
    </State>
  );
}
