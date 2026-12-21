import { Plus, X } from "lucide-react";
import { Controller, useFieldArray, type UseFormReturn } from "react-hook-form";
import { ContextHint, IconButton } from "../../shared/ui/controls";
import { Field, FormSection } from "../../shared/ui/form-fields";
import { TimeZoneField } from "../../shared/ui/search-select";
import type { CalendarEvent } from "../../shared/types/contracts";
import { parseGuests, weekday, weekdays, type EventFields } from "./calendar";

const dayNames = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
export const eventLimits = {
  interval: { min: 1, max: 99 },
  count: { min: 2, max: 999 },
  minutes: { min: 0, max: 40320 },
};
const frequencies = { daily: "days", weekly: "weeks", monthly: "months", yearly: "years" };
const colours = [
  "Lavender",
  "Sage",
  "Grape",
  "Flamingo",
  "Banana",
  "Tangerine",
  "Peacock",
  "Graphite",
  "Blueberry",
  "Basil",
  "Tomato",
];

type EventForm = UseFormReturn<EventFields>;

export function RepeatOptions({ form }: { form: EventForm }) {
  const { register, watch, setValue } = form;
  const [date, repeat, days, ends] = watch(["date", "recurrence", "days", "ends"]);
  if (repeat === "none") return null;
  const first = date && date.length === 10 && weekday(date);
  const unit = frequencies[repeat as keyof typeof frequencies];
  return (
    <fieldset className="repeat-options">
      <legend>Repeat schedule</legend>
      {repeat === "weekly" && (
        <div className="repeat-days" role="group" aria-label="Weekdays">
          {weekdays.map((day, index) => {
            const included = days.includes(day);
            return (
              <button
                key={day}
                type="button"
                aria-label={dayNames[index]}
                aria-pressed={day === first || included}
                disabled={day === first}
                onClick={() =>
                  setValue(
                    "days",
                    included ? days.filter((value) => value !== day) : [...days, day],
                  )
                }
              >
                {dayNames[index].slice(0, 3)}
              </button>
            );
          })}
        </div>
      )}
      <div className="pair">
        <Field
          label={"Interval (" + unit + ")"}
          description={"Set the number of " + unit + " between repeats."}
        >
          <input
            type="number"
            {...eventLimits.interval}
            required
            {...register("interval", { valueAsNumber: true })}
          />
        </Field>
        <Field
          label="Series ends"
          description="Stop repeating on a date or after a specific number of events."
        >
          <select {...register("ends")}>
            <option value="never">Never</option>
            <option value="until">On date</option>
            <option value="count">After a number of events</option>
          </select>
        </Field>
        {ends === "until" && (
          <Field
            label="Last date (inclusive)"
            description="Allow occurrences through this date, including the date itself."
          >
            <input type="date" min={date} required {...register("until")} />
          </Field>
        )}
        {ends === "count" && (
          <Field
            label="Number of events"
            description="Count the first event as part of the series."
          >
            <input
              type="number"
              {...eventLimits.count}
              required
              {...register("count", { valueAsNumber: true })}
            />
          </Field>
        )}
      </div>
      <ContextHint>
        {repeat === "weekly" && "The start day is always included. "}
        Edit or delete one occurrence here.
      </ContextHint>
    </fieldset>
  );
}

function Reminders({ form, readOnly }: { form: EventForm; readOnly: boolean }) {
  const { control, register, watch } = form;
  const { fields, append, remove } = useFieldArray({ control, name: "reminders" });
  const mode = watch("reminderMode");
  return (
    <>
      <Field
        label="Reminders"
        description="Use the calendar defaults, turn reminders off or set up to five alerts."
      >
        <select {...register("reminderMode")}>
          <option value="default">Calendar default</option>
          <option value="none">None</option>
          <option value="custom">Custom</option>
        </select>
      </Field>
      {mode === "custom" && (
        <>
          {fields.map((field, index) => (
            <div className="reminder-controls" key={field.id}>
              <Field label="Delivery" description="Choose how Google Calendar sends this reminder.">
                <select {...register(`reminders.${index}.method`)}>
                  <option value="popup">Notification</option>
                  <option value="email">Email</option>
                </select>
              </Field>
              <Field
                label="Minutes before"
                description="Enter 0 for the start time or up to 40,320 minutes before it."
              >
                <input
                  type="number"
                  {...eventLimits.minutes}
                  required
                  {...register(`reminders.${index}.minutes`, { valueAsNumber: true })}
                />
              </Field>
              {!readOnly && fields.length > 1 && (
                <IconButton label={"Remove reminder " + (index + 1)} onClick={() => remove(index)}>
                  <X aria-hidden />
                </IconButton>
              )}
            </div>
          ))}
          {!readOnly && fields.length < 5 && (
            <button
              type="button"
              className="inline-link"
              onClick={() => append({ method: "popup", minutes: 30 })}
            >
              <Plus aria-hidden /> Add reminder
            </button>
          )}
        </>
      )}
    </>
  );
}

export function EventDetails({ form, item }: { form: EventForm; item: CalendarEvent }) {
  const { register, watch } = form;
  const guests = parseGuests(watch("guests"));

  return (
    <fieldset className="editor-details edit-columns" disabled={item.readOnly}>
      <FormSection title="Calendar settings">
        <Field label="Location" description="Enter a meeting place or address for guests.">
          <input maxLength={1024} {...register("location")} />
        </Field>
        <Field
          label="Guests"
          description="Enter email addresses separated by commas or lines. DayByDay saves them with the event and does not send an invitation."
        >
          <textarea rows={3} {...register("guests")} readOnly={item.readOnly} spellCheck={false} />
        </Field>
        {guests.problem && <p role="alert">{guests.problem}</p>}
        <div className="pair">
          <Controller
            control={form.control}
            name="zone"
            render={({ field }) => (
              <TimeZoneField
                value={field.value}
                onChange={field.onChange}
                disabled={item.readOnly}
                description="Changing the time zone keeps the clock times shown above."
              />
            )}
          />
          <Field
            label="Show as"
            description="Choose whether this event blocks time on your calendar."
          >
            <select {...register("transparency")}>
              <option value="opaque">Busy</option>
              <option value="transparent">Free</option>
            </select>
          </Field>
          <Field label="Visibility" description="Choose who can see details on a shared calendar.">
            <select {...register("visibility")} disabled={item.recurring}>
              <option value="default">Calendar default</option>
              <option value="private">Private</option>
              <option value="public">Public</option>
              {item.visibility === "confidential" && (
                <option value="confidential">Confidential</option>
              )}
            </select>
          </Field>
          <Field
            label="Colour"
            description="Choose a colour for this event or use the calendar default."
          >
            <select {...register("colorId")}>
              <option value="default">Calendar default</option>
              {colours.map((name, index) => (
                <option value={index + 1} key={name}>
                  {name}
                </option>
              ))}
            </select>
          </Field>
        </div>
        {item.recurring && <ContextHint>Visibility applies to the whole series.</ContextHint>}
      </FormSection>
      <FormSection title="Notifications">
        <Reminders form={form} readOnly={item.readOnly} />
      </FormSection>
    </fieldset>
  );
}
