import type { components } from "../../platform/openapi";
export type Schema = components["schemas"];

export type Session = Schema["SessionDto"];
export type GoogleClient = Schema["GoogleClientRequestDto"];
export type McpAccess = Schema["McpAccessDto"];
export type McpRequest = Schema["McpAccessRequestDto"];
export type Backup = Schema["BackupDto"];
export type BackupPage = Schema["BackupPageDto"];
export type Activity = Schema["ActivityDto"];
export type ActivityPage = Schema["ActivityPageDto"];
export type MailStatus = Schema["MailStatusDto"];
export type MailNotification = Schema["MailNotificationDto"];
export type MailSettings = Schema["MailSettingsRequestDto"];
export type MailFailure = Schema["MailFailureDto"];
export type OpenAiStatus = Schema["OpenAiStatusDto"];
export type OpenAiModel = Schema["OpenAiModelDto"];
export type OpenAiSettings = Schema["OpenAiSettingsRequestDto"];
export type OpenAiKey = Schema["OpenAiKeyRequestDto"];
export type ActivityAppend = Schema["ActivityAppendRequestDto"];
export type ActivityFilters = {
  offset: number;
  limit: number;
  action?: string;
  source?: string;
  status?: string;
  interactionId?: string;
  target?: string;
  // Matches the log text on the server. It travels in a header, never in the URL.
  search?: string;
  changesOnly?: boolean;
};

export type QuestionDraft = Schema["QuestionCreateRequestDto"];
export type Question = Schema["QuestionDto"];
export type QuestionPage = Schema["QuestionPageDto"];
export type QuestionTagPage = Schema["QuestionTagPageDto"];
export type TagDetails = Schema["QuestionTagDetailDto"];
type PageFilters = { offset: number; limit: number; search?: string };
export type TagFilters = PageFilters & { sort?: "name" | "count" };
export type QuestionFilters = PageFilters & {
  tag?: string;
  tagId?: string;
  unanswered?: boolean;
  sort?: "updated" | "name" | "unanswered";
  // UTC instants: updatedFrom is included and updatedBefore is not.
  updatedFrom?: string;
  updatedBefore?: string;
};

export type TaskList = Schema["GoogleTaskListDto"];
export type TaskRecord = Schema["GoogleTaskDto"];
export type TaskPage = Schema["GoogleTaskPageDto"];
export type Item = TaskRecord & { kind: "task"; listName: string };
export type CalendarRecord = Schema["CalendarEventDto"];
export type CalendarPage = Schema["CalendarPageDto"];
type CalendarCreate = Schema["CalendarCreateRequestDto"];
export type CalendarWrite = CalendarCreate &
  Required<Pick<CalendarCreate, "dueDate" | "endDate" | "startUtc" | "endUtc">> & {
    etag?: string;
  };
export type CalendarEvent = CalendarRecord & { kind: "event" };
export type Entry = Item | CalendarEvent;
