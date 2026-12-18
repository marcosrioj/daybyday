import { useState } from "react";
import { useForm } from "react-hook-form";
import { Save, Trash2 } from "lucide-react";
import { useWrite } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import { Dialog, ContextHint } from "../../shared/ui/controls";
import type { CalendarEvent, CalendarWrite } from "../../shared/types/contracts";
import { eventDraft, eventFields } from "./calendar";

export function EventEditor({ item, close }: { item: CalendarEvent; close: () => void }) {
  const { api, busy, write, error } = useWrite();
  const { zone } = useLocale();
  const [deleting, setDeleting] = useState(false);
  const {
    register,
    handleSubmit,
    setError,
    watch,
    formState: { errors },
  } = useForm({
    defaultValues: eventFields(item, zone),
  });
  const timed = Boolean(watch("start"));
  const readOnly = item.readOnly;
  const save = handleSubmit((fields) => {
    if (readOnly || deleting || busy) return;
    let draft: CalendarWrite;
    try {
      draft = eventDraft(item, fields, zone);
    } catch {
      setError("start", {
        message: "Check the duration and avoid repeated or missing times in this zone.",
      });
      return;
    }
    void write(() => api.saveEvent(draft), close);
  });

  return (
    <Dialog title="Google Calendar event" close={close}>
      <form className="stack" autoComplete="off" onSubmit={save}>
        <ContextHint>
          {readOnly
            ? "This event is read-only in DayByDay."
            : item.recurring
              ? "Changes apply to this occurrence only. Google may notify guests."
              : item.etag
                ? "Changes are saved in Google Calendar. Google may notify guests."
                : "This event will be saved in your primary Google Calendar."}
        </ContextHint>
        <label>
          Title
          <input
            data-focus
            {...register("title", { validate: (value) => !!value.trim() })}
            maxLength={240}
            required
            readOnly={readOnly}
          />
        </label>
        <label>
          Description
          <textarea {...register("description")} rows={4} maxLength={10000} readOnly={readOnly} />
        </label>
        <div className="pair">
          <label>
            Date
            <input type="date" {...register("date")} required readOnly={readOnly} />
          </label>
          <label>
            Optional time
            <input type="time" {...register("start")} readOnly={readOnly} />
          </label>
          <label>
            End date
            <input type="date" {...register("endDate")} readOnly={readOnly} />
          </label>
          {timed && (
            <label>
              End
              <input type="time" {...register("end")} required readOnly={readOnly} />
            </label>
          )}
          {!item.etag && (
            <label>
              Repeat
              <select {...register("recurrence")}>
                <option value="none">Never</option>
                <option value="daily">Daily</option>
                <option value="weekly">Weekly</option>
                <option value="monthly">Monthly</option>
              </select>
            </label>
          )}
        </div>
        <ContextHint>
          {zone} ·{" "}
          {timed
            ? "Leave the end date empty for the same day."
            : "All day. For several days, select the last day as the end date."}
        </ContextHint>
        {Object.keys(errors).length > 0 && (
          <p role="alert">{errors.start?.message || "Review the fields."}</p>
        )}
        {error && <p role="alert">{error}</p>}
        {!readOnly && !deleting && (
          <div className="actions">
            <button type="submit" className="primary" disabled={busy}>
              <Save /> Save to Google Calendar
            </button>
            {item.etag && (
              <button
                type="button"
                className="danger"
                disabled={busy}
                onClick={() => setDeleting(true)}
              >
                <Trash2 /> Delete
              </button>
            )}
          </div>
        )}
        {deleting && (
          <div className="stack">
            <p role="alert">
              Delete this {item.recurring ? "occurrence" : "event"} from Google Calendar?
            </p>
            <div className="actions">
              <button type="button" disabled={busy} onClick={() => setDeleting(false)}>
                Cancel
              </button>
              <button
                type="button"
                className="danger"
                disabled={busy}
                onClick={() => void write(() => api.deleteEvent(item.id, item.etag), close, false)}
              >
                Confirm deletion
              </button>
            </div>
          </div>
        )}
      </form>
    </Dialog>
  );
}
