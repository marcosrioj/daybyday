import type { components } from "../../platform/openapi";
export type Schema = components["schemas"];

export type Session = Schema["SessionDto"] & { idleMinutes: number };
export type McpGrant = Required<
  Omit<Schema["McpGrantDto"], "remoteEndpoint">
> & {
  remoteEndpoint?: string | null;
};
export type McpGrantRequest = Required<
  Schema["McpGrantConfigureRequestDto"]
> & {
  expiresInDays: number;
};

// The server accepts quoted numeric inputs but emits JSON numbers.
// Date fields with defaults are present as null in the read projection.
export type Item = Required<Schema["TaskItemDto"]> & {
  version: number;
  priority: number;
  kind: "task" | "note" | "event";
  recurrence: "none" | "daily" | "weekly" | "monthly";
};
export type Routine = Schema["RoutineDto"] & {
  version: number;
  kind: "plan" | "weekly" | "review";
};
export type Run = Schema["RunDto"];
export type BackupReport = Omit<
  Schema["BackupReportDto"],
  "hours" | "items"
> & {
  hours: number;
  items: Array<Schema["BackupEntryDto"] & { sizeBytes: number | null }>;
};
