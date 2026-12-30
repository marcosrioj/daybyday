import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { CircleCheck, CircleDashed, OctagonX, Play, RefreshCw } from "lucide-react";
import { smsProvider } from "../../platform/providers";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import type { SmsAdmin } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { CopyRow } from "../../shared/ui/copy-row";
import { reasonText } from "../messages/message-text";
import { SmsCosts } from "./sms-costs";
import { SmsLines } from "./sms-lines";
import { useVariables, VariableRow } from "./variables";

const stopVariable = "ENV_SMS_STOP";
const modes = new Map([
  ["disabled", ["Off", "badge"]],
  ["simulation", ["Simulation", "badge blue"]],
  ["live", ["Live", "badge green"]],
]);

// The state of the whole installation and the switch that stops every message at once.
function Installation({ admin }: { admin: SmsAdmin }) {
  const { api, write, busy, error } = useWrite();
  const { stamp } = useLocale();
  const [releasing, setReleasing] = useState(false);
  const [mode, badge] = modes.get(admin.mode) ?? [admin.mode, "badge"];
  const { backlog } = admin;
  return (
    <section className="panel stack" aria-label="Text messages">
      <div className="between">
        <div>
          <h2>Text messages</h2>
          <p>
            Reminders on people’s own phones, and messages to others about a task or an event. This
            page shows counts and settings. It never shows a text, a person who is texted or a
            password.
          </p>
        </div>
        <span className={badge}>{mode}</span>
      </div>
      {admin.stopped && (
        <p role="alert">Every message is stopped. What arrives is still read, also a STOP.</p>
      )}
      {admin.held && (
        <div role="alert" className="problem-card amber">
          <OctagonX aria-hidden />
          <div>
            <strong>This installation sends nothing until you confirm it</strong>
            <p>
              Its data came from another installation or from a copy. What waited to be sent was
              cancelled, and each phone has to be connected again. Confirm only when the earlier
              installation no longer sends, or people get messages twice.
            </p>
            <button disabled={busy} onClick={() => setReleasing(true)}>
              Let this installation send
            </button>
          </div>
        </div>
      )}
      <div className="actions">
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
        <button disabled={busy} onClick={() => void write(() => api.maintainSms())}>
          <RefreshCw aria-hidden />
          Check with the provider
        </button>
      </div>
      <dl className="data">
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
      {error && <p role="alert">{error}</p>}
      {releasing && (
        <Dialog title="Let this installation send" close={() => setReleasing(false)}>
          <div className="stack">
            <p>
              DayByDay first reads what arrived at the provider meanwhile, so that no STOP is lost.
              Nothing old is sent. Make sure that no other installation uses the same numbers.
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
    <section className="panel stack" aria-label="Readiness for live messages">
      <div>
        <h2>Readiness for live messages</h2>
        <p>
          {missing
            ? `${missing} of ${checks.length} are still missing. Simulation needs none of them.`
            : "Everything is in place. Turn on each kind of message under Settings below."}
        </p>
      </div>
      <ul className="failure-list">
        {checks.map((check) => (
          <li key={check.code}>
            <div>
              <span className="sms-check" data-ready={check.ready}>
                {check.ready ? <CircleCheck aria-hidden /> : <CircleDashed aria-hidden />}
                {check.summary}
              </span>
            </div>
            <span className={check.ready ? "badge green" : "badge amber"}>
              {check.ready ? "Ready" : "Missing"}
            </span>
          </li>
        ))}
      </ul>
      <h3>Addresses for {smsProvider}</h3>
      {endpoints.inboundUrl ? (
        <>
          <p>
            Enter this address in the messaging service, under Integration, as the webhook for
            incoming messages:
          </p>
          <CopyRow label="address for incoming messages" value={endpoints.inboundUrl} />
          {endpoints.statusUrl && (
            <p>
              DayByDay names the address for delivery reports with each message, so there is nothing
              to enter: <code>{endpoints.statusUrl}</code>
            </p>
          )}
        </>
      ) : (
        <p>
          The installation has no public address yet. It gets one with the same tunnel that
          assistants use.
        </p>
      )}
      <ContextHint>
        The account ID, the API key and the signing secret belong to the host. Set them there with{" "}
        <code>./daybyday twilio configure</code> and restart DayByDay. Nobody types them into the
        browser.
      </ContextHint>
    </section>
  );
}

function Failures({ admin }: { admin: SmsAdmin }) {
  const { stamp } = useLocale();
  if (!admin.errors.length) return null;
  return (
    <section className="panel stack" aria-label="Delivery problems">
      <h2>Delivery problems of the last week</h2>
      <ul className="failure-list">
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
    <section className="panel stack" aria-label="Settings for text messages">
      <div>
        <h2>Settings</h2>
        <p>
          A change applies at once, without a restart. Live mode sends nothing by itself: each kind
          of message has a switch of its own.
        </p>
      </div>
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        <ul className="stack">
          {items
            .filter((item) => item.group === "Text messages")
            .map((item) => (
              <VariableRow key={item.name + ":" + item.value + ":" + item.source} item={item} />
            ))}
        </ul>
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
    <State pending={query.isPending} error={query.isError} retry={query.refetch}>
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
