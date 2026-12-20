export const appLocale = "en-CA";
export const zones = ["UTC", ...Intl.supportedValuesOf("timeZone")];
export const defaultZone = "America/Vancouver";
export const pages = [
  "today",
  "inbox",
  "tasks",
  "calendar",
  "questions",
  "tags",
  "activity",
  "settings",
] as const;
export type Page = (typeof pages)[number];

export const localOrigin = "https://localhost:7443";
export const onHost = () => location.hostname === "localhost" || location.hostname === "127.0.0.1";
