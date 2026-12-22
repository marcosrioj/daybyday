import type {
  Session,
  Question,
  QuestionDraft,
  QuestionPage,
  QuestionTagPage,
  QuestionFilters,
  TagDetails,
  TagFilters,
  GoogleClient,
  McpAccess,
  McpRequest,
  BackupPage,
  Schema,
  Item,
  ActivityPage,
  ActivityAppend,
  ActivityFilters,
  CalendarPage,
  CalendarWrite,
  TaskPage,
  MailStatus,
  MailNotification,
  MailSettings,
  OpenAiStatus,
  OpenAiModel,
  OpenAiSettings,
  OpenAiKey,
} from "../shared/types/contracts";
import type { OpenAiProvider } from "./openai";
export class ApiFailure extends Error {
  constructor(
    readonly status: number,
    readonly code?: string,
  ) {
    super("HTTP " + status);
  }
}
// The run report arrives as JSON text, like the import report, so the schema has no entry for it.
export type SyncRun = {
  connected: boolean;
  paused: boolean;
  created: number;
  updated: number;
  unchanged: number;
  skipped: number;
  pushed: number;
  retrying: number;
  conflicts: number;
  truncated: number;
  notes: string[];
};

export function message(error: unknown) {
  const status = error instanceof ApiFailure ? error.status : 0;
  if (error instanceof ApiFailure) {
    switch (error.code) {
      case "invalid_backup":
        return "This backup is invalid or incompatible. Choose an unchanged file from Settings.";
      case "backup_too_large":
        return "The data exceeds the 32 MiB limit for Settings backups.";
      case "backup_busy":
        return "Your account is busy with another request or a restore. Wait a moment and try again.";
      case "sync_busy":
        return "A sync is already running. Wait for it to finish, then try again.";
      case "backup_unavailable":
        return "Backup storage is unavailable. Check disk space and access permissions.";
      case "backup_missing":
        return "This backup is no longer available. Refresh the list.";
      case "restore_confirmation":
        return "Type RESTORE to confirm the change.";
      case "question_limit":
        return "You have reached your limit of saved questions. Delete some to add more.";
      case "task_limit":
        return "You have reached your limit of tasks. Delete some to add more.";
      case "event_limit":
        return "You have reached your limit of events. Delete some to add more.";
      case "backup_limit":
        return "All your backup slots are in use. Restoring a backup deletes a member's oldest copy to make room. The owner moves older files from the local backup folder to private storage.";
      case "invalid_scopes":
        return "Choose one or more permissions for this key.";
      case "invalid_question":
        return "Enter a question of up to 500 characters.";
      case "invalid_answer":
        return "Keep your answer within 8,000 characters.";
      case "invalid_tags":
        return "Use up to 12 tags, each with 1 to 48 characters.";
      case "invalid_question_filter":
        return "Check the search text and selected tag.";
      case "question_not_found":
        return "This question is no longer available. Refresh the list.";
      case "tag_not_found":
        return "This tag is no longer available. Refresh the list.";
      case "tag_exists":
        return "A tag with this name already exists. Choose another name.";
      case "invalid_detail":
        return "Enter up to 2,000 characters of plain text.";
      case "interaction_not_found":
        return "This interaction is unavailable. Refresh the log.";
      case "google_reconnect":
      case "google_tasks_disconnected":
        return "Reconnect Google under Settings → Google.";
      case "google_occurrence_client_invalid":
        return "Connect Google Tasks first, then use a separate Google Cloud web client for task schedules.";
      case "google_task_occurrences_denied":
        return "Check your read access and the Google Tasks MCP API in Google settings.";
      case "google_task_occurrences_unavailable":
        return "Google could not return task schedules. Try again later.";
      case "google_task_repeat_changed":
        return "The repeat schedule changed or is unavailable. Refresh and review the dates.";
      case "google_task_next_conflict":
        return "DayByDay could not identify a single next occurrence. Check the repeat schedule in Google Tasks. No completion request was sent.";
      case "google_task_next_unconfirmed":
        return "DayByDay could not verify the next scheduled occurrence in Google Tasks. No completion request was sent.";
      case "google_task_day_unconfirmed":
        return "DayByDay sent the completion request but could not confirm the result. Check the selected date in Google Tasks before trying again.";
      case "google_task_day_open":
        return "Google Tasks still shows the selected date as open. Review that occurrence in Google Tasks before trying again.";
      case "google_task_day_rejected":
        return "Google rejected the completion request. Open Google Tasks to complete the selected date there.";
      case "google_task_day_unknown":
        return "DayByDay did not receive confirmation. Check the selected date in Google Tasks before trying again.";
      case "revision_conflict":
        return "Concurrent change. Refresh and review the latest version before trying again.";
      case "google_setup_invalid":
        return "Check your Google web application client file and redirect URI.";
      case "google_consent_invalid":
        return "Sign-in expired or was cancelled. Try again.";
      case "google_tasks_busy":
      case "google_tasks_unavailable":
        return "Google Tasks is unavailable. Refresh your tasks before trying again.";
      case "google_task_read_only":
      case "google_tasks_denied":
        return "Google Tasks does not allow this change.";
      case "description_too_long":
        return "The description is longer than 200,000 characters. Shorten it.";
      case "invalid_google_task":
        return "Check the task fields and list. Repeating tasks cannot have a deadline.";
      case "oauth_request_missing":
        return "This request expired or was already answered. Start the connection again from the assistant.";
      case "oauth_address_mismatch":
        return "This request was made at another user's MCP address. Sign in as that user, or give the assistant your own address from Settings → MCP access.";
      case "oauth_connection_missing":
        return "This connection is already closed. Refresh to see the current ones.";
      case "static_key_disabled":
        return "The static MCP key is switched off for this installation.";
      case "sync_conflict_missing":
        return "This conflict is already settled. Refresh to see the current ones.";
      case "invalid_sync_resolution":
        return "Choose the version to keep for this record.";
      case "invalid_task_list":
        return "Check the list name. It needs 1 to 200 characters and must differ from your other lists.";
      case "task_list_not_empty":
        return "This list still holds tasks. Choose where they go, or delete them with the list.";
      case "google_tasks_limit":
        return "This account has more tasks than DayByDay can display.";
      case "google_task_missing":
        return "This task or list no longer exists. Refresh and try again.";
      case "google_calendar_busy":
      case "google_calendar_unavailable":
        return "Google Calendar is unavailable. Refresh the calendar before trying again.";
      case "google_calendar_forbidden":
        return "Google Calendar does not allow this change.";
      case "google_calendar_limit":
        return "Too many events. Choose a shorter calendar view.";
      case "invalid_calendar_event":
      case "invalid_calendar_range":
        return "Check the event dates, times and time zone.";
      case "calendar_event_missing":
        return "This event no longer exists in Google Calendar.";
      case "gmail_disconnected":
        return "Allow Gmail when you sign in with Google under Settings → Google.";
      case "gmail_send_unconfirmed":
        return "Gmail did not confirm the message. Check Sent mail before sending again.";
      case "gmail_denied":
        return "Gmail does not allow this request. Check the Gmail API and permissions in Google Cloud.";
      case "gmail_busy":
      case "gmail_unavailable":
        return "Gmail is unavailable. Try again later.";
      case "gmail_missing":
        return "Gmail could not find this message.";
      case "invalid_mail":
        return "Check the recipients, subject and message. Use plain email addresses.";
      case "invalid_mail_settings":
        return "Check the Pub/Sub names, service account, task list and time zone.";
      case "mail_push_unconfigured":
        return "Save the Pub/Sub settings and configure the tunnel hostname before starting notifications.";
      case "mail_unavailable":
        return "Mail settings are unavailable. Check the Google folder on the host computer.";
      case "openai_storage_unavailable":
        return "OpenAI settings are unavailable. Check the OpenAI folder on the host computer.";
      case "openai_unavailable":
      case "chatgpt_unavailable":
        return "OpenAI is unavailable. Try again later.";
      case "openai_provider_invalid":
        return "Choose the ChatGPT plan or the OpenAI Platform.";
      case "chatgpt_callback_unavailable":
        return "The ChatGPT sign-in port 1456 is unavailable on this computer. Close other sign-ins and try again.";
      case "chatgpt_disconnected":
      case "chatgpt_reconnect":
        return "Sign in with ChatGPT under Settings → OpenAI.";
      case "chatgpt_plan_disabled":
        return "This ChatGPT account does not allow apps to use the plan. Check the plan and workspace settings.";
      case "openai_model_invalid":
      case "chatgpt_model_invalid":
        return "OpenAI does not accept this model or reasoning level. Choose another one from the current list.";
      case "openai_model_required":
      case "chatgpt_model_required":
        return "Choose a model under Settings → OpenAI.";
      case "chatgpt_quota":
        return "Your ChatGPT plan limit has been reached. Try again later.";
      case "openai_quota":
        return "The OpenAI Platform account has no credit left or reached a limit. Check its billing and limits.";
      case "openai_key_required":
        return "Add an OpenAI Platform API key under Settings → OpenAI.";
      case "openai_key_invalid":
        return "OpenAI does not accept this API key. Check that it is complete and not revoked.";
      case "openai_key_denied":
        return "This API key is not allowed to do this. Check its permissions and the project's allowed models.";
      case "openai_rejected":
        return "OpenAI rejected the request. Check the model under Settings → OpenAI.";
      case "openai_timeout":
      case "chatgpt_timeout":
        return "OpenAI took longer than 45 seconds. Choose a smaller model or a lower reasoning level.";
      case "openai_outcome_unknown":
      case "chatgpt_outcome_unknown":
        return "OpenAI did not confirm a result. It is not retried automatically.";
      case "openai_failed":
      case "openai_incomplete":
      case "openai_invalid_output":
        return "OpenAI gave no usable answer. It is not retried automatically.";
      case "openai_refused":
        return "OpenAI declined to answer.";
      case "chatgpt_busy":
        return "ChatGPT is renewing access. Try again in a moment.";
    }
  }
  if (status === 404) return "The record was not found. Refresh the list.";
  if (status === 409) return "Concurrent change. Refresh and review before saving.";
  if (status === 429) return "Too many attempts. Wait a moment.";
  if (status === 401 || status === 403) return "Access denied. Check your credentials.";
  if (status === 400 || status === 422) return "Check the fields and try again.";
  return "Could not confirm the operation. Check the service and refresh.";
}
async function request(path: string, options: RequestInit) {
  const response = await fetch("/api/" + path, {
    cache: "no-store",
    credentials: "same-origin",
    redirect: "error",
    ...options,
  });
  if (!response.ok) {
    // Only known codes select a message. Never display server messages or diagnostics.
    const body: unknown = await response.json().catch(() => null);
    const code =
      body && typeof body === "object" && "errorCode" in body && typeof body.errorCode === "string"
        ? body.errorCode
        : undefined;
    throw new ApiFailure(response.status, code);
  }
  return response;
}
async function readJson<T>(response: Response): Promise<T> {
  return response.status === 204 ? (undefined as T) : response.json();
}
async function readBackup(response: Response) {
  const disposition = response.headers.get("Content-Disposition");
  const name = disposition?.match(
    /filename="?(daybyday-\d{8}-\d{6}-[a-f0-9]{8}\.daybyday\.json)"?(?:;|$)/i,
  )?.[1];
  if (!name) throw new ApiFailure(422, "invalid_backup");
  return { name, file: await response.blob() };
}
export async function getSession({ signal }: { signal?: AbortSignal } = {}) {
  const timeout = AbortSignal.timeout(8000);
  const response = await request("session", {
    signal: signal ? AbortSignal.any([signal, timeout]) : timeout,
  });
  const data = await readJson<Session>(response);
  if (
    !data?.csrf ||
    typeof data.authenticated !== "boolean" ||
    typeof data.configured !== "boolean"
  )
    throw new ApiFailure(503);
  if (data.authenticated && !(Date.parse(data.expiresUtc ?? "") > Date.now()))
    throw new ApiFailure(401);
  return data;
}
export function client(
  session: Pick<Session, "csrf">,
  onDenied: (status: number) => void,
  onActivityWarning?: () => void,
) {
  const lifetime = new AbortController();
  const headers = {
    "Content-Type": "application/json",
    "X-CSRF": session.csrf,
  };
  async function transfer<T>(
    path: string,
    options: RequestInit,
    read: (response: Response) => Promise<T>,
  ) {
    const joined = AbortSignal.any([lifetime.signal, options.signal ?? AbortSignal.timeout(30000)]);
    try {
      joined.throwIfAborted();
      const response = await request(path, { ...options, signal: joined });
      if (response.headers.get("DayByDay-Activity") === "unconfirmed") onActivityWarning?.();
      const result = await read(response);
      joined.throwIfAborted();
      return result;
    } catch (error) {
      if (
        error instanceof ApiFailure &&
        [401, 403].includes(error.status) &&
        !lifetime.signal.aborted
      )
        onDenied(error.status);
      throw error;
    }
  }
  function send<T>(
    path: string,
    body?: unknown,
    method = body === undefined ? "GET" : "POST",
    signal?: AbortSignal,
    etag?: string,
  ) {
    return transfer(
      path,
      {
        method,
        signal,
        body: JSON.stringify(body),
        headers: method === "GET" ? undefined : etag ? { ...headers, "If-Match": etag } : headers,
      },
      readJson<T>,
    );
  }
  function filtered<T>(
    path: string,
    filters: Record<string, unknown>,
    signal: AbortSignal,
    headers?: Record<string, string>,
  ) {
    const params = new URLSearchParams();
    for (const [key, value] of Object.entries(filters)) {
      if (key === "changesOnly" && !value) continue;
      if (value !== undefined && value !== "") params.set(key, String(value));
    }
    return transfer(
      path + "?" + params,
      {
        method: "GET",
        signal: AbortSignal.any([signal, AbortSignal.timeout(10000)]),
        headers,
      },
      readJson<T>,
    );
  }
  return {
    dispose: () => lifetime.abort(),
    disposed: () => lifetime.signal.aborted,
    login: (data: Schema["LoginRequestDto"]) => send<string>("session/login", data),
    setupGoogle: (data: GoogleClient) => send<string>("session/setup", data),
    logout: () => send<boolean>("session/logout", undefined, "POST"),
    connectGoogle: (data: GoogleClient) => send<string>("session/google", data),
    disconnectGoogle: () => send<boolean>("session/google", undefined, "DELETE"),
    backups: (offset: number, limit: number, signal: AbortSignal) =>
      filtered<BackupPage>("backups", { offset, limit }, signal),
    createBackup: () => send<string>("backups", undefined, "POST", AbortSignal.timeout(120000)),
    uploadBackup: (file: File) =>
      transfer(
        "backups/upload",
        {
          method: "POST",
          headers: { ...headers, "Content-Type": "application/octet-stream" },
          body: file,
          signal: AbortSignal.timeout(120000),
        },
        readJson<string>,
      ),
    downloadBackup: (id: string) =>
      transfer(
        "backups/" + encodeURIComponent(id) + "/download",
        { signal: AbortSignal.timeout(120000) },
        readBackup,
      ),
    restoreBackup: (id: string, confirmation: string) =>
      send<string>(
        "backups/" + encodeURIComponent(id) + "/restore",
        { confirmation } satisfies Schema["BackupRestoreRequestDto"],
        "POST",
        AbortSignal.timeout(120000),
      ),
    mcpAccess: () => send<McpAccess>("mcp-access"),
    oauthRequest: (id: string) =>
      send<Schema["OAuthRequestDto"]>("oauth/requests/" + encodeURIComponent(id)),
    // Returns the address of the client, with a code or an error, for the browser to open.
    decideOAuth: (id: string, decision: Schema["OAuthDecisionDto"]) =>
      send<string>("oauth/requests/" + encodeURIComponent(id), decision),
    oauthConnections: () => send<Schema["OAuthConnectionPageDto"]>("oauth/connections"),
    disconnectOAuth: (id: string) =>
      send<boolean>("oauth/connections/" + encodeURIComponent(id), undefined, "DELETE"),
    oauthAudit: () => send<Schema["OAuthAuditPageDto"]>("oauth/audit"),
    adminOverview: () => send<Schema["AdminOverviewDto"]>("admin/overview"),
    adminVariables: () => send<Schema["VariablePageDto"]>("admin/variables"),
    saveVariable: (name: string, value: string) =>
      send<boolean>(
        "admin/variables/" + encodeURIComponent(name),
        { value } satisfies Schema["VariableValueDto"],
        "PUT",
      ),
    resetVariable: (name: string) =>
      send<boolean>("admin/variables/" + encodeURIComponent(name), undefined, "DELETE"),
    adminStorage: () => send<Schema["StorageDto"]>("admin/storage"),
    moveStorage: (area: string) =>
      send<boolean>("admin/storage/" + encodeURIComponent(area) + "/move", {}),
    sweepStorage: (area: string) =>
      send<boolean>("admin/storage/" + encodeURIComponent(area) + "/sweep", {}),
    users: () => send<Schema["UserPageDto"]>("users"),
    disableUser: (id: string, value: boolean) =>
      send<boolean>(
        "users/" +
          encodeURIComponent(id) +
          "/disabled?" +
          new URLSearchParams({ value: String(value) }),
        {},
      ),
    removeUser: (id: string) =>
      send<boolean>("users/" + encodeURIComponent(id), undefined, "DELETE"),
    // A member removes their own account. The confirmation is their own email.
    removeAccount: (confirmation: string) => send<boolean>("account/removal", { confirmation }),
    issueMcpKey: (data: McpRequest) => send<string>("mcp-access", data),
    revokeMcpKey: (expectedKeyId: string) =>
      send<boolean>("mcp-access?" + new URLSearchParams({ expectedKeyId }), undefined, "DELETE"),
    questions: (filters: QuestionFilters, signal: AbortSignal) =>
      filtered<QuestionPage>("questions", filters, signal),
    questionTags: (filters: TagFilters, signal: AbortSignal) =>
      filtered<QuestionTagPage>("questions/tags", filters, signal),
    tag: (id: string, signal: AbortSignal) =>
      send<TagDetails>(
        "questions/tags/" + encodeURIComponent(id),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    renameTag: ({ id, revision }: TagDetails, tag: string) =>
      send<boolean>(
        "questions/tags/" + encodeURIComponent(id),
        { tag, revision } satisfies Schema["QuestionTagUpdateRequestDto"],
        "PUT",
      ),
    deleteTag: ({ id, revision }: TagDetails) =>
      send<boolean>(
        "questions/tags/" + encodeURIComponent(id) + "?" + new URLSearchParams({ revision }),
        undefined,
        "DELETE",
      ),
    question: (id: string, signal: AbortSignal) =>
      send<Question>(
        "questions/" + encodeURIComponent(id),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    createQuestion: (draft: QuestionDraft) => send<string>("questions", draft),
    updateQuestion: ({ id, version }: Question, draft: QuestionDraft) =>
      send<boolean>("questions/" + encodeURIComponent(id), { ...draft, version }, "PUT"),
    deleteQuestion: ({ id, version }: Question) =>
      send<boolean>(
        "questions/" + encodeURIComponent(id) + "?version=" + version,
        undefined,
        "DELETE",
      ),
    activity: ({ target, search, ...filters }: ActivityFilters, signal: AbortSignal) =>
      // Typed text and record identifiers travel in headers so they stay out of request URLs.
      filtered<ActivityPage>("activity", filters, signal, {
        ...(target !== undefined && { "DayByDay-Target": target }),
        ...(search && { "DayByDay-Search": search }),
      }),
    appendActivity: (data: ActivityAppend) => send<string>("activity", data),
    task: (listId: string, id: string, signal: AbortSignal) =>
      send<Schema["GoogleTaskDto"]>(
        "planning/google-tasks/" + encodeURIComponent(id) + "?" + new URLSearchParams({ listId }),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(30000)]),
      ),
    event: (id: string, signal: AbortSignal) =>
      send<Schema["CalendarEventDto"]>(
        "planning/calendar/" + encodeURIComponent(id),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(30000)]),
      ),
    tasks: (signal: AbortSignal) =>
      send<TaskPage>(
        "planning/google-tasks",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(30000)]),
      ),
    taskOccurrences: (from: string, to: string, signal: AbortSignal) =>
      send<Schema["GoogleTaskOccurrencePageDto"]>(
        "planning/google-tasks/occurrences?" + new URLSearchParams({ from, to }),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(30000)]),
      ),
    setTaskCompletion: ({ id, etag, listId, dueDate }: Item, completed: boolean) =>
      send<string>(
        "planning/google-tasks/" + encodeURIComponent(id) + "/completion",
        { etag, listId, dueDate, completed } satisfies Schema["GoogleTaskCompletionRequestDto"],
        "PUT",
      ),
    completeTaskDay: async (id: string, draft: Schema["GoogleTaskDayRequestDto"]) => {
      try {
        const confirmed = await send<string>(
          "planning/google-tasks/" + encodeURIComponent(id) + "/complete-day",
          draft,
          "POST",
          AbortSignal.timeout(120000),
        );
        if (confirmed === id) return confirmed;
      } catch (error) {
        if (error instanceof ApiFailure && (error.status < 500 || error.code)) throw error;
      }
      // Google may have completed the task before the response was lost. Never replay the request.
      throw new ApiFailure(502, "google_task_day_unknown");
    },
    setEventCompletion: (id: string, etag: string, completed: boolean) =>
      send<string>(
        "planning/calendar/" + encodeURIComponent(id) + "/completion",
        { etag, completed } satisfies Schema["CalendarCompletionRequestDto"],
        "PUT",
      ),
    saveItem: (
      item: Item,
      changedDeadline?: string | null,
      extras: { recurrence?: string | null; reminders?: string[] } = {},
    ) => {
      const { id, listId, title, description, dueDate, completed, etag, parentId, priority } = item;
      // A rule or a list of reminders is sent only when it changed. "none" stops a repeat.
      const options = {
        ...(extras.recurrence !== undefined && { recurrence: extras.recurrence ?? "none" }),
        ...(extras.reminders && { reminders: extras.reminders.map((atUtc) => ({ atUtc })) }),
      };
      const draft = {
        listId,
        title,
        description,
        dueDate,
        completed,
        ...(priority !== undefined && { priority: Number(priority) }),
      };
      if (!id) {
        return send<string>("planning/google-tasks", {
          ...draft,
          ...(item.deadline && { deadline: item.deadline }),
          ...(parentId && { parentId }),
          ...(options.recurrence &&
            options.recurrence !== "none" && { recurrence: options.recurrence }),
          ...(options.reminders && { reminders: options.reminders }),
        } satisfies Schema["GoogleTaskCreateRequestDto"]);
      }
      // A status or schedule edit must never set or clear a deadline.
      return send<string>(
        "planning/google-tasks/" + encodeURIComponent(id),
        {
          ...draft,
          etag,
          ...(changedDeadline && { deadline: changedDeadline }),
          clearDeadline: changedDeadline === null,
          ...options,
        } satisfies Schema["GoogleTaskUpdateRequestDto"],
        "PUT",
      );
    },
    createTaskList: (title: string) =>
      send<string>("planning/task-lists", { title } satisfies Schema["TaskListWriteRequestDto"]),
    renameTaskList: (id: string, title: string) =>
      send<string>(
        "planning/task-lists/" + encodeURIComponent(id),
        { title } satisfies Schema["TaskListWriteRequestDto"],
        "PUT",
      ),
    // Tasks in the list move to moveTo, or are deleted with it when moveTo is left out and deleteTasks is true.
    deleteTaskList: (id: string, tasks: { moveTo: string } | { deleteTasks: true } | null) =>
      send<boolean>(
        "planning/task-lists/" +
          encodeURIComponent(id) +
          (tasks
            ? "?" +
              new URLSearchParams(
                "moveTo" in tasks ? { moveTo: tasks.moveTo } : { deleteTasks: "true" },
              )
            : ""),
        undefined,
        "DELETE",
      ),
    deleteTask: ({ id, listId, etag }: Item) =>
      send<boolean>(
        "planning/google-tasks/" + encodeURIComponent(id) + "?" + new URLSearchParams({ listId }),
        undefined,
        "DELETE",
        undefined,
        etag,
      ),
    calendar: (from: string, to: string, zone: string, signal: AbortSignal) => {
      const range = new URLSearchParams({ from, to, zone });
      return send<CalendarPage>(
        "planning/calendar?" + range,
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(30000)]),
      );
    },
    saveEvent: (draft: CalendarWrite) =>
      draft.etag
        ? send<string>("planning/calendar/" + encodeURIComponent(draft.id), draft, "PUT")
        : send<string>("planning/calendar", draft),
    mailNotifications: (signal: AbortSignal) =>
      send<MailNotification[]>(
        "mail/notifications",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    markNotificationsRead: (ids: string[]) =>
      send<boolean>(
        "mail/notifications/read",
        { ids } satisfies Schema["MailNotificationsReadRequestDto"],
        "PUT",
      ),
    mailStatus: (signal: AbortSignal) =>
      send<MailStatus>(
        "mail",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    saveMailSettings: (data: MailSettings) => send<boolean>("mail/settings", data, "PUT"),
    watchMail: () => send<boolean>("mail/watch", undefined, "POST"),
    stopMailWatch: () => send<boolean>("mail/watch", undefined, "DELETE"),
    openAi: (signal: AbortSignal) =>
      send<OpenAiStatus>(
        "openai",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    openAiModels: (provider: OpenAiProvider, signal: AbortSignal) =>
      send<OpenAiModel[]>(
        "openai/models?provider=" + encodeURIComponent(provider),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(30000)]),
      ),
    // A Platform model is checked with one short request before it is saved.
    saveOpenAi: (data: OpenAiSettings) =>
      send<boolean>("openai/settings", data, "PUT", AbortSignal.timeout(90000)),
    connectChatGpt: () => send<string>("openai/chatgpt/connect", undefined, "POST"),
    disconnectChatGpt: () => send<boolean>("openai/chatgpt", undefined, "DELETE"),
    savePlatformKey: (data: OpenAiKey) => send<boolean>("openai/platform/key", data, "PUT"),
    removePlatformKey: () => send<boolean>("openai/platform/key", undefined, "DELETE"),
    checklist: (taskId: string, signal: AbortSignal) =>
      send<Schema["ChecklistDto"]>(
        "planning/google-tasks/" + encodeURIComponent(taskId) + "/items",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    addChecklistItem: (taskId: string, text: string, etag?: string) =>
      send<string>(
        "planning/google-tasks/" + encodeURIComponent(taskId) + "/items",
        { text, checked: false } satisfies Schema["ChecklistItemCreateRequestDto"],
        "POST",
        undefined,
        etag,
      ),
    updateChecklistItem: (
      taskId: string,
      itemId: string,
      change: Schema["ChecklistItemUpdateRequestDto"],
    ) =>
      send<boolean>(
        "planning/google-tasks/" +
          encodeURIComponent(taskId) +
          "/items/" +
          encodeURIComponent(itemId),
        change,
        "PATCH",
      ),
    deleteChecklistItem: (taskId: string, itemId: string) =>
      send<boolean>(
        "planning/google-tasks/" +
          encodeURIComponent(taskId) +
          "/items/" +
          encodeURIComponent(itemId),
        undefined,
        "DELETE",
      ),
    attachments: (kind: string, ownerId: string, signal: AbortSignal) =>
      send<Schema["AttachmentDto"][]>(
        "planning/attachments?" + new URLSearchParams({ kind, ownerId }),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    attachment: (id: string) =>
      send<Schema["AttachmentContentDto"]>(
        "planning/attachments/" + encodeURIComponent(id),
        undefined,
        "GET",
        AbortSignal.timeout(60000),
      ),
    addAttachment: (kind: string, ownerId: string, draft: Schema["AttachmentCreateRequestDto"]) =>
      send<string>(
        "planning/attachments?" + new URLSearchParams({ kind, ownerId }),
        draft,
        "POST",
        AbortSignal.timeout(120000),
      ),
    deleteAttachment: (id: string) =>
      send<boolean>("planning/attachments/" + encodeURIComponent(id), undefined, "DELETE"),
    history: (kind: string, recordId: string, signal: AbortSignal) =>
      send<Schema["RecordVersionPageDto"]>(
        "planning/history?" + new URLSearchParams({ kind, recordId, limit: "20" }),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    undoChange: (kind: string, recordId: string, operation?: string) =>
      send<string>(
        "planning/history/undo?" +
          new URLSearchParams({ kind, recordId, ...(operation && { operation }) }),
        undefined,
        "POST",
      ),
    syncStatus: (signal: AbortSignal) =>
      send<Schema["SyncStatusDto"]>(
        "planning/sync/status",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    previewImport: () =>
      send<Schema["ImportReportDto"]>(
        "planning/sync/import-preview",
        undefined,
        "GET",
        AbortSignal.timeout(300000),
      ),
    importGoogle: async () =>
      JSON.parse(
        await send<string>("planning/sync/import", undefined, "POST", AbortSignal.timeout(300000)),
      ) as Schema["ImportReportDto"],
    syncRun: async () =>
      JSON.parse(
        await send<string>("planning/sync/run", undefined, "POST", AbortSignal.timeout(300000)),
      ) as SyncRun,
    syncConflicts: (signal: AbortSignal) =>
      send<Schema["SyncConflictPageDto"]>(
        "planning/sync/conflicts",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    resolveConflict: (kind: string, id: string, keep: "mine" | "google") =>
      send<boolean>(
        `planning/sync/conflicts/${encodeURIComponent(kind)}/${encodeURIComponent(id)}?` +
          new URLSearchParams({ keep }),
        undefined,
        "POST",
      ),
    deleteEvent: (id: string, etag: string) =>
      send<boolean>(
        "planning/calendar/" + encodeURIComponent(id),
        undefined,
        "DELETE",
        undefined,
        etag,
      ),
  };
}
export type Api = ReturnType<typeof client>;
