import { useState, type FormEvent } from "react";
import { RouteLink } from "../../shared/ui/route-link";
import { Eye, Save } from "lucide-react";
import { useWrite } from "../../providers/session";
import type { SmsPhone, SmsPreview, SmsSettings } from "../../shared/types/contracts";
import { Field, FormSection } from "../../shared/ui/form-fields";
import { TimeZoneField } from "../../shared/ui/search-select";
import { leadChoices, leadText } from "./lead";
import { personalNotice } from "./sms-notice";
import { isFullName, ResponsibilityField, SenderField, settingsOf } from "./sms-others";
import { SmsPreviewCard } from "./sms-preview";

// What the account holder receives, and when, and what messages to other people need from them. Offered says whether this
// installation lets them text people who did not agree.
export function SmsChoicesForm({
  phone,
  offered,
  accountId,
}: {
  phone: SmsPhone;
  offered: boolean;
  accountId?: string;
}) {
  const { api, write, busy, error } = useWrite();
  const example = useWrite();
  const saved = settingsOf(phone);
  const [draft, setDraft] = useState(saved);
  const [preview, setPreview] = useState<SmsPreview>();
  const changed = JSON.stringify(draft) !== JSON.stringify(saved);
  const change = (next: Partial<SmsSettings>) => setDraft({ ...draft, ...next });
  function save(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    void write(
      () => api.saveSmsSettings(draft),
      () => setPreview(undefined),
    );
  }
  return (
    <section className="panel stack" aria-label="What you receive">
      <div>
        <h2>What you receive</h2>
        <p>
          You agree to each of these on its own, and can end each one here at any time. STOP to the
          service number ends all of them at once.
        </p>
      </div>
      <form
        className="stack field-form"
        onSubmit={save}
        autoComplete="off"
        data-unsaved={changed || undefined}
      >
        <div className="stack">
          {personalNotice.map(({ id, title, detail }) => (
            <label key={id} className="check">
              <input
                type="checkbox"
                checked={draft[id]}
                disabled={busy || (phone.suppressed && !draft[id])}
                onChange={(event) => change({ [id]: event.target.checked })}
              />
              <span>
                {title}
                <small>{detail}</small>
              </span>
            </label>
          ))}
        </div>
        <FormSection title="What OpenAI may do">
          <p>
            Choose how OpenAI interprets replies and sorts texts separately. Your own replies and
            notes also need “Let me act by replying”.
          </p>
          <RouteLink
            page="settings"
            path={["messages", "ai", accountId ?? "sms"]}
            className="record-link"
          >
            AI for this phone
          </RouteLink>
        </FormSection>
        <FormSection title="When">
          <TimeZoneField
            value={draft.zone}
            disabled={busy}
            onChange={(zone) => change({ zone })}
            description="Reminders and quiet hours follow the clock of this time zone, also when daylight-saving time starts or ends."
          />
          <div className="grid">
            <Field
              label="Remind me"
              description="How long before a task or an event. You can choose another time for each one."
            >
              <select
                value={Number(draft.leadMinutes)}
                disabled={busy}
                onChange={(event) => change({ leadMinutes: Number(event.target.value) })}
              >
                {leadChoices(Number(phone.leadMinutes)).map((minutes) => (
                  <option key={minutes} value={minutes}>
                    {leadText(minutes)}
                  </option>
                ))}
              </select>
            </Field>
            <Field
              label="Time for a date without one"
              description="A task or an event for a whole day counts as if it were at this time."
            >
              <input
                type="time"
                required
                value={draft.dayTime}
                disabled={busy}
                onChange={(event) => change({ dayTime: event.target.value })}
              />
            </Field>
            <Field
              label="Quiet from"
              description="Between these two times DayByDay texts you nothing by itself. A reminder that would come too late afterwards goes out before them or not at all."
            >
              <input
                type="time"
                required
                value={draft.quietFrom}
                disabled={busy}
                onChange={(event) => change({ quietFrom: event.target.value })}
              />
            </Field>
            <Field
              label="Quiet until"
              description="The same time in both fields means no quiet hours."
            >
              <input
                type="time"
                required
                value={draft.quietTo}
                disabled={busy}
                onChange={(event) => change({ quietTo: event.target.value })}
              />
            </Field>
          </div>
          <label className="check">
            <input
              type="checkbox"
              checked={draft.paused}
              disabled={busy}
              onChange={(event) => change({ paused: event.target.checked })}
            />
            <span>
              Pause the texts to my phone
              <small>Your choices stay as they are. STOP still works while they are paused.</small>
            </span>
          </label>
        </FormSection>
        <FormSection title="For messages to other people">
          <SenderField
            value={draft.senderName}
            change={(senderName) => change({ senderName })}
            disabled={busy}
          />
          {(offered || saved.responsibility) && (
            <ResponsibilityField
              checked={draft.responsibility}
              since={phone.responsibleSinceUtc}
              change={(responsibility) => change({ responsibility })}
              disabled={busy || (!offered && !draft.responsibility)}
            />
          )}
        </FormSection>
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          <button
            className="primary"
            type="submit"
            disabled={
              busy || !changed || (!!draft.senderName.trim() && !isFullName(draft.senderName))
            }
          >
            <Save aria-hidden />
            Save choices
          </button>
          <button
            type="button"
            disabled={example.busy || changed}
            onClick={() =>
              void example.write(
                () => api.previewSms({ includeTitle: draft.previews }),
                setPreview,
                false,
              )
            }
          >
            <Eye aria-hidden />
            Show an example
          </button>
        </div>
        {changed && <p role="status">Save your choices to see an example with them.</p>}
      </form>
      {example.error && <p role="alert">{example.error}</p>}
      {preview && <SmsPreviewCard preview={preview} />}
    </section>
  );
}
