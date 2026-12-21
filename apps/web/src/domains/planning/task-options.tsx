import { Plus, X } from "lucide-react";
import { ContextHint, IconButton } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import {
  maxReminders,
  noRepeat,
  repeatLimits,
  weekdayCodes,
  type RepeatDraft,
  type RepeatFrequency,
} from "./task-repeat";

const dayNames = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
const units = { daily: "days", weekly: "weeks", monthly: "months", yearly: "years" } as const;

type RepeatProps = {
  value: RepeatDraft | "custom";
  onChange: (next: RepeatDraft | "custom") => void;
  rule: string | null | undefined;
  date: string;
  readOnly: boolean;
  problem: string;
};

// Repeat rule of a task. A rule the form cannot show stays as it is until another schedule is chosen.
export function TaskRepeatFields({ value, onChange, rule, date, readOnly, problem }: RepeatProps) {
  const draft = value === "custom" ? null : value;
  const change = (next: Partial<RepeatDraft>) => draft && onChange({ ...draft, ...next });
  const unit = draft && draft.frequency !== "none" ? units[draft.frequency] : "";
  return (
    <>
      <Field
        label="Repeat"
        description="Open the next task when this one is completed. A repeating task needs a scheduled date and no deadline."
      >
        <select
          name="repeat"
          disabled={readOnly}
          value={draft ? draft.frequency : "custom"}
          onChange={(event) => {
            const frequency = event.target.value;
            if (frequency === "custom") return;
            onChange(
              frequency === "none"
                ? noRepeat
                : { ...(draft ?? noRepeat), frequency: frequency as RepeatFrequency, days: [] },
            );
          }}
        >
          <option value="none">Does not repeat</option>
          <option value="daily">Daily</option>
          <option value="weekly">Weekly</option>
          <option value="monthly">Monthly</option>
          <option value="yearly">Yearly</option>
          {!draft && <option value="custom">Keep the current custom schedule</option>}
        </select>
      </Field>
      {!draft && (
        <ContextHint>
          This task repeats on a schedule the form cannot show ({rule}). Pick another option to
          replace it.
        </ContextHint>
      )}
      {draft && draft.frequency !== "none" && (
        <fieldset className="repeat-options" disabled={readOnly}>
          <legend>Repeat schedule</legend>
          {draft.frequency === "weekly" && (
            <div className="repeat-days" role="group" aria-label="Weekdays">
              {weekdayCodes.map((code, index) => (
                <button
                  key={code}
                  type="button"
                  aria-label={dayNames[index]}
                  aria-pressed={draft.days.includes(code)}
                  onClick={() =>
                    change({
                      days: draft.days.includes(code)
                        ? draft.days.filter((day) => day !== code)
                        : [...draft.days, code],
                    })
                  }
                >
                  {dayNames[index].slice(0, 3)}
                </button>
              ))}
            </div>
          )}
          <div className="pair">
            <Field
              label={"Interval (" + unit + ")"}
              description={"Set the number of " + unit + " between repeats."}
            >
              <input
                type="number"
                {...repeatLimits.interval}
                required
                value={draft.interval}
                onChange={(event) => change({ interval: Number(event.target.value) })}
              />
            </Field>
            <Field
              label="Repeat ends"
              description="Stop repeating on a date or after a number of tasks."
            >
              <select
                value={draft.ends}
                onChange={(event) => change({ ends: event.target.value as RepeatDraft["ends"] })}
              >
                <option value="never">Never</option>
                <option value="until">On date</option>
                <option value="count">After a number of tasks</option>
              </select>
            </Field>
            {draft.ends === "until" && (
              <Field
                label="Last date (inclusive)"
                description="Allow dates through this day, including the day itself."
              >
                <input
                  type="date"
                  min={date}
                  required
                  value={draft.until}
                  onChange={(event) => change({ until: event.target.value })}
                />
              </Field>
            )}
            {draft.ends === "count" && (
              <Field
                label="Number of tasks"
                description="Count this task as the first of the series."
              >
                <input
                  type="number"
                  {...repeatLimits.count}
                  required
                  value={draft.count}
                  onChange={(event) => change({ count: Number(event.target.value) })}
                />
              </Field>
            )}
          </div>
          <ContextHint>
            {draft.frequency === "weekly" && !draft.days.length
              ? "With no weekday chosen, the task repeats on the weekday of its scheduled date. "
              : ""}
            Completing a task opens the next one on its date.
          </ContextHint>
        </fieldset>
      )}
      {problem && <p role="alert">{problem}</p>}
    </>
  );
}

type ReminderProps = {
  value: string[];
  onChange: (next: string[]) => void;
  suggestion: string;
  readOnly: boolean;
};

// Reminders of a task, each one a local date and time in the display time zone.
export function TaskReminderFields({ value, onChange, suggestion, readOnly }: ReminderProps) {
  return (
    <fieldset className="repeat-options" disabled={readOnly}>
      <legend>Reminders</legend>
      {value.map((reminder, index) => (
        <div className="reminder-controls" key={index}>
          <Field
            label={"Reminder " + (index + 1)}
            description="Choose the date and time in your display time zone."
          >
            <input
              type="datetime-local"
              value={reminder}
              required
              onChange={(event) =>
                onChange(value.map((item, at) => (at === index ? event.target.value : item)))
              }
            />
          </Field>
          <IconButton
            label={"Remove reminder " + (index + 1)}
            onClick={() => onChange(value.filter((_, at) => at !== index))}
          >
            <X aria-hidden />
          </IconButton>
        </div>
      ))}
      {value.length < maxReminders && (
        <button
          type="button"
          className="inline-link"
          onClick={() => onChange([...value, suggestion])}
        >
          <Plus aria-hidden /> Add reminder
        </button>
      )}
      <ContextHint>
        {value.length
          ? `${value.length} of ${maxReminders} reminders set.`
          : `Add up to ${maxReminders} reminders for this task.`}
      </ContextHint>
    </fieldset>
  );
}
