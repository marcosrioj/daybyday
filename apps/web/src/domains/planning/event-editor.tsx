import { useState } from "react";
import { useForm } from "react-hook-form";
import { Repeat2 } from "lucide-react";
import { useWrite } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import { Dialog, ContextHint } from "../../shared/ui/controls";
import type { CalendarEvent, CalendarWrite } from "../../shared/types/contracts";
import { eventDraft, eventFields } from "./calendar";
import { EditorActions, EditorMode, ProviderLink, useDeleteRoute } from "./editor-controls";
import { EventDetails, RepeatOptions } from "./event-options";

export function EventEditor({ item, close }: { item: CalendarEvent; close: () => void }) {
  const { api, busy, write, error } = useWrite();
  const { zone } = useLocale();
  const [detailed, setDetailed] = useState(false);
  const [deleting, setDeleting] = useDeleteRoute(item.id);
  const [initial] = useState(() => eventFields(item, zone));
  const form = useForm({ defaultValues: initial });
  const {
    register,
    handleSubmit,
    setError,
    watch,
    formState: { errors, isDirty },
  } = form;
  const [date, start, eventZone, location, visibility] = watch([
    "date",
    "start",
    "zone",
    "location",
    "visibility",
  ]);
  const readOnly = item.readOnly;
  const target = item.recurring ? "this occurrence" : "event";
  const attendeeCount = Number(item.attendeeCount);
  const save = handleSubmit((fields) => {
    if (readOnly || deleting || busy) return;
    let draft: CalendarWrite;
    try {
      draft = eventDraft(item, fields, zone);
    } catch {
      setError(
        "start",
        {
          message: "End after the start. Avoid repeated or missing times in this zone.",
        },
        { shouldFocus: true },
      );
      return;
    }
    void write(() => api.saveEvent(draft), close);
  });

  return (
    <Dialog title="Google Calendar event" close={deleting ? () => setDeleting(false) : close}>
      <form className="stack planning-editor" autoComplete="off" onSubmit={save}>
        <div className="between">
          <EditorMode detailed={detailed} change={setDetailed} />
          {item.completed && <span className="badge green">Completed</span>}
          {item.etag && (
            <ProviderLink href={item.webLink || "https://calendar.google.com/"}>
              Open Google Calendar
            </ProviderLink>
          )}
        </div>
        {item.recurring && (
          <p className="series-hint">
            <Repeat2 aria-hidden />{" "}
            {readOnly
              ? "Recurring event"
              : "Recurring event · Changes affect only this occurrence."}
          </p>
        )}
        {readOnly && <p className="notice">This event is read-only in DayByDay.</p>}
        <label>
          Title
          <input
            data-focus={!deleting || undefined}
            {...register("title", {
              validate: (value) => !!value.trim() || "Enter an event title.",
            })}
            maxLength={240}
            aria-invalid={!!errors.title}
            required
            readOnly={readOnly}
          />
        </label>
        {errors.title && <p role="alert">{errors.title.message}</p>}
        <div className="pair">
          <label>
            Date
            <input type="date" {...register("date")} required readOnly={readOnly} />
          </label>
          <label>
            Optional time
            <input
              type="time"
              {...register("start")}
              readOnly={readOnly}
              aria-invalid={!!errors.start}
            />
          </label>
          <label>
            End date
            <input type="date" {...register("endDate")} min={date} readOnly={readOnly} />
          </label>
          {start && (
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
                <option value="yearly">Yearly</option>
              </select>
            </label>
          )}
        </div>
        {errors.start && <p role="alert">{errors.start.message}</p>}
        <ContextHint>
          {eventZone} ·{" "}
          {start
            ? "Leave the end date empty for the same day."
            : "All day. For several days, choose the last day as the end date."}
        </ContextHint>
        {!item.etag && <RepeatOptions form={form} />}
        <label>
          Description
          <textarea {...register("description")} rows={3} maxLength={10000} readOnly={readOnly} />
        </label>
        {!detailed && location && <ContextHint>{location}</ContextHint>}
        {visibility === "public" && (
          <p className="notice">
            This event is set to public. People with access to the calendar may see the event
            details.
          </p>
        )}
        {detailed && <EventDetails form={form} item={item} />}
        {item.etag && (item.meetingLink || attendeeCount > 0) && (
          <div className="between">
            {attendeeCount > 0 && (
              <ContextHint>
                {item.attendeeCount} {attendeeCount === 1 ? "attendee" : "attendees"}
              </ContextHint>
            )}
            <ProviderLink href={item.meetingLink}>Join Google Meet</ProviderLink>
          </div>
        )}
        {!readOnly && (
          <>
            <ContextHint>
              {item.etag
                ? "Google may notify guests of changes."
                : "This event will be saved in your primary Google Calendar."}
              {item.etag &&
                !deleting &&
                (isDirty
                  ? " Save or discard your edits before changing completion."
                  : " Upcoming excludes completed events.")}
            </ContextHint>
            <EditorActions
              busy={busy}
              error={error}
              saveLabel="Save to Google Calendar"
              deleting={deleting}
              setDeleting={setDeleting}
              confirm={
                item.recurring
                  ? "Delete only this occurrence from Google Calendar?"
                  : "Delete this event from Google Calendar?"
              }
              remove={
                item.etag
                  ? () => void write(() => api.deleteEvent(item.id, item.etag), close, false)
                  : undefined
              }
            >
              {item.etag && (
                <button
                  type="button"
                  disabled={busy || isDirty}
                  onClick={() =>
                    void write(
                      () => api.setEventCompletion(item.id, item.etag, !item.completed),
                      close,
                    )
                  }
                >
                  {item.completed ? "Reopen " + target : "Mark " + target + " done"}
                </button>
              )}
            </EditorActions>
          </>
        )}
      </form>
    </Dialog>
  );
}
