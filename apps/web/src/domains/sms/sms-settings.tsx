import { CircleAlert, MessageSquareText } from "lucide-react";
import { useSession } from "../../providers/session";
import type { SmsStatus } from "../../shared/types/contracts";
import { State } from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { EncryptionNote } from "../settings/encryption-notice";
import { SmsChoicesForm } from "./sms-choices";
import { SmsPeople } from "./sms-people";
import { SmsPhonePanel } from "./sms-phone";
import { SmsPrivacy } from "./sms-privacy";
import { SmsSimulation } from "./sms-simulation";
import { reasonText } from "../messages/message-text";
import { smsOn, useMessages } from "../messages/use-messages";
import { shownNumber } from "./use-sms";

const modes = new Map<string, [string, string]>([
  ["simulation", ["Simulation", "badge blue"]],
  ["live", ["On", "badge green"]],
]);

// What this installation may send, in words. An admin turns each kind on by itself.
const features = [
  ["reminders", "Reminders to your phone"],
  ["actions", "Acting by reply"],
  ["participants", "Messages to other people"],
  ["replies", "Answers from your phone to other people"],
  ["responsibility", "Texting people who did not agree"],
] as const;

function Problem({ code }: { code: string }) {
  const { session } = useSession();
  const admin = session.role === "admin";
  return (
    <div role="alert" className="problem-card amber">
      <CircleAlert aria-hidden />
      <div>
        <p>{reasonText(code)}</p>
        {code === "no_key" ? (
          <RouteLink page="settings" path={["encryption"]} className="record-link">
            Create your key
          </RouteLink>
        ) : (
          admin && (
            <RouteLink page="admin" path={["sms"]} className="record-link">
              Open SMS in Admin
            </RouteLink>
          )
        )}
      </div>
    </div>
  );
}

function Readiness({ status }: { status: SmsStatus }) {
  const [mode, badge] = modes.get(status.mode) ?? ["Off", "badge"];
  const on = smsOn(status);
  const { serviceNumber } = status;
  return (
    <section className="panel stack" aria-label="Text messages">
      <div className="between">
        <div>
          <h2>Text messages</h2>
          <p>
            Get reminders on your own phone, answer them by text, write to other people about a task
            or an event, and read what anyone texts to the service number. Everyone sees that
            number, never your own.
          </p>
        </div>
        <span className={badge}>{mode}</span>
      </div>
      {status.problem && <Problem code={status.problem} />}
      {status.mode === "simulation" && (
        <p role="status">
          Messages are simulated. Nothing is sent to a phone, so you can try everything here with
          fictional numbers.
        </p>
      )}
      {on && (
        <dl className="data">
          <div>
            <dt>Service number</dt>
            <dd>
              {serviceNumber ? (
                <>
                  {shownNumber(serviceNumber.number)} ({serviceNumber.label}){" "}
                  {serviceNumber.suspended && <span className="badge amber">Suspended</span>}
                </>
              ) : (
                "None yet"
              )}
            </dd>
          </div>
          {features.map(([id, name]) => (
            <div key={id}>
              <dt>{name}</dt>
              <dd>{status.features[id] ? "Available" : "Not available here"}</dd>
            </div>
          ))}
          <div>
            <dt>Sent today</dt>
            <dd>
              {Number(status.sentToday)} of {Number(status.dailyLimit)}
            </dd>
          </div>
        </dl>
      )}
      <RouteLink page="messages" path={[]} className="record-link">
        <MessageSquareText aria-hidden />
        Open Messages
      </RouteLink>
      <EncryptionNote>
        <span>Your messages, names and numbers are encrypted with your key.</span>
      </EncryptionNote>
    </section>
  );
}

// Everything about text messages for one user. An installation without them still says so here, and lets a phone go that
// was connected before.
export function SmsSettings() {
  const query = useMessages();
  const status = query.data?.sms ?? undefined;
  const on = smsOn(status);
  return (
    <>
      <State
        pending={query.isPending}
        error={query.isError}
        retry={query.refetch}
        keep={!!query.data}
      >
        {status && (
          <>
            <Readiness status={status} />
            {(on || status.earlierPhone) && <SmsPhonePanel status={status} />}
            {on && status.phone && (
              <SmsChoicesForm
                key={status.phone.version}
                phone={status.phone}
                accountId={
                  query.data?.accounts.find((item) => item.account.channel === "sms")?.account.id
                }
                offered={status.features.responsibility}
              />
            )}
            {(on || status.participants.length > 0) && <SmsPeople status={status} />}
            {on && <SmsPrivacy days={Number(query.data?.keepDays)} />}
            {status.mode === "simulation" && <SmsSimulation status={status} />}
          </>
        )}
      </State>
    </>
  );
}
