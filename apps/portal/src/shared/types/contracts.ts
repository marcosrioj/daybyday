import type { components } from "../../platform/openapi";
export type Schema = components["schemas"];

// Session and profile use anonymous, protocol-specific replies in the host.
export type Session = {
  initialized: boolean;
  unlocked: boolean;
  csrf: string;
  idleMinutes: number;
};
export type Muse = { enabled: boolean; expiresUtc: string | null };

// The server accepts quoted numeric inputs but emits JSON numbers.
// Date fields with defaults are present as null in the read projection.
export type Item = Required<Schema["TaskItemDto"]> & {
  version: number;
  priority: number;
  kind: "task" | "note" | "event";
  recurrence: "none" | "daily" | "weekly" | "monthly";
};
export type Routine = Schema["Routine"] & {
  version: number;
  kind: "plan" | "weekly" | "review";
};
export type Run = Schema["Run"];
export type BackupReport = Omit<Schema["BackupReport"], "hours" | "items"> & {
  hours: number;
  items: Array<Schema["BackupEntry"] & { sizeBytes: number | null }>;
};
