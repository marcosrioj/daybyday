import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { Eye, Save } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import type { SmsPhone, SmsPreview, SmsSettings } from "../../shared/types/contracts";
import { Field, FormSection } from "../../shared/ui/form-fields";
import { TimeZoneField } from "../../shared/ui/search-select";
import { leadChoices, leadText } from "./lead";
import { personalNotice } from "./sms-notice";
import { isFullName, ResponsibilityField, SenderField, settingsOf } from "./sms-others";
import { SmsPreviewCard } from "./sms-preview";

// Who finds out what a text in somebody's own words means. It is a setting and no consent to a message, so it needs no
// record. The words with one meaning work without it.
function ReadingField({
  checked,
  change,
  disabled,
}: {
  checked: boolean;
  change: (value: boolean) => void;
  disabled: boolean;
}) {
  const { api } = useSession();
  const openai = useQuery({ queryKey: ["openai"], queryFn: ({ signal }) => api.openAi(signal) });
  return (
    <>
      <label className="check">
        <input
          type="checkbox"
          checked={checked}
          disabled={disabled}
          onChange={(event) => change(event.target.checked)}
        />
        <span>
          Let OpenAI read the replies
          <small>
            Then you and the people you text can write as you like: “paid it”, “again in two hours”
            or “tell Sam 3 pm works”. OpenAI gets each text with the titles, times, names and last
            messages that it can be about. No phone number goes along. When it is not sure, nothing
            is done and the text waits in Messages.
          </small>
        </span>
      </label>
      {openai.data?.sms.ready === false && (
        <p role="status">
          OpenAI is not set up for text messages on this installation. Until an admin does that,
          only the words DONE, SNOOZE and CONFIRM do something while this is on.
        </p>
      )}
    </>
  );
}

// What the account holder receives, and when, and what messages to other people need from them. Offered says whether this
// installation lets them text people who did not agree.
export function SmsChoicesForm({ phone, offered }: { phone: SmsPhone; offered: boolean }) {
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
        <FormSection title="Replies in your own words">
          <ReadingField
            checked={draft.reading}
            change={(reading) => change({ reading })}
            disabled={busy}
          />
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
