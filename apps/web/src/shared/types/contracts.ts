import type { components } from "../../platform/openapi";
export type Schema = components["schemas"];

export type Session = Schema["SessionDto"] & { idleMinutes: number };
export type McpGrant = Required<Omit<Schema["McpGrantDto"], "remoteEndpoint">> & {
  remoteEndpoint?: string | null;
};
export type McpGrantRequest = Required<Schema["McpGrantConfigureRequestDto"]> & {
  expiresInDays: number;
};

export type TaskList = Schema["GoogleTaskListDto"];
export type TaskRecord = Schema["GoogleTaskDto"];
export type TaskPage = Schema["GoogleTaskPageDto"];
export type Item = TaskRecord & { kind: "task"; listName: string };
export type CalendarRecord = Schema["CalendarEventDto"];
export type CalendarPage = Schema["CalendarPageDto"];
export type CalendarWrite = Required<Schema["CalendarCreateRequestDto"]> & { etag?: string };
export type CalendarEvent = CalendarRecord & { kind: "event" };
export type Entry = Item | CalendarEvent;

export type Routine = Schema["RoutineDto"] & {
  version: number;
  kind: "plan" | "weekly" | "review";
};
export type Run = Schema["RunDto"];
export type BackupReport = Omit<Schema["BackupReportDto"], "hours" | "items"> & {
  hours: number;
  items: Array<Schema["BackupEntryDto"] & { sizeBytes: number | null }>;
};
