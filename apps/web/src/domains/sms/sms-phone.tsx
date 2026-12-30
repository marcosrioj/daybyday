import { useEffect, useState, type FormEvent } from "react";
import { MessageSquareText, Smartphone, Unplug } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type { SmsStatus, SmsVerification } from "../../shared/types/contracts";
import { ContextHint, Dialog } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import { stillReviewing } from "../settings/settings-route";
import { noticeVersion } from "./sms-notice";
import { after, smsOn } from "../messages/use-messages";
import { smsSettingsPath } from "./use-sms";

const leaving = [...smsSettingsPath, "disconnect"];

// Asks for the number and for the agreement to one code. That agreement covers no other message.
function ConnectForm({ status, cancel }: { status: SmsStatus; cancel?: () => void }) {
  const { api, write, busy, error } = useWrite();
  const [number, setNumber] = useState("");
  const [agreed, setAgreed] = useState(false);
  const simulated = status.mode === "simulation";
  function start(event: FormEvent) {
    event.preventDefault();
    if (busy || !agreed || !number.trim()) return;
    void write(() => api.startSmsVerification({ number, agreed, noticeVersion }), undefined, false);
  }
  return (
    <form className="stack" onSubmit={start} autoComplete="off">
      <Field
        label="Your mobile number"
        description="A Canadian mobile number with its country and area code. DayByDay checks the area code, because other countries share +1."
      >
        <input
          type="tel"
          inputMode="tel"
          autoComplete="tel"
          maxLength={32}
          placeholder={simulated ? "+1 604 555 0142" : "+1"}
          value={number}
          disabled={busy}
          onChange={(event) => setNumber(event.target.value)}
        />
      </Field>
      {simulated && (
        <ContextHint>
          While messages are simulated, use a fictional number: a Canadian area code and 555-0100 to
          555-0199. Never type a real phone here.
        </ContextHint>
      )}
      <label className="check">
        <input
          type="checkbox"
          checked={agreed}
          disabled={busy}
          onChange={(event) => setAgreed(event.target.checked)}
        />
        <span>
          Text me a one-time code to check that this phone is mine
          <small>
            Your carrier may charge for the message. You agree to nothing else with this. What you
            receive afterwards is your choice below.
          </small>
        </span>
      </label>
      {error && <p role="alert">{error}</p>}
      <div className="actions">
        <button className="primary" type="submit" disabled={busy || !agreed || !number.trim()}>
          <MessageSquareText aria-hidden />
          Text me a code
        </button>
        {cancel && (
          <button type="button" disabled={busy} onClick={cancel}>
            Keep my present number
          </button>
        )}
      </div>
    </form>
  );
}

// The seconds until an instant, counted while someone waits for it. A device whose clock is wrong waits a minute at most,
// as the server asks for.
const longestWait = 60;
function useSecondsUntil(instant: string) {
  const [seconds, setSeconds] = useState(longestWait);
  useEffect(() => {
    const end = Math.min(Date.parse(instant), Date.now() + longestWait * 1000);
    const count = () => setSeconds(Math.max(0, Math.ceil((end - Date.now()) / 1000)));
    count();
    const timer = window.setInterval(count, 1000);
    return () => window.clearInterval(timer);
  }, [instant]);
  return seconds;
}

function CodeForm({
  verification,
  done,
  restart,
}: {
  verification: SmsVerification;
  done: () => void;
  restart: () => void;
}) {
  const { api, write, busy, error } = useWrite();
  const { zone } = useLocale();
  const [code, setCode] = useState("");
  const [wrong, setWrong] = useState(false);
  const wait = useSecondsUntil(verification.resendUtc);
  const checks = Number(verification.checksLeft);
  function check(event: FormEvent) {
    event.preventDefault();
    if (busy || !code.trim()) return;
    void write(
      () => api.checkSmsVerification(verification.id, { code: code.trim(), zone }),
      (right) => {
        setWrong(!right);
        setCode("");
        if (right) done();
      },
      false,
    );
  }
  return (
    <form className="stack" onSubmit={check} autoComplete="off">
      <p role="status">
        A code is on its way to {verification.maskedNumber}. It works for ten minutes.
      </p>
      {verification.simulatedCode && (
        <ContextHint>
          Nothing was sent, because messages are simulated. The code is{" "}
          <code>{verification.simulatedCode}</code>.
        </ContextHint>
      )}
      <Field label="Code" description="The digits of the text message that you just got.">
        <input
          inputMode="numeric"
          autoComplete="one-time-code"
          maxLength={10}
          value={code}
          disabled={busy || checks === 0}
          onChange={(event) => setCode(event.target.value)}
        />
      </Field>
      {wrong && (
        <p role="alert">
          This is not the right code.{" "}
          {checks === 0
            ? "Ask for a new one."
            : checks === 1
              ? "You have one more try."
              : `You have ${checks} more tries.`}
        </p>
      )}
      {error && <p role="alert">{error}</p>}
      <div className="actions">
        <button className="primary" type="submit" disabled={busy || !code.trim() || checks === 0}>
          Check the code
        </button>
        <button
          type="button"
          disabled={busy || wait > 0}
          onClick={() =>
            void write(
              () => api.resendSmsVerification(verification.id),
              () => setWrong(false),
              false,
            )
          }
        >
          {wait > 0 ? `Text a new code in ${wait} s` : "Text a new code"}
        </button>
        <button type="button" disabled={busy} onClick={restart}>
          Use another number
        </button>
      </div>
    </form>
  );
}

// The phone that belongs to the account. Only a code that arrived on it proves that.
export function SmsPhonePanel({ status }: { status: SmsStatus }) {
  const { path, navigate } = useRoute();
  const { stamp } = useLocale();
  const { api, write, busy, error } = useWrite();
  const [replacing, setReplacing] = useState(false);
  const [restarted, setRestarted] = useState<string>();
  const { phone, earlierPhone, verification } = status;
  const pending = verification && verification.id !== restarted ? verification : null;
  const connecting = smsOn(status) && (!phone || replacing || !!pending);
  const reviewing =
    !!(phone || earlierPhone) && after(smsSettingsPath, path).join("/") === "disconnect";
  const close = () => navigate(smsSettingsPath, true);
  function disconnect() {
    if (busy || !stillReviewing(...leaving)) return;
    close();
    void write(() => api.disconnectSmsPhone());
  }
  return (
    <section className="panel stack" aria-label="Your phone">
      <div className="between">
        <div>
          <h2>Your phone</h2>
          <p>
            {phone
              ? phone.maskedNumber
              : "You keep your phone, your carrier and your number, and answer in your usual messages app."}
          </p>
        </div>
        <span className={phone ? "badge green" : "badge"}>
          {phone ? "Connected" : "Not connected"}
        </span>
      </div>
      {phone && (
        <dl className="data">
          <div>
            <dt>Checked</dt>
            <dd>
              <time dateTime={phone.verifiedUtc}>{stamp(phone.verifiedUtc)}</time>
            </dd>
          </div>
        </dl>
      )}
      {phone?.suppressed && (
        <p role="alert">
          This phone texted STOP, so DayByDay sends it nothing. To start again, text START to the
          service number and then choose below what you want to receive.
        </p>
      )}
      {earlierPhone && (
        <p role="status">
          DayByDay still keeps {earlierPhone}, which you connected while text messages worked in
          another way here. It gets nothing now. You can take it away.
        </p>
      )}
      {connecting && (
        <>
          {phone && (
            <p>
              Your present number keeps working until the new one is checked. Then its choices end,
              messages that wait are cancelled, and you choose again what you receive.
            </p>
          )}
          {pending ? (
            <CodeForm
              key={pending.id}
              verification={pending}
              done={() => setReplacing(false)}
              restart={() => setRestarted(pending.id)}
            />
          ) : (
            <ConnectForm status={status} cancel={phone ? () => setReplacing(false) : undefined} />
          )}
        </>
      )}
      {error && <p role="alert">{error}</p>}
      {(phone || earlierPhone) && !(phone && connecting) && (
        <div className="actions">
          {phone && (
            <button disabled={busy} onClick={() => setReplacing(true)}>
              <Smartphone aria-hidden />
              Change number
            </button>
          )}
          <button className="danger" disabled={busy} onClick={() => navigate(leaving)}>
            <Unplug aria-hidden />
            Disconnect
          </button>
        </div>
      )}
      {reviewing && (
        <Dialog title="Disconnect your phone" close={close}>
          <p>
            DayByDay sends nothing more to {phone?.maskedNumber ?? earlierPhone}. Texts that wait,
            also those to other people, are cancelled. Your tasks, events and conversations stay as
            they are.
          </p>
          <div className="actions mt-5">
            <button data-focus onClick={close}>
              Cancel
            </button>
            <button className="danger" disabled={busy} onClick={disconnect}>
              Disconnect phone
            </button>
          </div>
        </Dialog>
      )}
    </section>
  );
}
