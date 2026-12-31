import { useState, type FormEvent } from "react";
import { Save } from "lucide-react";
import { useWrite } from "../../providers/session";
import type { MessageStatus } from "../../shared/types/contracts";
import { Dialog } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";

export function MessageRetention({ status }: { status: MessageStatus }) {
  const { api, write, busy, error } = useWrite();
  const current = Number(status.unlinkedKeepDays);
  const limit = Number(status.keepDays);
  const [edit, setEdit] = useState<{ previous: number; value: string }>();
  const [confirm, setConfirm] = useState(false);
  const value = edit?.value ?? String(current);
  const days = Number(value);
  const stale = !!edit && edit.previous !== current;
  const valid = Number.isInteger(days) && days >= 1 && days <= limit;
  const disabled = busy || stale || days === current || !valid;

  function save() {
    if (disabled) return;
    setConfirm(false);
    void write(
      () => api.saveMessageRetention({ days, previousDays: current }),
      () => setEdit(undefined),
    );
  }
  function submit(event: FormEvent) {
    event.preventDefault();
    if (days < current) setConfirm(true);
    else save();
  }
  return (
    <section className="panel stack" aria-label="Unlinked messages">
      <div>
        <h2>Unlinked messages</h2>
        <p>
          After AI sorts an incoming email or text, DayByDay deletes its saved copy after this many
          days unless you link the conversation to a task or event. This includes suggestions
          awaiting review. Your mailbox keeps its email.
        </p>
      </div>
      <form className="stack field-form" onSubmit={submit}>
        <Field
          label="Days to keep unlinked messages"
          description={`Choose 1 to ${limit} days. The default is 7.`}
        >
          <input
            type="number"
            min={1}
            max={limit}
            required
            value={value}
            disabled={busy}
            onChange={(event) =>
              setEdit({ previous: edit?.previous ?? current, value: event.target.value })
            }
          />
        </Field>
        {stale && <p role="alert">This setting changed elsewhere. The saved value is {current}.</p>}
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          <button type="submit" className="primary" disabled={disabled}>
            <Save />
            Save retention
          </button>
          {edit && (
            <button type="button" disabled={busy} onClick={() => setEdit(undefined)}>
              Discard changes
            </button>
          )}
        </div>
      </form>
      {confirm && (
        <Dialog title="Shorten message retention" close={() => setConfirm(false)}>
          <p>
            This also applies to saved messages. The next cleanup will permanently delete unlinked
            copies sorted by AI at least {days} {days === 1 ? "day" : "days"} ago.
          </p>
          <div className="actions">
            <button type="button" className="danger" disabled={disabled} onClick={save}>
              Shorten retention
            </button>
            <button type="button" data-focus onClick={() => setConfirm(false)}>
              Cancel
            </button>
          </div>
        </Dialog>
      )}
    </section>
  );
}
