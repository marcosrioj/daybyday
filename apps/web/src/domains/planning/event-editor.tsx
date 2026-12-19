import { EditorFrame } from "./edit-page";
import { ActionIcon } from "../../shared/ui/action-icon";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { CalendarCheck2, CircleCheck, Repeat2, RotateCcw } from "lucide-react";
import { useWrite } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import { ContextHint } from "../../shared/ui/controls";
import { Field, FormSection, SetupProgress } from "../../shared/ui/form-fields";
import type { CalendarEvent, CalendarWrite } from "../../shared/types/contracts";
import { eventDraft, eventFields, type EventFields } from "./calendar";
import { EditorActions, EditorMode, ProviderLink, useDeleteRoute } from "./editor-controls";
import { EventDetails, RepeatOptions, eventLimits } from "./event-options";

function inRange(value: number, { min, max }: { min: number; max: number }) {
  return Number.isInteger(value) && value >= min && value <= max;
}

function requiredFields(fields: EventFields) {
  const {
    title,
    date,
    start,
    end,
    endDate,
    recurrence,
    interval,
    ends,
    count,
    until,
    reminderMode,
    reminders,
  } = fields;
  const steps: Record<string, boolean> = {
    Title: !!title.trim(),
    Date: !!date && (!endDate || endDate >= date),
  };
  if (start) steps["End time"] = !!end && (endDate > date || end > start);
  if (recurrence !== "none") {
    steps.Interval = inRange(interval, eventLimits.interval);
    if (ends === "until") steps["Last date"] = !!until && until >= date;
    if (ends === "count") steps["Number of events"] = inRange(count, eventLimits.count);
  }
  if (reminderMode === "custom") {
    steps.Reminders = reminders.every(
      ({ minutes }) => minutes !== "" && inRange(Number(minutes), eventLimits.minutes),
    );
  }
  return steps;
}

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
  const fields = watch();
  const { date, start, zone: eventZone, location, visibility } = fields;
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

  const description = (
    <Field
      label="Description"
      description="Add notes or an agenda. Calendar guests may see these details."
    >
      <textarea {...register("description")} rows={3} maxLength={10000} readOnly={readOnly} />
    </Field>
  );
  return (
    <EditorFrame item={item} close={close} busy={busy} dirty={isDirty}>
      <form
        aria-label="Google Calendar event"
        className="stack planning-editor portal-form"
        autoComplete="off"
        onSubmit={save}
      >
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
        <div className="edit-columns">
          <FormSection title="Event details">
            <Field
              label="Title"
              description="Name the event as it should appear in Google Calendar."
            >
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
            </Field>
            {errors.title && <p role="alert">{errors.title.message}</p>}
            {item.etag && description}
          </FormSection>
          <FormSection title="Schedule">
            <div className="pair">
              <Field label="Date" description="Choose the first day of the event.">
                <input type="date" {...register("date")} required readOnly={readOnly} />
              </Field>
              <Field
                label="Optional time"
                description="Set the start time or leave it blank for an all-day event."
              >
                <input
                  type="time"
                  {...register("start")}
                  readOnly={readOnly}
                  aria-invalid={!!errors.start}
                />
              </Field>
              <Field
                label="End date"
                description="For a multi-day event, choose its last day. Leave blank for the same day."
              >
                <input type="date" {...register("endDate")} min={date} readOnly={readOnly} />
              </Field>
              {start && (
                <Field label="End" description="Choose a finish time after the start.">
                  <input type="time" {...register("end")} required readOnly={readOnly} />
                </Field>
              )}
              {!item.etag && (
                <Field
                  label="Repeat"
                  description="Choose how often Google Calendar should repeat this event."
                >
                  <select {...register("recurrence")}>
                    <option value="none">Never</option>
                    <option value="daily">Daily</option>
                    <option value="weekly">Weekly</option>
                    <option value="monthly">Monthly</option>
                    <option value="yearly">Yearly</option>
                  </select>
                </Field>
              )}
            </div>
            {errors.start && <p role="alert">{errors.start.message}</p>}
            <ContextHint>
              {eventZone}
              {!start && " · All day"}
            </ContextHint>
            {!item.etag && <RepeatOptions form={form} />}
          </FormSection>
        </div>
        {!item.etag && description}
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
        {readOnly ? (
          <div className="actions">
            <button type="button" onClick={close}>
              Cancel
            </button>
          </div>
        ) : (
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
            {!deleting && <SetupProgress steps={requiredFields(fields)} />}
            <EditorActions
              item={item}
              close={close}
              busy={busy}
              error={error}
              saveLabel="Save to Google Calendar"
              deleting={deleting}
              setDeleting={setDeleting}
              remove={
                item.etag
                  ? () => void write(() => api.deleteEvent(item.id, item.etag), close, false)
                  : undefined
              }
            >
              {item.etag && (
                <ActionIcon
                  label={item.completed ? "Reopen " + target : "Mark " + target + " done"}
                  hint={
                    isDirty ? "Save or discard your edits before changing completion." : undefined
                  }
                  disabled={busy || isDirty}
                  tone={item.completed ? "default" : "success"}
                  onClick={() =>
                    void write(
                      () => api.setEventCompletion(item.id, item.etag, !item.completed),
                      close,
                    )
                  }
                >
                  {item.completed ? (
                    <RotateCcw aria-hidden />
                  ) : item.recurring ? (
                    <CalendarCheck2 aria-hidden />
                  ) : (
                    <CircleCheck aria-hidden />
                  )}
                </ActionIcon>
              )}
            </EditorActions>
          </>
        )}
      </form>
    </EditorFrame>
  );
}
