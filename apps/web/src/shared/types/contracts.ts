import type { components } from "../../platform/openapi";
export type Schema = components["schemas"];

export type Session = Schema["SessionDto"];
export type Integration = Schema["IntegrationDto"];
export type McpAccess = Schema["McpAccessDto"];
export type McpSettings = Schema["McpSettingsDto"];
export type Encryption = Schema["EncryptionDto"];
export type Backup = Schema["BackupDto"];
export type BackupPage = Schema["BackupPageDto"];
export type Activity = Schema["ActivityDto"];
export type ActivityPage = Schema["ActivityPageDto"];
export type MailStatus = Schema["MailStatusDto"];
export type MailNotification = Schema["MailNotificationDto"];
export type MailSettings = Schema["MailSettingsRequestDto"];
export type OpenAiStatus = Schema["OpenAiStatusDto"];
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

export type SmsStatus = Schema["SmsStatusDto"];
export type SmsPhone = Schema["SmsPhoneDto"];
export type SmsSettings = Schema["SmsSettingsRequestDto"];
export type SmsVerification = Schema["SmsVerificationDto"];
export type SmsParticipant = Schema["SmsParticipantDto"];
export type SmsConsent = Schema["SmsConsentDto"];
export type SmsItem = Schema["SmsItemDto"];
export type SmsPreview = Schema["SmsPreviewResultDto"];
export type SmsPreviewRequest = Schema["SmsPreviewRequestDto"];
export type SmsThread = Schema["SmsThreadDto"];
export type SmsThreadSummary = Schema["SmsThreadSummaryDto"];
export type SmsLink = Schema["SmsLinkDto"];
export type SmsMessage = Schema["SmsMessageDto"];
export type SmsEffect = Schema["SmsEffectDto"];
export type SmsAdmin = Schema["SmsAdminDto"];
export type SmsLine = Schema["SmsLineDto"];
export type SmsThreadFilters = PageFilters & {
  unread?: boolean;
  needsReview?: boolean;
  participantId?: string;
  itemKind?: string;
  itemId?: string;
  // With another person, or the reminders to the user's own phone.
  kind?: "guest" | "personal";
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

export type TaskList = Schema["TaskListDto"];
export type TaskRecord = Schema["TaskDto"];
export type TaskPage = Schema["TaskPageDto"];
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
