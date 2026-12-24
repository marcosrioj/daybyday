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
            "mail_disconnected" => Provider(
                "No mailbox is connected. The user must allow mail under Settings → Integrations.",
                "disconnected"
            ),
            "mail_send_unconfirmed" => Provider(
                "The provider did not confirm the message. Check the sent mail before trying again.",
                "unconfirmed"
            ),
            "invalid_mail_attachment" => Invalid(api, "An attachment was rejected."),
            "blocked_mail_attachment" => Invalid(
                api,
                "The mail provider blocks this file type. Send the content in another format."
            ),
            "mail_attachments_too_large" => Invalid(
                api,
                "The attachments exceed 10 files or 10 MiB in total. Send fewer or smaller files, or forward without the original attachments."
            ),
            "mail_modify_denied" => Provider(
                "Managing mail is not allowed. The user must connect again under Settings → Integrations and allow DayByDay to manage drafts, labels and mail.",
                "denied"
            ),
            "invalid_mail" => Invalid(api, "The email request was rejected."),
            "invalid_mail_label" => Invalid(api, "The label was rejected."),
            "mail_label_exists" => Invalid(
                api,
                "A label with this name already exists. Use mail_labels_list to find it."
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
                "An earlier call with this idempotencyKey has no confirmed result. Check the current state before creating the record again, then use a new key.",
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
            "mail_missing" => new(
                NotFound,
                "The mailbox has no such message, conversation, draft, label or attachment.",
                api.Details
            ),
            "mail_denied" => Provider(
                "The mail provider refused the request. Check that the action is allowed for this item.",
                "denied"
            ),
            "mail_busy" => Provider("The mail provider is busy. Wait before trying again.", "busy"),
            "mail_unavailable" => Provider(
                "The mail provider did not answer. Check the current state before trying again.",
                "unavailable"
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

    private static bool IsProvider(string code) =>
        code.StartsWith("provider_", StringComparison.Ordinal)
        || code.StartsWith("mail_", StringComparison.Ordinal)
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
