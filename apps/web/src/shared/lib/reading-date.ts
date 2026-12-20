import { Temporal } from "@js-temporal/polyfill";

// Use local calendar fields throughout. Never reinterpret an instant or a
// numeric reference in a description as the record's actual schedule.
export function dateInputType(value: string) {
  const text = value.trim();
  if (!/^\d{4}-\d{2}-\d{2}(?:[T ]\d{2}:\d{2}(?::[0-5]\d)?)?$/.test(text) || text.startsWith("0000"))
    return null;
  try {
    if (text.length === 10) {
      Temporal.PlainDate.from(text);
      return "date" as const;
    }
    Temporal.PlainDateTime.from(text);
    return "datetime-local" as const;
  } catch {
    return null;
  }
}

export function replaceDateValue(original: string, next: string) {
  const type = dateInputType(original);
  if (!type || type !== dateInputType(next)) return original;
  const text = original.trim();
  if (text.length === 19 && next.length === 16) next += ":00";
  if (text[10] === " ") next = next.replace("T", " ");
  return original.replace(text, next);
}

export function dateRanges(value: string) {
  const dates =
    /\b\d{4}-\d{2}-\d{2}(?:[T ]\d{2}:\d{2}(?::\d{2})?)?\b(?![T:]| \d{2}:|[+-]\d{2}:?\d{2}|\.\d)/g;
  return Array.from(value.matchAll(dates), (match) => ({
    text: match[0],
    start: match.index,
  })).filter(({ text }) => dateInputType(text));
}
