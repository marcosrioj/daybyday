import { useState, type FormEvent } from "react";
import { CalendarClock, Save } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import type { Routine } from "../../shared/types/contracts";
import { Dialog } from "../../shared/ui/controls";
import { ActionBar, Field, FormSection, SetupProgress } from "../../shared/ui/form-fields";
import { TimeZoneField } from "../../shared/ui/search-select";

type ScheduleEditorProps = {
  routine: Routine;
  duplicate: boolean;
  purpose: string;
  close: () => void;
};

export function ScheduleEditor({ routine, purpose, close, duplicate }: ScheduleEditorProps) {
  const { intl } = useLocale();
  const { api, write, error, busy } = useWrite();
  const [draft, setDraft] = useState(() =>
    duplicate
      ? {
          ...routine,
          id: crypto.randomUUID(),
          name: routine.name.slice(0, 72) + " (2)",
          version: 0,
          paused: true,
        }
      : routine,
  );
  const [preview, setPreview] = useState<string[]>([]);
  const [pattern, setPattern] = useState("manual");
  const [at, setAt] = useState("08:00");

  function update(cron: string, zone = draft.zone) {
    setDraft({ ...draft, cron, zone });
    setPreview([]);
  }

  function compose(time: string, repeat: string) {
    setAt(time);
    setPattern(repeat);
    setPreview([]);
    if (repeat === "manual" || !time) return;
    const [hour, minute] = time.split(":").map(Number);
    update(`${minute} ${hour} * * ${repeat}`);
  }

  function previewSchedule() {
    void write(() => api.preview(draft.cron, draft.zone), setPreview, false);
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    void write(() => api.saveRoutine(draft), close);
  }

  return (
    <Dialog title="Schedule routine" close={close}>
      <form className="stack portal-form" autoComplete="off" onSubmit={submit}>
        <fieldset className="stack" disabled={busy}>
          <FormSection title="Routine details" description={purpose}>
            <Field label="Name" description="Use a short name to identify this routine in Runs.">
              <input
                value={draft.name}
                maxLength={80}
                required
                data-focus
                onChange={(event) => setDraft({ ...draft, name: event.target.value })}
              />
            </Field>
          </FormSection>
          <FormSection title="Schedule">
            <div className="pair">
              <Field
                label="Repeat"
                description="Choose a repeat pattern or enter a custom cron schedule."
              >
                <select value={pattern} onChange={(event) => compose(at, event.target.value)}>
                  <option value="manual">Advanced cron</option>
                  <option value="*">Daily</option>
                  <option value="1-5">Monday to Friday</option>
                  <option value="1">Mondays</option>
                  <option value="0">Sundays</option>
                </select>
              </Field>
              {pattern === "manual" ? (
                <Field
                  label="Cron"
                  description="Enter the minute, hour, day of month, month and day of week in that order."
                >
                  <input
                    value={draft.cron}
                    maxLength={128}
                    required
                    onChange={(event) => update(event.target.value)}
                  />
                </Field>
              ) : (
                <Field label="Time" description="Choose the local time to run this routine.">
                  <input
                    type="time"
                    required
                    value={at}
                    onChange={(event) => compose(event.target.value, pattern)}
                  />
                </Field>
              )}
            </div>

            <TimeZoneField
              value={draft.zone}
              description="The schedule uses local time in this zone, including daylight saving changes."
              disabled={busy}
              onChange={(zone) => update(draft.cron, zone)}
            />
          </FormSection>
        </fieldset>
        <button
          type="button"
          onClick={previewSchedule}
          disabled={busy || (pattern === "manual" ? !draft.cron.trim() : !at)}
        >
          <CalendarClock aria-hidden="true" />
          Preview next five times
        </button>
        {preview.length > 0 && (
          <ol className="steps" aria-label="Next scheduled times" aria-live="polite">
            {preview.map((iso) => (
              <li key={iso}>
                <time dateTime={iso}>
                  {intl.formatDate(iso, {
                    timeZone: draft.zone,
                    dateStyle: "medium",
                    timeStyle: "long",
                  })}
                </time>
              </li>
            ))}
          </ol>
        )}
        {error && <p role="alert">{error}</p>}
        <SetupProgress
          steps={{
            Name: !!draft.name.trim(),
            Schedule: pattern === "manual" ? !!draft.cron.trim() : !!at,
            "Time zone": !!draft.zone,
          }}
        />
        <ActionBar>
          <button className="primary" disabled={busy}>
            <Save aria-hidden="true" />
            Save
          </button>
          <button type="button" onClick={close}>
            Cancel
          </button>
        </ActionBar>
      </form>
    </Dialog>
  );
}
