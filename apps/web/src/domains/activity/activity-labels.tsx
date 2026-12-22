import {
  CalendarDays,
  ListChecks,
  Mail,
  MessageSquareText,
  MessagesSquare,
  Tags,
} from "lucide-react";

export const actions = new Map([
  ["tasks_list", "List tasks"],
  ["task_occurrences", "List task occurrences"],
  ["task_create", "Create task"],
  ["task_update", "Update task"],
  ["task_completion", "Complete or reopen task"],
  ["task_delete", "Delete task"],
  ["tasks_batch_create", "Create several tasks"],
  ["tasks_batch_update", "Update several tasks"],
  ["tasks_batch_delete", "Delete several tasks"],
  ["events_list", "List events"],
  ["event_create", "Create event"],
  ["event_update", "Update event"],
  ["event_completion", "Complete or reopen event"],
  ["event_delete", "Delete event"],
  ["events_batch_delete", "Delete several events"],
  ["questions_list", "List questions"],
  ["question_get", "Read question"],
  ["question_tags", "List question tags"],
  ["question_create", "Create question"],
  ["question_update", "Update question"],
  ["question_delete", "Delete question"],
  ["questions_batch_create", "Create several questions"],
  ["questions_batch_update", "Update several questions"],
  ["tag_update", "Update tag"],
  ["tag_delete", "Delete tag"],
  ["activity_list", "Read activity"],
  ["activity_append", "Add details"],
  ["mail_send", "Send email"],
  ["mail_search", "Search email"],
  ["mail_get", "Read email"],
  ["mail_thread_get", "Read conversation"],
  ["mail_attachment_get", "Read email attachment"],
  ["mail_labels_list", "List mail labels"],
  ["mail_drafts_list", "List drafts"],
  ["mail_draft_get", "Read draft"],
  ["mail_reply", "Reply to email"],
  ["mail_forward", "Forward email"],
  ["mail_draft_create", "Create draft"],
  ["mail_draft_update", "Update draft"],
  ["mail_draft_delete", "Delete draft"],
  ["mail_draft_send", "Send draft"],
  ["mail_label_create", "Create mail label"],
  ["mail_label_update", "Update mail label"],
  ["mail_label_delete", "Delete mail label"],
  ["mail_modify", "Organize email"],
  ["mail_trash", "Move email to or from Trash"],
]);

// One icon per kind of record or tool, so a row says what it touched before it is read.
export function actionIcon(action: string) {
  if (action.startsWith("task")) return ListChecks;
  if (action.startsWith("event")) return CalendarDays;
  if (action.startsWith("question")) return MessagesSquare;
  if (action.startsWith("tag_")) return Tags;
  if (action.startsWith("mail")) return Mail;
  return MessageSquareText;
}
