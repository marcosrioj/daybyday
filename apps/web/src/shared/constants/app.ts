export const localInterface =
  typeof location !== "undefined" &&
  ["localhost", "127.0.0.1", "[::1]"].includes(location.hostname);
export const appLocale = "en-CA";
export const zones = ["UTC", ...Intl.supportedValuesOf("timeZone")];
export const defaultZone = "America/Vancouver";
export const pages = [
  "today",
  "inbox",
  "tasks",
  "calendar",
  "routines",
  "runs",
  "settings",
] as const;
export type Page = (typeof pages)[number];
