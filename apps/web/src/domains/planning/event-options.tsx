import { Plus, X } from "lucide-react";
import { useFieldArray, type UseFormReturn } from "react-hook-form";
import { zones } from "../../shared/constants/app";
import { ContextHint, IconButton } from "../../shared/ui/controls";
import type { CalendarEvent } from "../../shared/types/contracts";
import { weekday, weekdays, type EventFields } from "./calendar";

const dayNames = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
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
        <label>
          Interval ({unit})
          <input
            type="number"
            min="1"
            max="99"
            required
            {...register("interval", { valueAsNumber: true })}
          />
        </label>
        <label>
          Series ends
          <select {...register("ends")}>
            <option value="never">Never</option>
            <option value="until">On date</option>
            <option value="count">After a number of events</option>
          </select>
        </label>
        {ends === "until" && (
          <label>
            Last date (inclusive)
            <input type="date" min={date} required {...register("until")} />
          </label>
        )}
        {ends === "count" && (
          <label>
            Number of events
            <input
              type="number"
              min="2"
              max="999"
              required
              {...register("count", { valueAsNumber: true })}
            />
          </label>
        )}
      </div>
      <ContextHint>
        {repeat === "weekly" && "The start day is always included. "}
        Edit or delete one occurrence here. Manage the entire series in Google Calendar.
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
      <label>
        Reminders
        <select {...register("reminderMode")}>
          <option value="default">Calendar default</option>
          <option value="none">None</option>
          <option value="custom">Custom</option>
        </select>
      </label>
      {mode === "custom" && (
        <>
          {fields.map((field, index) => (
            <div className="reminder-controls" key={field.id}>
              <label>
                Delivery
                <select {...register(`reminders.${index}.method`)}>
                  <option value="popup">Notification</option>
                  <option value="email">Email</option>
                </select>
              </label>
              <label>
                Minutes before
                <input
                  type="number"
                  min="0"
                  max="40320"
                  required
                  {...register(`reminders.${index}.minutes`, { valueAsNumber: true })}
                />
              </label>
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
  const { register } = form;
  const zone = form.formState.defaultValues?.zone;
  return (
    <fieldset className="editor-details" disabled={item.readOnly}>
      <label>
        Location
        <input maxLength={1024} {...register("location")} />
      </label>
      <div className="pair">
        <label>
          Time zone
          <select {...register("zone")}>
            {zone && !zones.includes(zone) && <option>{zone}</option>}
            {zones.map((value) => (
              <option key={value}>{value}</option>
            ))}
          </select>
        </label>
        <label>
          Show as
          <select {...register("transparency")}>
            <option value="opaque">Busy</option>
            <option value="transparent">Free</option>
          </select>
        </label>
        <label>
          Visibility
          <select {...register("visibility")} disabled={item.recurring}>
            <option value="default">Calendar default</option>
            <option value="private">Private</option>
            <option value="public">Public</option>
            {item.visibility === "confidential" && (
              <option value="confidential">Confidential</option>
            )}
          </select>
        </label>
        <label>
          Colour
          <select {...register("colorId")}>
            <option value="default">Calendar default</option>
            {colours.map((name, index) => (
              <option value={index + 1} key={name}>
                {name}
              </option>
            ))}
          </select>
        </label>
      </div>
      <ContextHint>
        Changing the time zone keeps the clock times shown above.
        {item.recurring && " Visibility applies to the whole series. Change it in Google Calendar."}
      </ContextHint>
      <Reminders form={form} readOnly={item.readOnly} />
    </fieldset>
  );
}
