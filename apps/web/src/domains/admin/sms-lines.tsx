import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { Pause, Pencil, Play, Plus, Unlink, UserPlus } from "lucide-react";
import { smsProviderName } from "../../platform/providers";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import type { SmsAdmin, SmsLine } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";

const registrations = new Map([
  ["unverified", "Not checked"],
  ["pending", "Waiting for approval"],
  ["approved", "Approved"],
  ["not_required", "Not required"],
  ["rejected", "Rejected"],
]);
const settled = (registration: string) =>
  registration === "approved" || registration === "not_required";

const statuses = new Map([
  ["active", ["Active", "badge green"]],
  ["suspended", ["Suspended", "badge amber"]],
  ["retired", ["Retired", "badge"]],
]);

// Writes down a number that an admin already set up at the provider. DayByDay buys, changes and gives back none.
function AddNumber({ simulation, close }: { simulation: boolean; close: () => void }) {
  const { api, write, busy, error } = useWrite();
  const [provider, setProvider] = useState(simulation ? "simulated" : "twilio");
  const [label, setLabel] = useState("");
  const [number, setNumber] = useState("");
  const [phoneSid, setPhoneSid] = useState("");
  const [serviceSid, setServiceSid] = useState("");
  const real = provider !== "simulated";
  function save(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    void write(
      () =>
        api.createSmsLine({
          provider,
          label,
          number: real ? number : null,
          phoneSid: real ? phoneSid.trim() : null,
          serviceSid: real ? serviceSid.trim() : null,
        }),
      close,
    );
  }
  return (
    <Dialog title="Add a service number" close={close}>
      <form className="stack field-form" onSubmit={save} autoComplete="off">
        <Field
          label="Kind"
          description="A simulated number is fictional and reaches no phone. A real one has to exist at the provider already."
        >
          <select
            data-focus
            value={provider}
            disabled={busy}
            onChange={(event) => setProvider(event.target.value)}
          >
            <option value="simulated">Simulated</option>
            <option value="twilio">{smsProviderName("twilio")}</option>
          </select>
        </Field>
        <Field label="Label" description="A name for this number that its user sees too.">
          <input
            required
            maxLength={60}
            value={label}
            disabled={busy}
            onChange={(event) => setLabel(event.target.value)}
          />
        </Field>
        {real && (
          <>
            <Field
              label="Number"
              description="The Canadian local number, as the provider shows it. Pages show only its last digits afterwards."
            >
              <input
                type="tel"
                required
                maxLength={32}
                placeholder="+1"
                value={number}
                disabled={busy}
                onChange={(event) => setNumber(event.target.value)}
              />
            </Field>
            <Field label="Number ID" description="It starts with PN. It is not a secret.">
              <input
                required
                spellCheck={false}
                maxLength={34}
                placeholder="PN…"
                value={phoneSid}
                disabled={busy}
                onChange={(event) => setPhoneSid(event.target.value)}
              />
            </Field>
            <Field
              label="Messaging service ID"
              description="It starts with MG. Give each sender with a name of its own a separate service, because an opt-out counts for all numbers of a service."
            >
              <input
                required
                spellCheck={false}
                maxLength={34}
                placeholder="MG…"
                value={serviceSid}
                disabled={busy}
                onChange={(event) => setServiceSid(event.target.value)}
              />
            </Field>
          </>
        )}
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          <button className="primary" type="submit" disabled={busy}>
            Add number
          </button>
          <button type="button" disabled={busy} onClick={close}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  );
}

// Keeps what an admin checked at the provider. DayByDay cannot see a registration, so it asks where the proof is.
function EditNumber({ line, close }: { line: SmsLine; close: () => void }) {
  const { api, write, busy, error } = useWrite();
  const [draft, setDraft] = useState({
    version: line.version,
    label: line.label,
    status: line.status,
    registration: line.registration,
    registrationReference: line.registrationReference,
    optOutReady: line.optOutReady,
  });
  const change = (next: Partial<typeof draft>) => setDraft({ ...draft, ...next });
  const real = line.provider !== "simulated";
  function save(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    void write(() => api.updateSmsLine(line.id, draft), close);
  }
  return (
    <Dialog title={"Edit " + line.label} close={close}>
      <form className="stack field-form" onSubmit={save} autoComplete="off">
        <Field label="Label" description="A name for this number that its user sees too.">
          <input
            data-focus
            required
            maxLength={60}
            value={draft.label}
            disabled={busy}
            onChange={(event) => change({ label: event.target.value })}
          />
        </Field>
        <Field
          label="Status"
          description="A suspended or retired number sends nothing. It still takes a STOP. End its assignment before you retire it."
        >
          <select
            value={draft.status}
            disabled={busy}
            onChange={(event) => change({ status: event.target.value })}
          >
            {[...statuses].map(([id, [name]]) => (
              <option key={id} value={id}>
                {name}
              </option>
            ))}
          </select>
        </Field>
        {real && (
          <>
            <Field
              label="Registration"
              description="What the provider says about this number and its use. Nothing is sent before it is approved or not required."
            >
              <select
                value={draft.registration}
                disabled={busy}
                onChange={(event) => change({ registration: event.target.value })}
              >
                {[...registrations].map(([id, name]) => (
                  <option key={id} value={id}>
                    {name}
                  </option>
                ))}
              </select>
            </Field>
            <Field
              label="Proof"
              description="Where the approval or the answer of the provider is, such as a case number and its date."
            >
              <input
                required={settled(draft.registration)}
                maxLength={120}
                value={draft.registrationReference}
                disabled={busy}
                onChange={(event) => change({ registrationReference: event.target.value })}
              />
            </Field>
            <label className="check">
              <input
                type="checkbox"
                checked={draft.optOutReady}
                disabled={busy}
                onChange={(event) => change({ optOutReady: event.target.checked })}
              />
              <span>
                The opt-out answers are set up and checked
                <small>
                  Advanced Opt-Out is on for the messaging service, in English and French, and YES
                  is not one of the opt-in words.
                </small>
              </span>
            </label>
          </>
        )}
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

function AssignNumber({ line, close }: { line: SmsLine; close: () => void }) {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const users = useQuery({ queryKey: ["users"], queryFn: api.users });
  const [userId, setUserId] = useState("");
  const people = (Array.isArray(users.data?.items) ? users.data.items : []).filter(
    (user) => !user.disabledUtc,
  );
  function save(event: FormEvent) {
    event.preventDefault();
    if (busy || !userId) return;
    void write(() => api.assignSmsLine(line.id, { userId, suspended: false }), close);
  }
  return (
    <Dialog title={"Assign " + line.label} close={close}>
      <State pending={users.isPending} error={users.isError} retry={users.refetch}>
        <form className="stack field-form" onSubmit={save}>
          <Field
            label="Person"
            description="A number has one user, and a user has one number. End the assignment of a simulated number before you give the same person a real one."
          >
            <select
              data-focus
              required
              value={userId}
              disabled={busy}
              onChange={(event) => setUserId(event.target.value)}
            >
              <option value="">Choose a person</option>
              {people.map((user) => (
                <option key={user.id} value={user.id}>
                  {user.email}
                </option>
              ))}
            </select>
          </Field>
          {error && <p role="alert">{error}</p>}
          <div className="actions">
            <button className="primary" type="submit" disabled={busy || !userId}>
              Assign
            </button>
            <button type="button" disabled={busy} onClick={close}>
              Cancel
            </button>
          </div>
        </form>
      </State>
    </Dialog>
  );
}

function NumberCard({
  line,
  open,
}: {
  line: SmsLine;
  open: (dialog: "edit" | "assign" | "end") => void;
}) {
  const { api, write, busy, error } = useWrite();
  const { stamp } = useLocale();
  const { assignment } = line;
  const [status, badge] = statuses.get(line.status) ?? [line.status, "badge"];
  const real = line.provider !== "simulated";
  // The server compares the time again when somebody assigns the number.
  const [now] = useState(Date.now);
  const resting = line.quarantineUntilUtc && Date.parse(line.quarantineUntilUtc) > now;
  return (
    <li className="stack">
      <div className="between">
        <div>
          <div className="sms-name">
            <h3>{line.label}</h3>
            <span className={badge}>{status}</span>
          </div>
          <small>
            {smsProviderName(line.provider)} · {line.maskedNumber}
          </small>
        </div>
        <div className="actions">
          <button aria-label={"Edit " + line.label} disabled={busy} onClick={() => open("edit")}>
            <Pencil aria-hidden />
            Edit
          </button>
          {assignment ? (
            <>
              <button
                disabled={busy}
                aria-label={(assignment.suspended ? "Resume " : "Suspend ") + line.label}
                onClick={() =>
                  void write(() =>
                    api.assignSmsLine(line.id, {
                      userId: assignment.userId,
                      suspended: !assignment.suspended,
                    }),
                  )
                }
              >
                {assignment.suspended ? <Play aria-hidden /> : <Pause aria-hidden />}
                {assignment.suspended ? "Resume" : "Suspend"}
              </button>
              <button
                className="danger"
                aria-label={"End the assignment of " + line.label}
                disabled={busy}
                onClick={() => open("end")}
              >
                <Unlink aria-hidden />
                End assignment
              </button>
            </>
          ) : (
            <button
              aria-label={"Assign " + line.label}
              disabled={busy || line.status !== "active" || !!resting}
              onClick={() => open("assign")}
            >
              <UserPlus aria-hidden />
              Assign
            </button>
          )}
        </div>
      </div>
      <dl className="data">
        <div>
          <dt>Assigned to</dt>
          <dd>
            {assignment
              ? (assignment.email || "A disabled account") +
                (assignment.suspended ? " (suspended)" : "")
              : resting
                ? `Nobody. It rests until ${stamp(line.quarantineUntilUtc!)}.`
                : "Nobody"}
          </dd>
        </div>
        {real && (
          <>
            <div>
              <dt>Registration</dt>
              <dd>
                {registrations.get(line.registration) ?? line.registration}
                {line.registrationReference && ` · ${line.registrationReference}`}
                {line.registrationCheckedUtc && ` · ${stamp(line.registrationCheckedUtc)}`}
              </dd>
            </div>
            <div>
              <dt>Opt-out answers</dt>
              <dd>
                {line.optOutReady
                  ? "Checked" + (line.optOutCheckedUtc ? ` · ${stamp(line.optOutCheckedUtc)}` : "")
                  : "Not checked"}
              </dd>
            </div>
          </>
        )}
        <div>
          <dt>Last message in</dt>
          <dd>{line.lastInboundUtc ? stamp(line.lastInboundUtc) : "Never"}</dd>
        </div>
        <div>
          <dt>Last report</dt>
          <dd>{line.lastStatusUtc ? stamp(line.lastStatusUtc) : "Never"}</dd>
        </div>
      </dl>
      {error && <p role="alert">{error}</p>}
    </li>
  );
}

// The numbers of the installation and who has each one. An admin sees no conversation and no whole number here.
export function SmsLines({ admin }: { admin: SmsAdmin }) {
  const { api, write, busy, error } = useWrite();
  const [dialog, setDialog] = useState<{ kind: "add" | "edit" | "assign" | "end"; id?: string }>();
  const line = admin.lines.find((item) => item.id === dialog?.id);
  const close = () => setDialog(undefined);
  return (
    <section className="panel stack" aria-label="Service numbers">
      <div className="between">
        <div>
          <h2>Service numbers</h2>
          <p>
            Each person who uses text messages has one number of their own. Messages about their
            tasks and events come from it, and never from another number.
          </p>
        </div>
        <button disabled={busy} onClick={() => setDialog({ kind: "add" })}>
          <Plus aria-hidden />
          Add number
        </button>
      </div>
      {admin.lines.length ? (
        <ul className="sms-lines">
          {admin.lines.map((item) => (
            <NumberCard
              key={item.id}
              line={item}
              open={(kind) => setDialog({ kind, id: item.id })}
            />
          ))}
        </ul>
      ) : (
        <p>No number is saved yet.</p>
      )}
      <ContextHint>
        A number that leaves a person rests before somebody else can have it, so that a late answer
        never reaches the wrong one. Buying and releasing numbers happens at the provider, by hand.
      </ContextHint>
      {error && <p role="alert">{error}</p>}
      {dialog?.kind === "add" && <AddNumber simulation={admin.mode !== "live"} close={close} />}
      {line && dialog?.kind === "edit" && <EditNumber key={line.id} line={line} close={close} />}
      {line && dialog?.kind === "assign" && !line.assignment && (
        <AssignNumber key={line.id} line={line} close={close} />
      )}
      {line?.assignment && dialog?.kind === "end" && (
        <Dialog title={"End the assignment of " + line.label} close={close}>
          <div className="stack">
            <p>
              {line.assignment.email || "This person"} can no longer send from this number. Their
              open conversations close, their codes stop working and waiting messages are cancelled.
              The number then rests before you can assign it again.
            </p>
            <div className="actions">
              <button data-focus onClick={close}>
                Cancel
              </button>
              <button
                className="danger"
                disabled={busy}
                onClick={() => {
                  close();
                  void write(() => api.endSmsAssignment(line.id));
                }}
              >
                End assignment
              </button>
            </div>
          </div>
        </Dialog>
      )}
    </section>
  );
}
