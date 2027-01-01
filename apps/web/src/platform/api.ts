import type {
  Session,
  Question,
  QuestionDraft,
  QuestionPage,
  QuestionTagPage,
  QuestionFilters,
  TagDetails,
  TagFilters,
  Integration,
  McpAccess,
  McpSettings,
  Encryption,
  BackupPage,
  Schema,
  Item,
  ActivityPage,
  ActivityAppend,
  ActivityFilters,
  CalendarPage,
  CalendarRecord,
  CalendarWrite,
  TaskPage,
  MessageNotification,
  MessagePerson,
  MessageActivity,
  MessageAi,
  MessageAiRequest,
  OpenAiStatus,
  SmsAdmin,
  MessageRecord,
  SmsPreviewRequest,
  SmsSettings,
  MessageStatus,
  MessageThread,
  MessageThreadFilters,
} from "../shared/types/contracts";
// The most hits of each kind that one search answers.
export const searchLimit = 25;

export class ApiFailure extends Error {
  constructor(
    readonly status: number,
    readonly code?: string,
  ) {
    super("HTTP " + status);
  }
}

export type RecordKind = "task" | "event" | "question";
// What one request changed. Undoing its operation takes all of it back, such as the next date that a repeating task
// opened.
type Change = { kind: RecordKind; operation: string | null };
export type Receipt = Change & { id: string };
// One request for several records. Problems has one entry per record, in the order they were sent and empty when the
// record was saved.
export type BatchOutcome = Change & { problems: string[] };

function problem(code: string | undefined) {
  switch (code) {
    case "ETAG_CONFLICT":
    case "VERSION_CONFLICT":
      return "Changed since you selected it.";
    case "TASK_NOT_FOUND":
    case "NOT_FOUND":
      return "No longer exists.";
    case "FORBIDDEN":
      return "Read-only in the connected account.";
    case "VALIDATION_ERROR":
      return "This record does not allow the change.";
    default:
      return "Could not be saved.";
  }
}

// The words for a code that the server names. Nothing for one that is not known here, so that no diagnostic is shown.
export function codeText(code?: string): string | undefined {
  switch (code) {
    case "invalid_backup":
      return "This backup is invalid or incompatible. Choose an unchanged file from Settings.";
    case "request_too_large":
      return "This is too large to save. Shorten the text or choose a smaller file.";
    case "backup_too_large":
      return "The data exceeds the 32 MiB limit for Settings backups.";
    case "backup_busy":
      return "Your account is busy with another request, a restore or a new encryption key. Wait a moment and try again.";
    case "encryption_unavailable":
      return "This installation runs with another key and cannot open your encrypted text. Nothing was changed. Whoever runs it has to put the right key back.";
    case "key_change_too_soon":
      return "You can change your encryption key once a month. Settings → Encryption shows the next date.";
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
    case "already_exists":
      return "You already have one with this title and date. Nothing was added. Change either to add another one.";
    case "question_exists":
      return "You already have this question. Nothing was added. Open the saved one to change its answer.";
    case "task_limit":
      return "You have reached your limit of tasks. Delete some to add more.";
    case "event_limit":
      return "You have reached your limit of events. Delete some to add more.";
    case "backup_limit":
      return "You have reached your limit of backups. Restore replaces your oldest copy when it needs room. To create or upload another one, ask an admin for a higher limit.";
    case "invalid_scopes":
      return "Choose one or more permissions for this assistant.";
    case "central_memory_required":
      return "Answer if DayByDay is your central memory for this assistant, then allow it.";
    case "invalid_rules":
      return "Use up to 600 characters of plain text, without passwords, keys or codes.";
    case "invalid_interval":
      return "Choose from the list how long DayByDay waits before it asks again after a No.";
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
    case "provider_disconnected":
      return "Connect an account under Settings → Integrations.";
    case "provider_reconnect":
      return "Your account needs you to sign in again under Settings → Integrations.";
    case "provider_unknown":
    case "provider_not_configured":
      return "This provider is not set up on this host. Whoever runs it adds the provider to its environment.";
    case "integration_in_use":
      return "That account is already connected to another user of this installation.";
    case "admin_only":
      return "Only an admin can do this.";
    case "variable_invalid":
      return "Check the format and limits for this variable, then save again.";
    case "variable_missing":
      return "This variable is no longer available. Refresh the list.";
    case "storage_area_missing":
      return "This storage area is no longer available. Refresh the list.";
    case "storage_unavailable":
      return "File storage is unavailable. Try again when the store reconnects.";
    case "last_admin":
      return "This is the only admin. Make someone else an admin first.";
    case "invalid_role":
      return "Choose a role from the list.";
    case "revision_conflict":
      return "Concurrent change. Refresh and review the latest version before trying again.";
    case "undo_conflict":
      return "Nothing was undone. A record in this change was edited afterwards.";
    case "nothing_to_undo":
      return "This was already undone, or it is too old to undo.";
    case "consent_invalid":
    case "consent_denied":
      return "Sign-in expired or was cancelled. Try again.";
    case "provider_busy":
    case "provider_unavailable":
      return "The connected account is not answering. Try again later.";
    case "task_read_only":
    case "event_read_only":
    case "provider_denied":
      return "The connected account does not allow this change.";
    case "provider_limit":
      return "There is more data here than DayByDay can show at once. Choose a shorter period or a smaller account.";
    case "description_too_long":
      return "The description is longer than 200,000 characters. Shorten it.";
    case "invalid_task":
      return "Check the task fields and list. Repeating tasks cannot have a deadline.";
    case "oauth_request_missing":
      return "This request expired or was already answered. Start the connection again from the assistant.";
    case "oauth_address_mismatch":
      return "This request was made at another user's MCP address. Sign in as that user, or give the assistant your own address from Settings → MCP access.";
    case "oauth_connection_missing":
      return "This connection is already closed. Refresh to see the current ones.";
    case "sync_conflict_missing":
      return "This conflict is already settled. Refresh to see the current ones.";
    case "invalid_sync_resolution":
      return "Choose the version to keep for this record.";
    case "invalid_task_list":
      return "Check the list name. It needs 1 to 200 characters and must differ from your other lists.";
    case "task_list_not_empty":
      return "This list still holds tasks. Choose where they go, or delete them with the list.";
    case "task_missing":
      return "This task or list no longer exists. Refresh and try again.";
    case "invalid_calendar_event":
    case "invalid_calendar_range":
      return "Check the event dates, times and time zone.";
    case "calendar_event_missing":
      return "This event no longer exists. Refresh and try again.";
    case "email_attachments_too_large":
      return "The attachments exceed the limit. Remove a file and try again.";
    case "invalid_email_attachment":
      return "A file cannot be attached as it is. Check its name, and that it is not empty.";
    case "blocked_email_attachment":
      return "Mail services refuse files of this kind, such as programs. Remove it and try again.";
    case "email_file_missing":
      return "An attachment is missing. Check the original in your mailbox.";
    case "email_draft_gone":
      return "This draft is no longer available. Check the drafts in your mailbox.";
    case "message_account_mismatch":
      return "That message belongs to a different account.";
    case "message_account_missing":
      return "Reconnect this account in Settings to continue.";
    case "message_account_required":
      return "Choose the account to use.";
    case "message_unsupported":
      return "This account does not support that action.";
    case "message_sending":
      return "A message is still being sent. Check its delivery before trying again.";
    case "email_not_kept":
      return "Turn on saving of new email for this account first.";
    case "email_import_running":
      return "An import of this mailbox is already running.";
    case "email_import_missing":
      return "This import has already ended. Refresh the page.";
    case "message_notice_changed":
      return "The words that you agree to have changed. Refresh the page and read them again.";
    case "message_list_missing":
      return "The task list for new tasks no longer exists. Choose another one under Settings → Messages → AI.";
    case "email_disconnected":
      return "Connect an account that includes mail under Settings → Integrations.";
    case "email_send_unconfirmed":
      return "Your mail provider did not confirm the message. Check Sent mail before sending again.";
    case "email_denied":
      return "Your mail account does not allow this request. Connect it again and allow mail.";
    case "email_modify_denied":
      return "Organizing mail is not allowed. Connect the account again and allow it.";
    case "email_busy":
    case "email_unavailable":
      return "Mail is unavailable. Try again later.";
    case "email_missing":
      return "This message is no longer in your mailbox.";
    case "invalid_message":
      return "Check the fields and try again. An address has to be a plain email address or phone number.";
    case "email_push_unconfigured":
      return "Mail notifications are not set up on this installation yet. An admin sets them up under Variables.";
    case "openai_unavailable":
      return "OpenAI is unavailable. Try again later.";
    case "openai_key_required":
      return "OpenAI is not set up on this host. Whoever runs it sets the key in its environment.";
    case "openai_model_required":
      return "No OpenAI model is set. An admin chooses one under Admin, OpenAI.";
    case "openai_quota":
      return "The OpenAI account has no credit left or reached a limit. Check its billing and limits.";
    case "openai_key_invalid":
      return "OpenAI does not accept the host's API key. Whoever runs DayByDay needs to replace it.";
    case "openai_key_denied":
      return "The host's API key is not allowed to do this. Check its permissions and the project's allowed models.";
    case "openai_rejected":
      return "OpenAI rejected the request. An admin can choose another model or reasoning level.";
    case "openai_timeout":
      return "OpenAI took longer than 45 seconds. Try again, or ask an admin for a smaller model or a lower reasoning level.";
    case "openai_outcome_unknown":
      return "OpenAI did not confirm a result. It is not retried automatically.";
    case "openai_failed":
    case "openai_incomplete":
    case "openai_invalid_output":
      return "OpenAI gave no usable answer. It is not retried automatically.";
    case "openai_refused":
      return "OpenAI declined to answer.";
    case "sms_disabled":
      return "Text messages are turned off on this installation.";
    case "sms_not_ready":
      return "Text messages are not fully set up on this installation yet. An admin sees what is missing under Admin, SMS.";
    case "sms_provider_unavailable":
      return "The text message provider is not answering. Nothing was sent. Try again later.";
    case "messages_key_required":
      return "Create your encryption key first, under Settings → Encryption. It protects your messages and numbers.";
    case "sms_stopped":
      return "Text messages are stopped on this installation for now.";
    case "sms_budget":
      return "The text message budget of this month is spent. An admin can raise it.";
    case "sms_limit":
      return "You reached a limit for text messages or codes. Wait before you try again.";
    case "sms_verification_refused":
      return "The provider could not text this number. Check that it is a mobile phone that receives texts.";
    case "sms_verification_ended":
      return "This code is no longer valid. Ask for a new one.";
    case "sms_simulation_only":
      return "This works only while text messages are simulated.";
    case "sms_number_required":
      return "You have no service number yet. An admin assigns one under Admin, SMS.";
    case "sms_phone_required":
      return "Connect your phone first, under Settings → Messages → SMS.";
    case "sms_number_invalid":
      return "Enter a Canadian mobile number with its area code, such as +1 604 555 0142. Other countries that share +1 are not supported. While messages are simulated, only the fictional numbers 555-0100 to 555-0199 work.";
    case "sms_notice_changed":
      return "The text you agree to has changed. Refresh and read it again.";
    case "sms_sign_in_again":
      return "To change your number, sign out, sign in again and connect the new number within 10 minutes.";
    case "sms_opted_out":
      return "This phone opted out by text. It has to text START to the service number first. Then you can choose again.";
    case "sms_responsibility_off":
      return "This installation does not let you text people who did not agree. An admin can turn that on.";
    case "message_participant_missing":
      return "This person is no longer in your list. Refresh the page.";
    case "message_participant_exists":
      return "This number already belongs to someone in your list, or is your own.";
    case "message_participant_limit":
      return "Your list of people is full. Remove someone under Settings → Messages → SMS first.";
    case "sms_own_number":
      return "This is your own number. Type the number of the other person.";
    case "message_record_missing":
      return "This task or event no longer exists.";
    case "message_occurrence_required":
      return "Choose one date of this repeating event.";
    case "message_record_completed":
      return "It is already completed.";
    case "message_no_time":
      return "Give it a date first. Without one there is no time for a reminder.";
    case "sms_reminders_off":
      return "Turn on reminders by text first, under Settings → Messages → SMS.";
    case "message_reminder_limit":
      return "You have reached the most reminders by text. Turn some off to add more.";
    case "message_draft_limit":
      return "You have too many drafts. Send or delete some first.";
    case "message_draft_missing":
      return "This draft no longer exists. Refresh the page.";
    case "message_draft_sent":
      return "This message was already sent, so it cannot change.";
    case "message_thread_missing":
    case "message_missing":
      return "This conversation is no longer available. Refresh the list.";
    case "message_own_thread":
      return "These are reminders to your own phone. Nobody else is in this conversation.";
    case "message_first_record":
      return "The conversation began with this task or event, so it stays with it.";
    case "message_suggestion_closed":
      return "You already decided about this change.";
    case "message_link_limit":
      return "This conversation has 20 more tasks and events already. Unlink one of them first.";
    case "message_blocked":
      return "This message cannot be sent now. Look at the reason beside it.";
    case "message_approval_required":
    case "message_approval_changed":
      return "Something changed since you saw this message. Nothing was sent. Read it again and approve it.";
    case "sms_line_exists":
      return "This number is already in the list.";
    case "sms_line_missing":
      return "This number is no longer in the list. Refresh the page.";
    case "sms_line_assigned":
      return "Someone uses this number. End its assignment first.";
    case "sms_line_not_active":
      return "Only an active number can be assigned.";
    case "sms_line_quarantined":
      return "This number rests after its last assignment, so that late answers reach nobody else.";
    case "sms_user_has_number":
      return "This person already has a number. End that assignment first.";
    case "sms_user_missing":
      return "This account does not exist or is disabled.";
  }
}

export function message(error: unknown) {
  const status = error instanceof ApiFailure ? error.status : 0;
  const known = error instanceof ApiFailure ? codeText(error.code) : undefined;
  if (known) return known;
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
  if (!data?.csrf || typeof data.authenticated !== "boolean" || !Array.isArray(data.providers))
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
  const existing = (response: Response) => response.headers.get("DayByDay-Existing") === "true";
  const operationOf = (response: Response) => response.headers.get("DayByDay-Operation");
  function save(kind: RecordKind, path: string, draft: object, method = "PUT") {
    return transfer(
      path,
      { method, body: JSON.stringify(draft), headers },
      async (response): Promise<Receipt> => {
        // The same title on the same date is one record. The server answers a new one with the one that is there, which
        // does not hold what was typed now.
        if (method === "POST" && existing(response)) throw new ApiFailure(409, "already_exists");
        return { kind, id: await readJson<string>(response), operation: operationOf(response) };
      },
    );
  }
  // Each record is saved or refused alone, so one that changed meanwhile does not stop the others.
  function batch(kind: RecordKind, path: string, items: object[], method = "POST") {
    return transfer(
      path,
      { method, body: JSON.stringify(items), headers },
      async (response): Promise<BatchOutcome> => {
        const results = await readJson<Schema["TaskBatchResultDto"][]>(response);
        return {
          kind,
          operation: operationOf(response),
          problems: items.map((_, index) =>
            results[index]?.ok ? "" : problem(results[index]?.error?.code),
          ),
        };
      },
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
      if (value === undefined || value === "") continue;
      for (const one of Array.isArray(value) ? value : [value]) params.append(key, String(one));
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
    logout: () => send<boolean>("session/logout", undefined, "POST"),
    integrations: (signal: AbortSignal) =>
      send<Integration[]>(
        "integrations",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    // Returns the address of the provider's consent page for the browser to open.
    connectIntegration: (provider: string) =>
      send<string>("integrations/" + encodeURIComponent(provider) + "/connect", undefined, "POST"),
    disconnectIntegration: (provider: string) =>
      send<boolean>("integrations/" + encodeURIComponent(provider), undefined, "DELETE"),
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
    encryption: (signal: AbortSignal) =>
      send<Encryption>(
        "encryption",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    // Creates the key or changes it. The server encrypts everything the user keeps before it answers.
    changeEncryptionKey: () =>
      send<boolean>("encryption/key", undefined, "POST", AbortSignal.timeout(300000)),
    mcpAccess: () => send<McpAccess>("mcp-access"),
    mcpSettings: () => send<McpSettings>("mcp-access/settings"),
    saveMcpSettings: (settings: McpSettings) =>
      send<boolean>("mcp-access/settings", settings, "PUT"),
    oauthRequest: (id: string) =>
      send<Schema["OAuthRequestDto"]>("oauth/requests/" + encodeURIComponent(id)),
    // Returns the address of the client, with a code or an error, for the browser to open.
    decideOAuth: (id: string, decision: Schema["OAuthDecisionDto"]) =>
      send<string>("oauth/requests/" + encodeURIComponent(id), decision),
    oauthConnections: () => send<Schema["OAuthConnectionPageDto"]>("oauth/connections"),
    disconnectOAuth: (id: string) =>
      send<boolean>("oauth/connections/" + encodeURIComponent(id), undefined, "DELETE"),
    setCentralMemory: (id: string, confirmed: boolean) =>
      send<boolean>(
        "oauth/connections/" + encodeURIComponent(id) + "/central-memory",
        { confirmed },
        "PUT",
      ),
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
    setUserRole: (id: string, role: "admin" | "user") =>
      send<boolean>(
        "users/" + encodeURIComponent(id) + "/role",
        { role } satisfies Schema["UserRoleRequestDto"],
        "PUT",
      ),
    // Everyone can remove their own account. The confirmation is their own email.
    removeAccount: (confirmation: string) => send<boolean>("account/removal", { confirmation }),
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
    // The server answers a question that is already saved with that one, which does not hold what was typed now.
    createQuestion: (draft: QuestionDraft) =>
      transfer(
        "questions",
        { method: "POST", body: JSON.stringify(draft), headers },
        async (response) => {
          if (existing(response)) throw new ApiFailure(409, "question_exists");
          return readJson<string>(response);
        },
      ),
    updateQuestion: ({ id, version }: Question, draft: QuestionDraft) =>
      send<boolean>("questions/" + encodeURIComponent(id), { ...draft, version }, "PUT"),
    tagQuestions: (changes: { item: Question; tags: string[] }[]) =>
      batch(
        "question",
        "questions/batch",
        changes.map(({ item: { id, question, answer, version }, tags }) => ({
          id,
          entry: { question, answer, tags, version },
        })) satisfies Schema["QuestionBatchUpdateItemDto"][],
        "PUT",
      ),
    deleteQuestion: ({ id, version }: Question) =>
      send<boolean>(
        "questions/" + encodeURIComponent(id) + "?version=" + version,
        undefined,
        "DELETE",
      ),
    // Finds a word in tasks, events and questions at once, or only in some of them. Events are those of 62 days, which
    // start today or on another date.
    search: (
      query: string,
      zone: string,
      signal: AbortSignal,
      only: { types?: readonly ("tasks" | "events" | "questions")[]; from?: string } = {},
    ) =>
      filtered<Schema["SearchEverythingDto"]>(
        "overview/search",
        { query, zone, limit: searchLimit, ...only },
        signal,
      ),
    activity: ({ target, search, ...filters }: ActivityFilters, signal: AbortSignal) =>
      // Typed text and record identifiers travel in headers so they stay out of request URLs.
      filtered<ActivityPage>("activity", filters, signal, {
        ...(target !== undefined && { "DayByDay-Target": target }),
        ...(search && { "DayByDay-Search": search }),
      }),
    appendActivity: (data: ActivityAppend) => send<string>("activity", data),
    task: (id: string, signal: AbortSignal) =>
      send<Schema["TaskDto"]>(
        "planning/tasks/find/" + encodeURIComponent(id),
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
        "planning/tasks",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(30000)]),
      ),
    taskOccurrences: (from: string, to: string, signal: AbortSignal) =>
      send<Schema["TaskOccurrencePageDto"]>(
        "planning/tasks/occurrences?" + new URLSearchParams({ from, to }),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(30000)]),
      ),
    setTaskCompletion: ({ id, etag, listId, dueDate }: Item, completed: boolean) =>
      save("task", "planning/tasks/" + encodeURIComponent(id) + "/completion", {
        etag,
        listId,
        dueDate,
        completed,
      } satisfies Schema["TaskCompletionRequestDto"]),
    setEventCompletion: (id: string, etag: string, completed: boolean) =>
      save("event", "planning/calendar/" + encodeURIComponent(id) + "/completion", {
        etag,
        completed,
      } satisfies Schema["CalendarCompletionRequestDto"]),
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
        const created = {
          ...draft,
          ...(item.deadline && { deadline: item.deadline }),
          ...(parentId && { parentId }),
          ...(options.recurrence &&
            options.recurrence !== "none" && { recurrence: options.recurrence }),
          ...(options.reminders && { reminders: options.reminders }),
        } satisfies Schema["TaskCreateRequestDto"];
        return save("task", "planning/tasks", created, "POST");
      }
      // A status or schedule edit must never set or clear a deadline.
      return save("task", "planning/tasks/" + encodeURIComponent(id), {
        ...draft,
        etag,
        ...(changedDeadline && { deadline: changedDeadline }),
        clearDeadline: changedDeadline === null,
        ...options,
      } satisfies Schema["TaskUpdateRequestDto"]);
    },
    // Changes the same fields of several tasks and leaves their other fields as they are.
    patchTasks: (items: Item[], change: Schema["TaskPatchDto"]) =>
      batch(
        "task",
        "planning/tasks/batch",
        items.map(({ id, etag }) => ({
          id,
          task: { ...change, etag },
        })) satisfies Schema["TaskPatchItemDto"][],
        "PATCH",
      ),
    deleteTasks: (items: Item[]) =>
      batch(
        "task",
        "planning/tasks/batch/delete",
        items.map(({ id, listId, etag }) => ({
          id,
          listId,
          etag,
        })) satisfies Schema["TaskBatchDeleteItemDto"][],
      ),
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
        "planning/tasks/" + encodeURIComponent(id) + "?" + new URLSearchParams({ listId }),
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
        ? save("event", "planning/calendar/" + encodeURIComponent(draft.id), draft)
        : save("event", "planning/calendar", draft, "POST"),
    messageNotifications: (signal: AbortSignal) =>
      send<MessageNotification[]>(
        "messages/notifications",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    markNotificationsRead: (ids: string[]) =>
      send<boolean>(
        "messages/notifications/read",
        { ids } satisfies Schema["MessageNotificationsReadRequestDto"],
        "PUT",
      ),
    messageAi: (signal: AbortSignal) =>
      send<MessageAi>("messages/settings/ai", undefined, "GET", signal),
    saveMessageAi: (data: MessageAiRequest) => send<boolean>("messages/settings/ai", data, "PUT"),
    saveMessageRetention: (data: Schema["MessageRetentionRequestDto"]) =>
      send<boolean>("messages/settings/retention", data, "PUT"),
    messageActivity: (signal: AbortSignal) =>
      send<MessageActivity>("messages/settings/activity", undefined, "GET", signal),
    keepMailbox: (id: string, data: Schema["MailboxKeepRequestDto"]) =>
      send<boolean>("messages/mailboxes/" + encodeURIComponent(id) + "/keep", data, "PUT"),
    checkMailbox: (id: string) =>
      send<boolean>("messages/mailboxes/" + encodeURIComponent(id) + "/check", undefined, "POST"),
    importMailbox: (id: string, data: Schema["MailboxImportRequestDto"]) =>
      send<string>("messages/mailboxes/" + encodeURIComponent(id) + "/import", data),
    cancelMailboxImport: (id: string) =>
      send<boolean>(
        "messages/mailboxes/" + encodeURIComponent(id) + "/import",
        undefined,
        "DELETE",
      ),
    clearMailbox: (id: string) =>
      send<boolean>(
        "messages/mailboxes/" + encodeURIComponent(id) + "/messages",
        undefined,
        "DELETE",
      ),
    reprocessMessages: (request: Schema["MessageReplayRequestDto"]) =>
      send<Schema["MessageReplayReport"]>(
        "messages/reprocess",
        request,
        "POST",
        AbortSignal.timeout(300000),
      ),
    messages: (signal: AbortSignal) =>
      send<MessageStatus>(
        "messages",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    startSmsVerification: (draft: Schema["SmsVerificationRequestDto"]) =>
      send<string>("messages/sms/verifications", draft),
    resendSmsVerification: (id: string) =>
      send<boolean>(
        "messages/sms/verifications/" + encodeURIComponent(id) + "/resend",
        undefined,
        "POST",
      ),
    // False for a wrong code.
    checkSmsVerification: (id: string, draft: Schema["SmsVerificationCheckRequestDto"]) =>
      send<boolean>("messages/sms/verifications/" + encodeURIComponent(id) + "/check", draft),
    disconnectSmsPhone: () => send<boolean>("messages/sms/phone", undefined, "DELETE"),
    saveSmsSettings: (draft: SmsSettings) => send<boolean>("messages/sms/settings", draft, "PUT"),
    messageRecord: (kind: string, id: string, signal: AbortSignal) =>
      send<MessageRecord>(
        "messages/records/" + encodeURIComponent(kind) + "/" + encodeURIComponent(id),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    setMessageReminder: (kind: string, id: string, draft: Schema["MessageReminderRequestDto"]) =>
      send<boolean>(
        "messages/records/" + encodeURIComponent(kind) + "/" + encodeURIComponent(id) + "/reminder",
        draft,
        "PUT",
      ),
    // Shows a message as it would be sent. It saves and sends nothing.
    previewSms: async (sms: SmsPreviewRequest) => {
      const result = await send<Schema["MessagePreviewResultDto"]>("messages/preview", {
        sms,
      } satisfies Schema["MessagePreviewRequestDto"]);
      if (!result.sms) throw new ApiFailure(503);
      return result.sms;
    },
    sendEmail: (draft: Schema["MessageComposeRequestDto"]) =>
      send<Schema["MessageSendResultDto"]>("messages", draft),
    replyMessage: (id: string, draft: Schema["MessageReplyRequestDto"]) =>
      send<Schema["MessageSendResultDto"]>("messages/" + encodeURIComponent(id) + "/reply", draft),
    forwardEmail: (id: string, draft: Schema["MessageForwardRequestDto"]) =>
      send<Schema["MessageSendResultDto"]>(
        "messages/" + encodeURIComponent(id) + "/forward",
        draft,
      ),
    deleteMessageThread: (id: string) =>
      send<boolean>("messages/threads/" + encodeURIComponent(id), undefined, "DELETE"),
    changeMailboxMessage: (id: string, change: Schema["MailboxChangeRequestDto"]) =>
      send<boolean>("messages/" + encodeURIComponent(id) + "/mailbox", change, "PATCH"),
    messageFile: (id: string, fileId: string) =>
      send<Schema["EmailAttachmentContentDto"]>(
        "messages/" + encodeURIComponent(id) + "/files/" + encodeURIComponent(fileId),
      ),
    messageDrafts: (
      filters: { channel?: string; accountId?: string; offset: number; limit: number },
      signal: AbortSignal,
    ) => filtered<Schema["MessageDraftPageDto"]>("messages/drafts", filters, signal),
    updateMessagePerson: (id: string, draft: Schema["MessageParticipantUpdateRequestDto"]) =>
      send<boolean>("messages/people/" + encodeURIComponent(id), draft, "PUT"),
    removeMessagePerson: (id: string) =>
      send<boolean>("messages/people/" + encodeURIComponent(id), undefined, "DELETE"),
    smsConsents: (id: string, signal: AbortSignal) =>
      send<Schema["SmsConsentDto"][]>(
        "messages/sms/people/" + encodeURIComponent(id) + "/consents",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    recordSmsConsent: (id: string, draft: Schema["SmsConsentRequestDto"]) =>
      send<string>("messages/sms/people/" + encodeURIComponent(id) + "/consents", draft),
    // Everybody that the user blocked, also after their conversations are gone.
    blockedPeople: (signal: AbortSignal) =>
      send<MessagePerson[]>("messages/people/blocked", undefined, "GET", signal),
    // Nothing that a blocked person writes is kept.
    blockMessagePerson: (id: string, blocked: boolean) =>
      send<boolean>("messages/people/" + encodeURIComponent(id) + "/block", {
        blocked,
      } satisfies Schema["MessageBlockRequestDto"]),
    messageThreads: ({ search, ...filters }: MessageThreadFilters, signal: AbortSignal) =>
      // A name or a word of a message travels in a header, so it stays out of request addresses. A header holds plain
      // ASCII, so the words are escaped.
      filtered<Schema["MessageThreadPageDto"]>(
        "messages/threads",
        filters,
        signal,
        search ? { "DayByDay-Search": encodeURIComponent(search) } : undefined,
      ),
    messageThread: (id: string, signal: AbortSignal, offset = 0) =>
      send<MessageThread>(
        "messages/threads/" + encodeURIComponent(id) + (offset ? "?offset=" + offset : ""),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    changeMessageThread: (id: string, change: Schema["MessageThreadChangeRequestDto"]) =>
      send<boolean>("messages/threads/" + encodeURIComponent(id), change, "PATCH"),
    // Puts one more task or event next to the one with which the conversation began, or takes it away. Nothing is sent.
    linkMessageThread: (id: string, kind: string, itemId: string, linked: boolean) =>
      send<boolean>(
        `messages/threads/${encodeURIComponent(id)}/items/${encodeURIComponent(kind)}/${encodeURIComponent(itemId)}`,
        { linked } satisfies Schema["MessageLinkRequestDto"],
        "PUT",
      ),
    replyMessageThread: (id: string, text: string, approval: string) =>
      send<Schema["MessageSendResultDto"]>(
        "messages/threads/" + encodeURIComponent(id) + "/reply",
        {
          text,
          approval,
          preview: false,
        } satisfies Schema["MessageReplyRequestDto"],
      ),
    messageReviews: (offset: number, limit: number, signal: AbortSignal) =>
      filtered<Schema["MessageReviewPageDto"]>("messages/reviews", { offset, limit }, signal),
    reviewMessage: (id: string) =>
      send<boolean>("messages/" + encodeURIComponent(id) + "/review", undefined, "POST"),
    // The version is the one of the task or event that the person saw beside the suggestion.
    decideMessageSuggestion: (id: string, apply: boolean, version: string | null) =>
      transfer(
        "messages/" + encodeURIComponent(id) + "/suggestion",
        {
          method: "POST",
          headers,
          body: JSON.stringify({ apply, version } satisfies Schema["MessageSuggestionRequestDto"]),
        },
        async (response) => {
          await readJson<boolean>(response);
          return operationOf(response);
        },
      ),
    messageDelivery: (id: string, signal: AbortSignal) =>
      send<Schema["MessageDeliveryDto"]>(
        "messages/" + encodeURIComponent(id) + "/delivery",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    // A saved message with its final text and the approval that belongs to it.
    messageDraft: (id: string, signal: AbortSignal) =>
      send<Schema["MessageDraftDto"]>(
        "messages/drafts/" + encodeURIComponent(id),
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    createMessageDraft: (draft: Schema["MessageDraftRequestDto"]) =>
      send<Schema["MessageDraftResultDto"]>("messages/drafts", draft),
    updateMessageDraft: (id: string, draft: Schema["MessageDraftUpdateRequestDto"]) =>
      send<Schema["MessageDraftResultDto"]>(
        "messages/drafts/" + encodeURIComponent(id),
        draft,
        "PUT",
      ),
    deleteMessageDraft: (id: string) =>
      send<boolean>("messages/drafts/" + encodeURIComponent(id), undefined, "DELETE"),
    // The approval names the message that the person saw. The server refuses it for any other text.
    sendMessageDraft: (id: string, approval: string) =>
      send<Schema["MessageSendResultDto"]>("messages/drafts/" + encodeURIComponent(id) + "/send", {
        approval,
      } satisfies Schema["MessageSendRequestDto"]),
    // OpenAI may read what arrived, and each text can wait 45 seconds for it.
    runSms: () => send<boolean>("messages/run", undefined, "POST", AbortSignal.timeout(120000)),
    simulateSms: (draft: Schema["SmsSimulationRequestDto"]) =>
      send<boolean>("messages/sms/simulation/inbound", draft, "POST", AbortSignal.timeout(120000)),
    adminSms: () => send<SmsAdmin>("admin/messages/sms"),
    createSmsLine: (draft: Schema["SmsLineRequestDto"]) =>
      send<string>("admin/messages/sms/lines", draft),
    updateSmsLine: (id: string, draft: Schema["SmsLineUpdateRequestDto"]) =>
      send<boolean>("admin/messages/sms/lines/" + encodeURIComponent(id), draft, "PUT"),
    assignSmsLine: (id: string, draft: Schema["SmsAssignmentRequestDto"]) =>
      send<boolean>(
        "admin/messages/sms/lines/" + encodeURIComponent(id) + "/assignment",
        draft,
        "PUT",
      ),
    endSmsAssignment: (id: string) =>
      send<boolean>(
        "admin/messages/sms/lines/" + encodeURIComponent(id) + "/assignment",
        undefined,
        "DELETE",
      ),
    releaseSms: () => send<boolean>("admin/messages/sms/release", undefined, "POST"),
    recordSmsCharge: (draft: Schema["SmsChargeRequestDto"]) =>
      send<boolean>("admin/messages/sms/charges", draft, "PUT"),
    maintainSms: () => send<boolean>("admin/messages/sms/maintenance", undefined, "POST"),
    openAi: (signal: AbortSignal) =>
      send<OpenAiStatus>(
        "openai",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    checklist: (taskId: string, signal: AbortSignal) =>
      send<Schema["ChecklistDto"]>(
        "planning/tasks/" + encodeURIComponent(taskId) + "/items",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    addChecklistItem: (taskId: string, text: string, etag?: string) =>
      send<string>(
        "planning/tasks/" + encodeURIComponent(taskId) + "/items",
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
        "planning/tasks/" + encodeURIComponent(taskId) + "/items/" + encodeURIComponent(itemId),
        change,
        "PATCH",
      ),
    deleteChecklistItem: (taskId: string, itemId: string) =>
      send<boolean>(
        "planning/tasks/" + encodeURIComponent(taskId) + "/items/" + encodeURIComponent(itemId),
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
    // Takes back every record of the operation, or none of them when one changed afterwards.
    undoChange: (kind: RecordKind, operation: string) =>
      send<Schema["UndoResultDto"]>(
        "planning/history/undo?" + new URLSearchParams({ kind, operation }),
        undefined,
        "POST",
      ).catch((error: unknown) => {
        throw error instanceof ApiFailure && error.code === "revision_conflict"
          ? new ApiFailure(error.status, "undo_conflict")
          : error;
      }),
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
    importProvider: () =>
      send<Schema["ImportReportDto"]>(
        "planning/sync/import",
        undefined,
        "POST",
        AbortSignal.timeout(300000),
      ),
    syncRun: () =>
      send<Schema["SyncReportDto"]>(
        "planning/sync/run",
        undefined,
        "POST",
        AbortSignal.timeout(300000),
      ),
    syncConflicts: (signal: AbortSignal) =>
      send<Schema["SyncConflictPageDto"]>(
        "planning/sync/conflicts",
        undefined,
        "GET",
        AbortSignal.any([signal, AbortSignal.timeout(10000)]),
      ),
    resolveConflict: (kind: string, id: string, keep: "mine" | "theirs") =>
      send<boolean>(
        `planning/sync/conflicts/${encodeURIComponent(kind)}/${encodeURIComponent(id)}?` +
          new URLSearchParams({ keep }),
        undefined,
        "POST",
      ),
    deleteEvents: (items: CalendarRecord[]) =>
      batch(
        "event",
        "planning/calendar/batch/delete",
        items.map(({ id, etag }) => ({
          id,
          etag,
        })) satisfies Schema["CalendarBatchDeleteItemDto"][],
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
