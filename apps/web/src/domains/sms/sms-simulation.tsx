import { useState, type FormEvent } from "react";
import { RefreshCw, Send } from "lucide-react";
import { toast } from "sonner";
import { useWrite } from "../../providers/session";
import type { SmsStatus } from "../../shared/types/contracts";
import { Field } from "../../shared/ui/form-fields";
import { RouteLink } from "../../shared/ui/route-link";

// The last two digits of a fictional number decide what happens to a message, so that each outcome can be seen here.
const endings: [string, string][] = [
  ["90", "The number does not exist, so the message fails."],
  ["91", "The person opted out at the provider."],
  ["92", "The provider is busy at first, and takes the message later."],
  ["93", "The phone is off, so the message is not delivered."],
  ["94", "The carrier filters the message."],
  ["95", "The answer of the provider is lost, and found later."],
  ["96", "The answer is lost and nothing is found, so the message stays unknown."],
  ["97", "No report arrives, so the message stays sent."],
];

const stranger = "new";

// Plays the other side of a conversation. No message leaves this installation, and what works here goes the same way as a
// real message.
export function SmsSimulation({ status }: { status: SmsStatus }) {
  const { api, write, busy, error } = useWrite();
  const [from, setFrom] = useState("");
  const [sender, setSender] = useState("");
  const [text, setText] = useState("");
  function send(event: FormEvent) {
    event.preventDefault();
    if (busy || !text.trim()) return;
    void write(
      () =>
        api.simulateSms(
          from === stranger ? { text, number: sender } : { text, participantId: from || null },
        ),
      () => {
        setText("");
        toast.success("The service number has the message");
      },
      false,
    );
  }
  return (
    <section className="panel stack" aria-label="Simulation">
      <div>
        <h2>Simulation</h2>
        <p>
          No message leaves this installation. Write here as if you texted the service number from a
          phone, and see the result in{" "}
          <RouteLink page="messages" path={[]} className="record-link sms-inline">
            Messages
          </RouteLink>
          .
        </p>
      </div>
      {status.phone ? (
        <form className="stack field-form" onSubmit={send} autoComplete="off">
          <Field label="Write from" description="The phone that the message comes from.">
            <select value={from} disabled={busy} onChange={(event) => setFrom(event.target.value)}>
              <option value="">Your phone ({status.phone.maskedNumber})</option>
              <option value={stranger}>Somebody new</option>
              {status.participants.map((person) => (
                <option key={person.id} value={person.id}>
                  {person.name ? `${person.name} (${person.maskedNumber})` : person.label}
                </option>
              ))}
            </select>
          </Field>
          {from === stranger && (
            <Field
              label="Their number or name"
              description="A fictional number such as 604 555 0177, or a name of up to 11 letters as companies use it."
            >
              <input
                required
                maxLength={32}
                value={sender}
                disabled={busy}
                onChange={(event) => setSender(event.target.value)}
              />
            </Field>
          )}
          <Field
            label="Text message"
            description="For example DONE or SNOOZE 30 after a reminder, CONFIRM after an invitation, STOP, or words of your own."
          >
            <textarea
              rows={2}
              maxLength={1600}
              value={text}
              disabled={busy}
              onChange={(event) => setText(event.target.value)}
            />
          </Field>
          {error && <p role="alert">{error}</p>}
          <div className="actions">
            <button className="primary" type="submit" disabled={busy || !text.trim()}>
              <Send aria-hidden />
              Text the service number
            </button>
            <button
              type="button"
              disabled={busy}
              onClick={() =>
                void write(
                  () => api.runSms(),
                  () => toast.success("Everything that was due is processed"),
                  false,
                )
              }
            >
              <RefreshCw aria-hidden />
              Process now
            </button>
          </div>
        </form>
      ) : (
        <p>Connect a fictional phone first.</p>
      )}
      <details>
        <summary>Fictional numbers that show a problem</summary>
        <p>
          Use a Canadian area code and 555-0100 to 555-0199. Most of them receive every message. The
          last two digits of these ones cause something else:
        </p>
        <dl className="data">
          {endings.map(([ending, detail]) => (
            <div key={ending}>
              <dt>555-01{ending}</dt>
              <dd>{detail}</dd>
            </div>
          ))}
        </dl>
      </details>
    </section>
  );
}
