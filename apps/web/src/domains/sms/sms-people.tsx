import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { Pencil, Plus, ScrollText, Trash2 } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import { asInstant, local } from "../../shared/lib/time";
import type { SmsConsent, SmsParticipant, SmsStatus } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { CopyButton } from "../../shared/ui/copy-row";
import { Field } from "../../shared/ui/form-fields";
import { stillReviewing } from "../settings/settings-route";
import { noticeVersion, participantNotice } from "./sms-notice";
import { methodText } from "./sms-text";
import { after, smsSettingsPath } from "./use-sms";

const root = [...smsSettingsPath, "people"];

// Another person has to agree in writing before the first message, and their own STOP ends that at once.
function agreement({ consented, suppressed }: SmsParticipant): [string, string] {
  if (suppressed) return ["Opted out", "badge red"];
  return consented ? ["Agreed", "badge green"] : ["No consent yet", "badge amber"];
}

function PersonForm({
  person,
  simulated,
  close,
}: {
  person?: SmsParticipant;
  simulated: boolean;
  close: () => void;
}) {
  const { api, write, busy, error } = useWrite();
  const [name, setName] = useState(person?.name ?? "");
  const [number, setNumber] = useState("");
  const [language, setLanguage] = useState(person?.language ?? "en");
  function save(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    void write(async () => {
      if (person)
        await api.updateSmsParticipant(person.id, {
          version: person.version,
          name,
          language,
          number: number.trim() || null,
        });
      else await api.createSmsParticipant({ name, number, language });
    }, close);
  }
  return (
    <Dialog title={person ? "Edit " + person.name : "Add a person"} close={close}>
      <form className="stack field-form" onSubmit={save} autoComplete="off">
        <Field label="Name" description="Only you see this name.">
          <input
            data-focus
            required
            maxLength={60}
            value={name}
            disabled={busy}
            onChange={(event) => setName(event.target.value)}
          />
        </Field>
        <Field
          label={person ? "New mobile number" : "Mobile number"}
          description={
            person
              ? "Leave this empty to keep the present number. Another number needs a new consent, and messages that wait for the earlier one are cancelled."
              : "A Canadian mobile number with its area code."
          }
        >
          <input
            type="tel"
            inputMode="tel"
            required={!person}
            maxLength={32}
            value={number}
            disabled={busy}
            placeholder={person?.maskedNumber ?? (simulated ? "+1 604 555 0120" : "+1")}
            onChange={(event) => setNumber(event.target.value)}
          />
        </Field>
        <Field
          label="Language of the messages"
          description="DayByDay writes its own words in this language: the greeting, the codes and how to stop. Your text stays as you write it."
        >
          <select
            value={language}
            disabled={busy}
            onChange={(event) => setLanguage(event.target.value)}
          >
            <option value="en">English</option>
            <option value="fr">French</option>
          </select>
        </Field>
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          <button className="primary" type="submit" disabled={busy}>
            Save
          </button>
          <button type="button" disabled={busy} onClick={close}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  );
}

const consentWords = ({ granted, method }: SmsConsent) =>
  (granted ? "Agreed " : "Withdrawn ") + methodText(method);

// Every record that was made for this person. None is changed or deleted, because they prove why a message was allowed.
function ConsentHistory({ person }: { person: SmsParticipant }) {
  const { api } = useSession();
  const { stamp } = useLocale();
  const records = useQuery({
    queryKey: ["sms", "consents", person.id],
    queryFn: ({ signal }) => api.smsConsents(person.id, signal),
  });
  return (
    <section className="stack" aria-label="Records">
      <h3>Records</h3>
      <State pending={records.isPending} error={records.isError} retry={records.refetch}>
        {records.data?.length ? (
          <ul className="failure-list">
            {records.data.map((record) => (
              <li key={record.id}>
                <div>
                  <strong>{consentWords(record)}</strong>
                  <time dateTime={record.obtainedUtc}>{stamp(record.obtainedUtc)}</time>
                  {record.evidence && <small>{record.evidence}</small>}
                  <small>
                    Recorded {stamp(record.recordedUtc)} · text of {record.noticeVersion}
                  </small>
                </div>
              </li>
            ))}
          </ul>
        ) : (
          <p>There is no record yet.</p>
        )}
      </State>
    </section>
  );
}

// Keeps how a person agreed, or that they withdrew. DayByDay cannot see the paper or the email, so it asks where it is.
function ConsentDialog({
  person,
  sender,
  close,
}: {
  person: SmsParticipant;
  sender: string;
  close: () => void;
}) {
  const { api, write, busy, error } = useWrite();
  const { zone } = useLocale();
  // Someone who agreed is not asked anything, so that a look at the records cannot end their consent.
  const [granted, setGranted] = useState(person.consented ? null : !person.suppressed);
  const [method, setMethod] = useState("form");
  const [obtained, setObtained] = useState(() =>
    local(new Date().toISOString(), zone).toPlainDateTime().toString({ smallestUnit: "minute" }),
  );
  const [evidence, setEvidence] = useState("");
  const [confirmed, setConfirmed] = useState(false);
  const notice = participantNotice(sender, person.language);
  function save(event: FormEvent) {
    event.preventDefault();
    if (busy || granted === null) return;
    void write(() => {
      const [day, time] = obtained.split("T");
      return api.recordSmsConsent(person.id, {
        granted,
        method,
        obtainedUtc: asInstant(day, time, zone),
        evidence,
        noticeVersion,
      });
    }, close);
  }
  return (
    <Dialog title={"Consent of " + person.name} close={close}>
      <div className="stack">
        {person.suppressed && (
          <p role="alert">
            This person texted STOP. They have to text START to the service number themselves, and
            then agree again in writing. Nobody else can do that for them.
          </p>
        )}
        <form className="stack field-form" onSubmit={save} autoComplete="off">
          <Field
            label="What happened"
            description="Record what the person did, on the day they did it."
          >
            <select
              value={granted === null ? "" : granted ? "granted" : "withdrawn"}
              disabled={busy}
              onChange={(event) => {
                setGranted(event.target.value === "granted");
                setMethod("form");
              }}
            >
              {granted === null && <option value="">Choose to add a record</option>}
              <option value="granted" disabled={person.suppressed}>
                They agreed in writing
              </option>
              <option value="withdrawn">They no longer agree</option>
            </select>
          </Field>
          {granted && (
            <figure className="sms-notice" aria-label="Words to agree to">
              <figcaption>
                The person agrees to these words, on paper or in a message to you:
              </figcaption>
              <blockquote lang={person.language === "fr" ? "fr-CA" : undefined}>
                {notice}
              </blockquote>
              <CopyButton label="words" value={notice} showLabel />
            </figure>
          )}
          {granted !== null && (
            <>
              <div className="grid">
                <Field
                  label="How"
                  description={
                    granted
                      ? "A spoken yes is not enough."
                      : "A person can withdraw in any way, also by saying it."
                  }
                >
                  <select
                    value={method}
                    disabled={busy}
                    onChange={(event) => setMethod(event.target.value)}
                  >
                    <option value="form">On a form that they signed</option>
                    <option value="email">By email</option>
                    <option value="message">By another written message</option>
                    {!granted && <option value="spoken">In person or on the phone</option>}
                  </select>
                </Field>
                <Field
                  label="When"
                  description="The date and time of their answer, in your time zone."
                >
                  <input
                    type="datetime-local"
                    required
                    value={obtained}
                    disabled={busy}
                    onChange={(event) => setObtained(event.target.value)}
                  />
                </Field>
              </div>
              <Field
                label="Where the record is"
                description="Say where you keep it, such as the name of a form or the date of an email. Do not paste private details."
              >
                <input
                  required={granted}
                  maxLength={500}
                  value={evidence}
                  disabled={busy}
                  onChange={(event) => setEvidence(event.target.value)}
                />
              </Field>
            </>
          )}
          {granted && (
            <label className="check">
              <input
                type="checkbox"
                checked={confirmed}
                disabled={busy}
                onChange={(event) => setConfirmed(event.target.checked)}
              />
              <span>
                {person.name} agreed to these words, and I keep the original
                <small>
                  A number in your contacts, or a question they once asked, is not consent.
                </small>
              </span>
            </label>
          )}
          {error && <p role="alert">{error}</p>}
          <div className="actions">
            <button
              className="primary"
              type="submit"
              disabled={busy || granted === null || (granted && (!confirmed || person.suppressed))}
            >
              Save record
            </button>
            <button type="button" disabled={busy} onClick={close}>
              Cancel
            </button>
          </div>
        </form>
        <ConsentHistory person={person} />
      </div>
    </Dialog>
  );
}

// The people this user may text about shared tasks and events. The messages themselves are written on the task or event.
export function SmsPeople({ status }: { status: SmsStatus }) {
  const { path, navigate } = useRoute();
  const { stamp } = useLocale();
  const { api, write, busy, error } = useWrite();
  const [id, step] = after(root, path);
  const person = status.participants.find((item) => item.id === id);
  const close = () => navigate(smsSettingsPath, true);
  const simulated = status.mode === "simulation";
  function remove(target: SmsParticipant) {
    if (busy || !stillReviewing(...root, target.id, "remove")) return;
    close();
    void write(() => api.removeSmsParticipant(target.id));
  }
  return (
    <section className="panel stack" aria-label="People you text">
      <div className="between">
        <div>
          <h2>People you text</h2>
          <p>
            For the people who share an appointment or a task with you. Each one agrees in writing
            first. Then open a task or an event and choose Text a person.
          </p>
        </div>
        <button disabled={busy || !status.phone} onClick={() => navigate([...root, "new"])}>
          <Plus aria-hidden />
          Add a person
        </button>
      </div>
      {!status.features.participants && (
        <ContextHint>
          This installation does not send messages to other people yet. An admin turns that on. You
          can already prepare your list.
        </ContextHint>
      )}
      {status.phone && !status.phone.senderName && status.participants.length > 0 && (
        <p role="status">
          Write your name for messages to other people above, so that they know who writes to them.
        </p>
      )}
      {status.participants.length ? (
        <ul className="failure-list sms-people" aria-label="People">
          {status.participants.map((item) => {
            const [text, badge] = agreement(item);
            return (
              <li key={item.id}>
                <div>
                  <div className="sms-name">
                    <h3>{item.name}</h3>
                    <span className={badge}>{text}</span>
                  </div>
                  <small>
                    {item.maskedNumber} · {item.language === "fr" ? "French" : "English"}
                    {item.consent &&
                      ` · ${consentWords(item.consent)} on ${stamp(item.consent.obtainedUtc)}`}
                  </small>
                </div>
                <div className="actions">
                  <button
                    aria-label={"Consent of " + item.name}
                    disabled={busy}
                    onClick={() => navigate([...root, item.id, "consent"])}
                  >
                    <ScrollText aria-hidden />
                    Consent
                  </button>
                  <button
                    aria-label={"Edit " + item.name}
                    disabled={busy}
                    onClick={() => navigate([...root, item.id])}
                  >
                    <Pencil aria-hidden />
                    Edit
                  </button>
                  <button
                    className="danger"
                    aria-label={"Remove " + item.name}
                    disabled={busy}
                    onClick={() => navigate([...root, item.id, "remove"])}
                  >
                    <Trash2 aria-hidden />
                    Remove
                  </button>
                </div>
              </li>
            );
          })}
        </ul>
      ) : (
        <p>{status.phone ? "Nobody is here yet." : "Connect your own phone first."}</p>
      )}
      {error && <p role="alert">{error}</p>}
      {id === "new" && !step && status.phone && <PersonForm simulated={simulated} close={close} />}
      {person && !step && (
        <PersonForm key={person.id} person={person} simulated={simulated} close={close} />
      )}
      {person && step === "consent" && (
        <ConsentDialog
          key={person.id}
          person={person}
          sender={status.phone?.senderName ?? ""}
          close={close}
        />
      )}
      {person && step === "remove" && (
        <Dialog title={"Remove " + person.name} close={close}>
          <p>
            Messages that wait are cancelled and their conversations close. You can still read them
            until they are deleted. The records of consent stay. If you add {person.name} again,
            they have to agree again.
          </p>
          <div className="actions mt-5">
            <button data-focus onClick={close}>
              Cancel
            </button>
            <button className="danger" disabled={busy} onClick={() => remove(person)}>
              Remove person
            </button>
          </div>
        </Dialog>
      )}
    </section>
  );
}
