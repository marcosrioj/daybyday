using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Common.Infrastructure.ApiErrorHandling;

// Maps internal error codes to the stable codes and readable messages returned to automated clients.
public static class ApiErrorCatalog
{
    public const string ValidationError = "VALIDATION_ERROR";
    public const string NotFound = "NOT_FOUND";
    public const string TaskNotFound = "TASK_NOT_FOUND";
    public const string EtagConflict = "ETAG_CONFLICT";
    public const string VersionConflict = "VERSION_CONFLICT";
    public const string RateLimited = "RATE_LIMITED";
    public const string DescriptionTooLong = "DESCRIPTION_TOO_LONG";
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
    public const string ProviderError = "PROVIDER_ERROR";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string IdempotencyKeyInProgress = "IDEMPOTENCY_KEY_IN_PROGRESS";
    public const string CursorExpired = "CURSOR_EXPIRED";
    public const string TaskListNotEmpty = "TASK_LIST_NOT_EMPTY";
    public const string LimitReached = "LIMIT_REACHED";
    public const string ContextRequired = "CONTEXT_REQUIRED";
    public const string ApprovalRequired = "APPROVAL_REQUIRED";
    public const string MessageBlocked = "MESSAGE_BLOCKED";
    public const string Unsupported = "UNSUPPORTED";
    public const string InternalError = "INTERNAL_ERROR";

    public const string DefaultMessage = "Tool failed. Check the current state before retrying.";

    // conflict names the code for a stale record: ETAG_CONFLICT for tasks and events, VERSION_CONFLICT for questions.
    public static ApiErrorBody Describe(System.Exception error, string conflict = EtagConflict)
    {
        if (error is not ApiErrorException api)
        {
            return new(InternalError, DefaultMessage);
        }

        ApiErrorBody Provider(string message, string reason) =>
            new(ProviderError, message, With(api, ("reason", reason)));

        return api.Message switch
        {
            "access_denied" => new(Unauthorized, "Access was denied. Connect to DayByDay again."),
            "insufficient_scope" => new(
                Forbidden,
                "This connection does not allow the tool. Ask the user to connect again with that permission.",
                api.Details
            ),
            "context_required" => new(
                ContextRequired,
                $"Nothing was saved. Read the user's memory before you write: look for the subject in their questions and answers with {api.Details?.GetValueOrDefault("tool")}, then repeat this call.",
                api.Details
            ),
            "rate_limit" => new(
                RateLimited,
                "The request limit was reached. Wait for retryAfterSeconds before retrying.",
                api.Details
            ),
            "provider_disconnected" => Provider("The account is not connected.", "disconnected"),
            "provider_reconnect" => Provider(
                "The provider asks the user to connect the account again under Settings → Integrations.",
                "reconnect"
            ),
            "email_disconnected" => Provider(
                "No mailbox is connected. The user must allow mail under Settings → Integrations.",
                "disconnected"
            ),
            "email_send_unconfirmed" => Provider(
                "The provider did not confirm the message. Check the sent mail before trying again.",
                "unconfirmed"
            ),
            "invalid_email_attachment" => Invalid(api, "An attachment was rejected."),
            "blocked_email_attachment" => Invalid(
                api,
                "The mail provider blocks this file type. Send the content in another format."
            ),
            "email_attachments_too_large" => Invalid(
                api,
                "The attachments exceed the limit. Send fewer or smaller files, or forward without the original attachments."
            ),
            "email_modify_denied" => Provider(
                "Managing mail is not allowed. The user must connect again under Settings → Integrations and allow DayByDay to manage drafts, labels and mail.",
                "denied"
            ),
            "invalid_message" => Invalid(api, "The message was rejected."),
            "invalid_email_label" => Invalid(api, "The label was rejected."),
            "email_label_exists" => Invalid(
                api,
                "A label with this name already exists. Use messages_labels_list to find it."
            ),
            "invalid_page" => Invalid(api, "The page was rejected."),
            "invalid_mcp" or "invalid_input" or "request_too_large" => Invalid(
                api,
                "The request was malformed or too large. Send one JSON-RPC message of at most the documented size."
            ),
            "invalid_arguments" => Invalid(api, "An argument was rejected."),
            "invalid_detail" => Invalid(api, "The detail was rejected."),
            "invalid_idempotency_key" => Invalid(api, "The idempotencyKey was rejected."),
            "invalid_batch" => Invalid(api, "The batch was rejected."),
            "invalid_cursor" => new(
                CursorExpired,
                "The cursor was not issued by changes_since or is not usable. Call it again without a cursor to restart.",
                api.Details
            ),
            "invalid_filter" => Invalid(api, "A filter was rejected."),
            "description_too_long" => new(
                DescriptionTooLong,
                "The description is longer than the limit. Shorten it.",
                api.Details
            ),
            "idempotency_key_reused" => new(
                IdempotencyKeyReused,
                "This idempotencyKey was already used with a different request. Use a new key for a new request.",
                api.Details
            ),
            "idempotency_key_pending" => new(
                IdempotencyKeyInProgress,
                "An earlier call with this idempotencyKey has no confirmed result. Check the current state first. Only when nothing came of it, create or send it again with a new key.",
                api.Details
            ),
            "idempotency_unavailable" => new(
                InternalError,
                "The idempotency record could not be saved, so nothing was sent. Try again.",
                api.Details
            ),
            "cursor_expired" => new(
                CursorExpired,
                "The cursor expired. Call changes_since again without a cursor to restart.",
                api.Details
            ),
            "task_missing" => new(TaskNotFound, "Task not found.", api.Details),
            "task_list_not_empty" => new(
                TaskListNotEmpty,
                "The list still holds tasks. Send moveToListId to move them or deleteTasks true to delete them. details.taskCount says how many.",
                api.Details
            ),
            "invalid_task_list" => Invalid(api, "The list request was rejected."),
            "task_limit" or "event_limit" or "question_limit" => new(
                LimitReached,
                "The user holds as many records of this kind as the limit allows. The user can delete some, or an admin can raise the limit.",
                api.Details
            ),
            "task_read_only" or "event_read_only" => new(
                Forbidden,
                "This record is read-only here. It can change only where it was made.",
                With(api, ("reason", "read_only"))
            ),
            "nothing_to_undo" => new(NotFound, "There is no change to undo for this request.", api.Details),
            "provider_denied" => Provider("The provider refused the request for this record.", "denied"),
            "email_missing" => new(
                NotFound,
                "The mailbox has no such message, conversation, draft, label or attachment.",
                api.Details
            ),
            "email_denied" => Provider(
                "The mail provider refused the request. Check that the action is allowed for this item.",
                "denied"
            ),
            "email_busy" => Provider("The mail provider is busy. Wait before trying again.", "busy"),
            "email_unavailable" => Provider(
                "The mail provider did not answer. Check the current state before trying again.",
                "unavailable"
            ),
            "message_approval_required" => new(
                ApprovalRequired,
                "Nothing was sent. Show the user the text, recipient and cost in details, and repeat the call with details.approval once they agree.",
                api.Details
            ),
            "message_approval_changed" => new(
                ApprovalRequired,
                "Nothing was sent, because the message is not the one that was approved. "
                    + (
                        api.Details == null
                            ? "Ask for a preview, or read the draft again, and show it to the user."
                            : "Show the user the one in details and ask again."
                    ),
                api.Details
            ),
            "message_draft_limit" => new(
                LimitReached,
                "The user holds as many drafts as the limit allows. They can send or delete some.",
                api.Details
            ),
            "message_participant_limit" => new(
                LimitReached,
                "The user keeps as many phone numbers as the limit allows. They can remove some in DayByDay.",
                api.Details
            ),
            "message_link_limit" => new(
                LimitReached,
                "The conversation is linked to as many tasks and events as the limit allows. Take a link away first.",
                api.Details
            ),
            "message_first_record" => new(
                ValidationError,
                "The conversation began about this task or event, so the link stays.",
                With(api, ("field", "itemId"))
            ),
            "sms_own_number" => new(
                ValidationError,
                "This is the number of the user's own phone. A message goes to somebody else.",
                With(api, ("field", "number"))
            ),
            "message_record_missing" => new(
                NotFound,
                "The planner has no such task or event. Read it again and send its ID.",
                api.Details
            ),
            "message_list_missing" => new(
                NotFound,
                "The task list that the user chose for new tasks is gone. They choose another one under Settings → Messages.",
                api.Details
            ),
            "message_participant_missing" => new(
                NotFound,
                "The user has no such participant. Read their IDs with messages_status, or send number for somebody new.",
                api.Details
            ),
            "message_thread_missing" => new(NotFound, "Conversation not found.", api.Details),
            "message_draft_missing" => new(NotFound, "Draft not found.", api.Details),
            "message_missing" => new(NotFound, "Message not found.", api.Details),
            "email_file_missing" => new(
                NotFound,
                "The file is not there any more, so nothing was read or sent. Send it again.",
                api.Details
            ),
            "email_draft_gone" => new(
                NotFound,
                "The mailbox does not have this draft any more, because it was sent or deleted there. Create a new one.",
                api.Details
            ),
            // A message from the wrong address cannot be taken back, so nothing is chosen for the user.
            "message_account_required" => new(
                ValidationError,
                "The user has several accounts that could do this. Ask them which one, and send its accountId from details.choices.",
                api.Details
            ),
            "message_account_missing" => new(
                NotFound,
                "The user has no such account. Read their accounts with messages_status.",
                With(api, ("field", "accountId"))
            ),
            "message_account_mismatch" => new(
                ValidationError,
                "The message or draft belongs to another account, and only that one answers or sends it. Leave accountId out.",
                With(api, ("field", "accountId"))
            ),
            "message_unsupported" => new(
                Unsupported,
                "This account or channel cannot do that. messages_status lists what each account can do.",
                api.Details
            ),
            "message_suggestion_closed" => new(
                conflict,
                "The user already decided about this suggested change.",
                api.Details
            ),
            var code when BlockedReason(code, api) is { } reason => new(
                MessageBlocked,
                $"Nothing was sent. {BlockedRule(reason)}",
                With(api, ("reason", reason))
            ),
            "interaction_not_found" => new(NotFound, "Interaction not found.", api.Details),
            "encryption_unavailable" => new(
                InternalError,
                "The user's records cannot be decrypted, so nothing was read or changed. Whoever runs DayByDay must check its installation key.",
                api.Details
            ),
            "backup_busy" => new(
                InternalError,
                "The user is restoring a backup or changing their encryption key. Nothing was read or changed. Try again in a minute.",
                api.Details
            ),
            _ => api.Status switch
            {
                409 => new(conflict, "The record changed. Refresh before retrying.", api.Details),
                404 => new(NotFound, "Record not found.", api.Details),
                403 => new(Forbidden, "This action is not allowed.", api.Details),
                400 or 422 => Invalid(api, "The request was rejected."),
                _ when IsProvider(api.Message) => Provider(DefaultMessage, Reason(api)),
                _ => new(InternalError, DefaultMessage, api.Details),
            },
        };
    }

    // The rule belongs in the message as well, because a client may show nothing else. The activity log keeps the
    // message, so the field, which can be a name the caller made up, stays in the details.
    private static ApiErrorBody Invalid(ApiErrorException api, string message) =>
        new(
            ValidationError,
            api.Details?.GetValueOrDefault("reason") is string reason ? $"{message} {reason}" : message,
            api.Details
        );

    // Why a message cannot go out. A blocked one names its reason itself.
    private static string? BlockedReason(string code, ApiErrorException api) =>
        code switch
        {
            "message_blocked" => api.Details?.GetValueOrDefault("reason") as string ?? "unavailable",
            "sms_disabled" => "disabled",
            "sms_stopped" => "stopped",
            "messages_key_required" => "no_key",
            "sms_number_required" => "no_number",
            "sms_phone_required" => "no_phone",
            "message_occurrence_required" => "choose_occurrence",
            "message_own_thread" => "own_conversation",
            "message_draft_sent" => "already_sent",
            "sms_opted_out" => "opted_out",
            _ => null,
        };

    private static string BlockedRule(string reason) =>
        reason switch
        {
            "disabled" => "Text messages are off in this installation, and only an admin can turn them on.",
            "stopped" => "An admin stopped every text message for now.",
            "no_key" => "The user must create their encryption key first, under Settings → Encryption.",
            "no_number" => "The user has no service number. An admin assigns one.",
            "no_phone" => "The user must connect their phone first, under Settings → Messages.",
            "no_sender" =>
                "The user must enter their first and last name for messages to other people, under Settings → Messages.",
            "choose_occurrence" => "The event repeats. Send the ID of one occurrence.",
            "own_conversation" =>
                "This conversation is between the user and DayByDay and has no participant.",
            "already_sent" => "This draft was sent before. Read its state with messages_get.",
            "closed" => "The conversation is closed, or the appointment is over.",
            "opted_out" => "The person opted out. Never look for another way to reach them.",
            "declined" =>
                "The participant wanted no more messages. Only their own new agreement in writing counts. Never look for another way to reach them.",
            "no_consent" =>
                "The participant has no written consent on record, and the user did not take the responsibility for texting people without it. Only the user can do either, in DayByDay.",
            "unanswered" =>
                "The participant never agreed to messages and has not answered the last ones. Wait for their answer.",
            "no_text" =>
                "The participant never agreed to messages, so the message needs words of its own. Ask the user what to write.",
            "not_enabled" => "An admin has not turned on messages of this kind.",
            "country" => "Messages to this number are not allowed.",
            "sends_only" => "This sender is a company's short code or name. It takes no answers by text.",
            "person_blocked" => "The user blocked this person. Only the user can end that, in DayByDay.",
            "too_long" => "The message needs too many segments. Shorten it.",
            _ => "Read messages_status for what is missing.",
        };

    private static bool IsProvider(string code) =>
        code.StartsWith("provider_", StringComparison.Ordinal)
        || code.StartsWith("email_", StringComparison.Ordinal)
        || code.StartsWith("openai_", StringComparison.Ordinal);

    private static string Reason(ApiErrorException api) =>
        api.Message switch
        {
            var code when code.EndsWith("_busy", StringComparison.Ordinal) => "busy",
            var code when code.EndsWith("_reconnect", StringComparison.Ordinal) => "reconnect",
            _ => "unavailable",
        };

    private static Dictionary<string, object?> With(
        ApiErrorException api,
        params (string Key, object? Value)[] extra
    )
    {
        var details = api.Details?.ToDictionary(pair => pair.Key, pair => pair.Value) ?? [];
        foreach (var (key, value) in extra)
        {
            details.TryAdd(key, value);
        }
        return details;
    }
}
