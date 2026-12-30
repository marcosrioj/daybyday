import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { Ban, Pencil, ScrollText, Trash2, UserRoundCheck } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import { asInstant, local } from "../../shared/lib/time";
import type { SmsConsent, SmsParticipant, SmsStatus } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { CopyButton } from "../../shared/ui/copy-row";
import { Field } from "../../shared/ui/form-fields";
import { ListPagination, useListPage, usePageSize } from "../../shared/ui/pagination";
import { stillReviewing } from "../settings/settings-route";
import { noticeVersion, participantNotice } from "./sms-notice";
import { methodText, onlySends } from "./sms-text";
import { after } from "../messages/use-messages";
import { smsSettingsPath } from "./use-sms";

const root = [...smsSettingsPath, "people"];

// What allows a message to another person: their own agreement in writing, or the responsibility that the user took for
// texting people without it. Their own no ends both.
function permission(person: SmsParticipant): [string, string] {
  if (person.blocked) return ["Blocked", "badge red"];
  if (onlySends(person)) return ["Only sends", "badge"];
  if (person.suppressed) return ["Opted out", "badge red"];
  if (person.consented) return ["Agreed", "badge green"];
  if (person.declined) return ["Wants no texts", "badge red"];
  return person.responsible
    ? ["Your responsibility", "badge blue"]
    : ["No consent yet", "badge amber"];
}

export function PersonForm({ person, close }: { person: SmsParticipant; close: () => void }) {
  const { api, write, busy, error } = useWrite();
  const [name, setName] = useState(person.name);
  const [number, setNumber] = useState("");
  const [language, setLanguage] = useState(person.language);
  function save(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    void write(
      () =>
        api.updateMessagePerson(person.id, {
          version: person.version,
          name,
          language,
          number: number.trim() || null,
        }),
      close,
    );
  }
  return (
    <Dialog title={"Edit " + person.label} close={close}>
      <form className="stack field-form" onSubmit={save} autoComplete="off">
        <Field
          label="Name (optional)"
          description="Only you see this name. Without one, the number stands for the person."
        >
          <input
            data-focus
            maxLength={60}
            value={name}
            disabled={busy}
            onChange={(event) => setName(event.target.value)}
          />
        </Field>
        <Field
          label="New mobile number"
          description="Leave this empty to keep the present number. A consent does not follow to another number, and messages that wait for the earlier one are cancelled."
        >
          <input
            type="tel"
            inputMode="tel"
            maxLength={32}
            value={number}
            disabled={busy}
            placeholder={person.maskedNumber}
            onChange={(event) => setNumber(event.target.value)}
          />
        </Field>
        <LanguageField value={language} change={setLanguage} disabled={busy} />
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

export function LanguageField({
  value,
  change,
  disabled,
}: {
  value: string;
  change: (value: string) => void;
  disabled: boolean;
}) {
  return (
    <Field
      label="Language of the messages"
      description="The fixed words are written in this language: how to answer and how to stop. Your text stays as you write it."
    >
      <select value={value} disabled={disabled} onChange={(event) => change(event.target.value)}>
        <option value="en">English</option>
        <option value="fr">French</option>
      </select>
    </Field>
  );
}

const recordWords = ({ granted, method }: SmsConsent) =>
  (granted ? "Agreed " : "Ended ") + methodText(method);

// Every record that was made for this person. None is changed or deleted, because they show why a message was allowed.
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
                  <strong>{recordWords(record)}</strong>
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

type Happened = "agreed" | "ended";

// Keeps how a person agreed or that they want no more texts. DayByDay cannot see the paper or the email, so it asks where
// it is.
export function ConsentDialog({
  person,
  status,
  close,
}: {
  person: SmsParticipant;
  status: SmsStatus;
  close: () => void;
}) {
  const { api, write, busy, error } = useWrite();
  const { zone } = useLocale();
  // Someone who agreed is not asked anything, so that a look at the records cannot end that.
  const [what, setWhat] = useState<Happened | null>(
    person.consented ? null : person.suppressed ? "ended" : "agreed",
  );
  const granted = what === "agreed";
  const name = person.label;
  const [method, setMethod] = useState("form");
  const [obtained, setObtained] = useState(() =>
    local(new Date().toISOString(), zone).toPlainDateTime().toString({ smallestUnit: "minute" }),
  );
  const [evidence, setEvidence] = useState("");
  const [confirmed, setConfirmed] = useState(false);
  const notice = participantNotice(status.phone?.senderName ?? "", person.language);
  function save(event: FormEvent) {
    event.preventDefault();
    if (busy || !what) return;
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
    <Dialog title={"Consent of " + name} close={close}>
      <div className="stack">
        {person.suppressed && (
          <p role="alert">
            This person texted STOP. They have to text START to the service number themselves, and
            then agree again in writing. Nobody else can do that for them.
          </p>
        )}
        {person.declined && !person.suppressed && (
          <p role="status">
            This person wanted no more texts. Only their own new agreement in writing counts now.
          </p>
        )}
        <form className="stack field-form" onSubmit={save} autoComplete="off">
          <Field
            label="What happened"
            description="Record what the person did, on the day they did it."
          >
            <select
              value={what ?? ""}
              disabled={busy}
              onChange={(event) => {
                setWhat(event.target.value as Happened);
                setMethod("form");
              }}
            >
              {!what && <option value="">Choose to add a record</option>}
              <option value="agreed" disabled={person.suppressed}>
                They agreed in writing
              </option>
              <option value="ended">They want no more texts</option>
            </select>
          </Field>
          {granted && (
            <figure className="message-notice" aria-label="Words to agree to">
              <figcaption>
                The person agrees to these words, on paper or in a message to you:
              </figcaption>
              <blockquote lang={person.language === "fr" ? "fr-CA" : undefined}>
                {notice}
              </blockquote>
              <CopyButton label="words" value={notice} showLabel />
            </figure>
          )}
          {what && (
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
                {name} agreed to these words, and I keep the original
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
              disabled={busy || !what || (granted && (!confirmed || person.suppressed))}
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

// Asks before somebody is blocked, because nobody can bring back what they write from then on.
export function BlockDialog({
  name,
  channel = "sms",
  busy,
  close,
  block,
}: {
  name: string;
  channel?: string;
  busy: boolean;
  close: () => void;
  block: () => void;
}) {
  return (
    <Dialog title={"Block " + name} close={close}>
      <p>
        DayByDay keeps nothing that they write from now on, and sends them nothing. Their
        conversations close, and you can still read them. They are not told.{" "}
        {channel === "email"
          ? "Your mailbox still gets their email, and you can unblock them at any time."
          : "A STOP from them still counts, and you can unblock them at any time."}
      </p>
      <div className="actions mt-5">
        <button data-focus onClick={close}>
          Cancel
        </button>
        <button className="danger" disabled={busy} onClick={block}>
          Block
        </button>
      </div>
    </Dialog>
  );
}

// Everyone the user texted or who texted the service number. The list fills itself, because a message needs a number and
// nothing else. It is where a name, a consent, a block or a removal is kept.
export function SmsPeople({ status }: { status: SmsStatus }) {
  const { path, navigate } = useRoute();
  const { stamp } = useLocale();
  const { api, write, busy, error } = useWrite();
  const preference = usePageSize("people");
  const list = useListPage(status.participants, "", preference.size);
  const [id, step] = after(root, path);
  const person = status.participants.find((item) => item.id === id);
  const close = () => navigate(smsSettingsPath, true);
  // What a dialog asked is done only while that dialog is open.
  function confirm(target: SmsParticipant, asked: string, action: () => Promise<unknown>) {
    if (busy || !stillReviewing(...root, target.id, asked)) return;
    close();
    void write(action);
  }
  return (
    <section className="panel stack" aria-label="People" ref={list.target} tabIndex={-1}>
      <div>
        <h2>People</h2>
        <p>
          Everyone you texted, and everyone who texted the service number. You add nobody here: to
          write first, open a task or an event and choose Text a person. DayByDay keeps the number,
          so that an answer finds its conversation and a STOP is respected.
          {!status.features.responsibility && " Before that, each person has to agree in writing."}
        </p>
      </div>
      {!status.features.participants && (
        <ContextHint>
          This installation does not send messages to other people yet. An admin turns that on.
        </ContextHint>
      )}
      {status.participants.length ? (
        <ul className="failure-list sms-people" aria-label="Names and numbers">
          {list.rows.map((item) => {
            const [text, badge] = permission(item);
            const name = item.label;
            return (
              <li key={item.id}>
                <div>
                  <div className="sms-name">
                    <h3>{name}</h3>
                    <span className={badge}>{text}</span>
                  </div>
                  <small>
                    {item.name && item.maskedNumber + " · "}
                    {item.language === "fr" ? "French" : "English"}
                    {item.consent &&
                      ` · ${recordWords(item.consent)} on ${stamp(item.consent.obtainedUtc)}`}
                  </small>
                </div>
                <div className="actions">
                  {!onlySends(item) && (
                    <button
                      aria-label={"Consent of " + name}
                      disabled={busy}
                      onClick={() => navigate([...root, item.id, "consent"])}
                    >
                      <ScrollText aria-hidden />
                      Consent
                    </button>
                  )}
                  <button
                    aria-label={"Edit " + name}
                    disabled={busy}
                    onClick={() => navigate([...root, item.id])}
                  >
                    <Pencil aria-hidden />
                    Edit
                  </button>
                  {item.blocked ? (
                    <button
                      aria-label={"Unblock " + name}
                      disabled={busy}
                      onClick={() => void write(() => api.blockMessagePerson(item.id, false))}
                    >
                      <UserRoundCheck aria-hidden />
                      Unblock
                    </button>
                  ) : (
                    <button
                      aria-label={"Block " + name}
                      disabled={busy}
                      onClick={() => navigate([...root, item.id, "block"])}
                    >
                      <Ban aria-hidden />
                      Block
                    </button>
                  )}
                  <button
                    className="danger"
                    aria-label={"Remove " + name}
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
      <ListPagination
        label="People pages"
        page={list.page}
        count={list.rows.length}
        total={status.participants.length}
        preference={preference}
        change={list.change}
      />
      {error && <p role="alert">{error}</p>}
      {person && !step && <PersonForm key={person.id} person={person} close={close} />}
      {person && step === "consent" && (
        <ConsentDialog key={person.id} person={person} status={status} close={close} />
      )}
      {person && step === "block" && !person.blocked && (
        <BlockDialog
          name={person.label}
          busy={busy}
          close={close}
          block={() => confirm(person, "block", () => api.blockMessagePerson(person.id, true))}
        />
      )}
      {person && step === "remove" && (
        <Dialog title={"Remove " + person.label} close={close}>
          <p>
            Messages that wait are cancelled and their conversations close. You can still read them
            until they are deleted. The records stay. A consent does not come back when you text the
            number again, and a STOP still holds. When they write again they are back in this list,
            also after a block.
          </p>
          <div className="actions mt-5">
            <button data-focus onClick={close}>
              Cancel
            </button>
            <button
              className="danger"
              disabled={busy}
              onClick={() => confirm(person, "remove", () => api.removeMessagePerson(person.id))}
            >
              Remove person
            </button>
          </div>
        </Dialog>
      )}
    </section>
  );
}
