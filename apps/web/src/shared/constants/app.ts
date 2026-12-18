export const appLocale = "en-CA";
export const zones = ["UTC", ...Intl.supportedValuesOf("timeZone")];
export const defaultZone = "America/Vancouver";
export const pages = [
  "today",
  "inbox",
  "tasks",
  "calendar",
  "questions",
  "routines",
  "runs",
  "activity",
  "settings",
] as const;
export type Page = (typeof pages)[number];
