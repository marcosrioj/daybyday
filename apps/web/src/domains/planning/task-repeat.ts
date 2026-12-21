import { Temporal } from "@js-temporal/polyfill";

// The part of RFC 5545 that the task form can write. The server accepts more (ordinal weekdays, month days and
// months), and a rule outside this form is kept as it is until the person chooses another schedule.
export type RepeatFrequency = "none" | "daily" | "weekly" | "monthly" | "yearly";
export type RepeatDraft = {
  frequency: RepeatFrequency;
  interval: number;
  days: string[];
  ends: "never" | "until" | "count";
  count: number;
  until: string;
};

export const repeatLimits = {
  interval: { min: 1, max: 99 },
  count: { min: 1, max: 999 },
};
export const maxReminders = 10;
export const weekdayCodes = ["MO", "TU", "WE", "TH", "FR", "SA", "SU"];
const frequencies = ["daily", "weekly", "monthly", "yearly"] as const;

export const noRepeat: RepeatDraft = {
  frequency: "none",
  interval: 1,
  days: [],
  ends: "never",
  count: 2,
  until: "",
};

function integer(text: string, min: number, max: number) {
  if (!/^\d{1,4}$/.test(text)) return null;
  const value = Number(text);
  return value >= min && value <= max ? value : null;
}

// Reads a stored rule into the form. A rule the form cannot show returns "custom".
export function parseRepeat(rule: string | null | undefined): RepeatDraft | "custom" {
  if (!rule) return noRepeat;
  const body = rule.trim().replace(/^RRULE:/i, "");
  const draft: RepeatDraft = { ...noRepeat, days: [] };
  const seen = new Set<string>();
  for (const part of body.split(";").filter(Boolean)) {
    const [rawName, value, ...rest] = part.split("=");
    const name = rawName.toUpperCase();
    if (value === undefined || rest.length || seen.has(name)) return "custom";
    seen.add(name);
    if (name === "FREQ") {
      const frequency = value.toLowerCase();
      if (!frequencies.some((item) => item === frequency)) return "custom";
      draft.frequency = frequency as RepeatFrequency;
    } else if (name === "INTERVAL") {
      const interval = integer(value, repeatLimits.interval.min, repeatLimits.interval.max);
      if (interval === null) return "custom";
      draft.interval = interval;
    } else if (name === "COUNT") {
      const count = integer(value, repeatLimits.count.min, repeatLimits.count.max);
      if (count === null) return "custom";
      draft.ends = "count";
      draft.count = count;
    } else if (name === "UNTIL") {
      if (!/^\d{8}$/.test(value)) return "custom";
      draft.ends = "until";
      draft.until = `${value.slice(0, 4)}-${value.slice(4, 6)}-${value.slice(6)}`;
    } else if (name === "BYDAY") {
      const days = value.toUpperCase().split(",");
      if (days.some((day) => !weekdayCodes.includes(day))) return "custom";
      draft.days = weekdayCodes.filter((day) => days.includes(day));
    } else {
      return "custom";
    }
  }
  if (seen.has("COUNT") && seen.has("UNTIL")) return "custom";
  if (draft.frequency === "none" || (draft.days.length && draft.frequency !== "weekly")) {
    return "custom";
  }
  return draft;
}

// Writes the form as a rule, or null when the task does not repeat.
export function buildRepeat(draft: RepeatDraft): string | null {
  if (draft.frequency === "none") return null;
  const parts = ["FREQ=" + draft.frequency.toUpperCase()];
  if (draft.interval > 1) parts.push("INTERVAL=" + draft.interval);
  if (draft.frequency === "weekly" && draft.days.length) {
    parts.push("BYDAY=" + weekdayCodes.filter((day) => draft.days.includes(day)).join(","));
  }
  if (draft.ends === "count") parts.push("COUNT=" + draft.count);
  if (draft.ends === "until" && draft.until) parts.push("UNTIL=" + draft.until.replaceAll("-", ""));
  return "RRULE:" + parts.join(";");
}

export function sameRepeat(left: RepeatDraft | "custom", right: RepeatDraft | "custom") {
  if (left === "custom" || right === "custom") return left === right;
  return buildRepeat(left) === buildRepeat(right);
}

const unit = { daily: "day", weekly: "week", monthly: "month", yearly: "year" } as const;
const dayNames = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

// Plain words for a stored rule.
export function describeRepeat(rule: string | null | undefined): string {
  const draft = parseRepeat(rule);
  if (draft === "custom") return "Repeats on a custom schedule";
  if (draft.frequency === "none") return "Does not repeat";
  const name = unit[draft.frequency];
  let text =
    draft.interval > 1 ? `Repeats every ${draft.interval} ${name}s` : `Repeats every ${name}`;
  if (draft.days.length) {
    text += " on " + draft.days.map((day) => dayNames[weekdayCodes.indexOf(day)]).join(", ");
  }
  if (draft.ends === "count") text += `, ${draft.count} time${draft.count === 1 ? "" : "s"} in all`;
  if (draft.ends === "until") text += ` until ${draft.until}`;
  return text;
}

// A problem that stops the form from saving, or an empty string.
export function repeatProblem(
  draft: RepeatDraft | "custom",
  task: { date: string; deadline: string; subtask: boolean },
): string {
  if (draft === "custom" || draft.frequency === "none") return "";
  if (!task.date) return "A repeating task needs a scheduled date.";
  if (task.deadline) return "A repeating task cannot have a deadline.";
  if (task.subtask) return "A subtask cannot repeat.";
  if (draft.ends === "until" && draft.until && draft.until < task.date) {
    return "The last date comes before the scheduled date.";
  }
  if (draft.ends === "until" && !draft.until) return "Choose the last date.";
  return "";
}

// ---- reminders ----

// A reminder is one instant. The form shows it as a local time in the chosen zone.
export function reminderInput(atUtc: string, zone: string): string {
  return Temporal.Instant.from(atUtc)
    .toZonedDateTimeISO(zone)
    .toPlainDateTime()
    .toString({ smallestUnit: "minute" });
}

export function reminderInstant(local: string, zone: string): string | null {
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(local)) return null;
  try {
    return Temporal.PlainDateTime.from(local).toZonedDateTime(zone).toInstant().toString();
  } catch {
    return null;
  }
}

// The reminders to send: valid, distinct and in order.
export function reminderInstants(inputs: string[], zone: string): string[] {
  const instants = inputs.flatMap((local) => {
    const instant = reminderInstant(local, zone);
    return instant ? [instant] : [];
  });
  return [...new Set(instants)].sort();
}
