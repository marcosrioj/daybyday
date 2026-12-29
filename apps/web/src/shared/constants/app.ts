export const appLocale = "en-CA";
export const zones = ["UTC", ...Intl.supportedValuesOf("timeZone")];
export const defaultZone = "America/Vancouver";
export const pages = [
  "today",
  "calendar",
  "messages",
  "questions",
  "activity",
  "admin",
  "settings",
] as const;
export type Page = (typeof pages)[number];

export const localOrigin = "https://localhost:7443";
