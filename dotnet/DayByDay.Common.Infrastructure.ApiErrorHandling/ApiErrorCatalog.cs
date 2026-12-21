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
    public const string InternalError = "INTERNAL_ERROR";

    public const string DefaultMessage = "Tool failed. Check the current state before retrying.";

    // conflict names the code for a stale record: ETAG_CONFLICT for Google records, VERSION_CONFLICT for questions.
    public static ApiErrorBody Describe(System.Exception error, string conflict = EtagConflict)
    {
        if (error is not ApiErrorException api)
        {
            return new(InternalError, DefaultMessage);
        }

        ApiErrorBody Provider(string message, string reason) =>
            new(ProviderError, message, With(api, ("provider", ProviderOf(api.Message)), ("reason", reason)));

        return api.Message switch
        {
            "access_denied" => new(Unauthorized, "Access was denied. Check the MCP key."),
            "insufficient_scope" => new(
                Forbidden,
                "This key does not allow the tool. Ask the owner to change its permissions.",
                api.Details
            ),
            "rate_limit" => new(
                RateLimited,
                "The request limit was reached. Wait for retryAfterSeconds before retrying.",
                api.Details
            ),
            "google_tasks_disconnected" => Provider("Google Tasks disconnected.", "disconnected"),
            "gmail_disconnected" => Provider(
                "Gmail is not connected. The owner must allow Gmail in Settings.",
                "disconnected"
            ),
            "gmail_send_unconfirmed" => Provider(
                "Gmail did not confirm the message. Check Sent mail before trying again.",
                "unconfirmed"
            ),
            "invalid_mail_attachment" => Invalid(
                api,
                "An attachment was rejected. Give each file a name without quotes or slashes and exactly one of text or standard base64 content, with at most 10 files."
            ),
            "blocked_mail_attachment" => Invalid(
                api,
                "Gmail blocks this file type. Send the content in another format."
            ),
            "mail_attachments_too_large" => Invalid(
                api,
                "The attachments exceed 10 files or 10 MiB in total. Send fewer or smaller files, or forward without the original attachments."
            ),
            "gmail_modify_denied" => Provider(
                "Gmail management is not allowed. The owner must sign in again under Settings → Google and allow DayByDay to manage drafts, labels and mail.",
                "denied"
            ),
            "invalid_mail" => Invalid(
                api,
                "The email request was rejected. Check the IDs, addresses, subject, text and changes requested."
            ),
            "invalid_mail_label" => Invalid(
                api,
                "The label was rejected. Use a user label ID such as Label_1, a name without leading or trailing spaces or slashes, Gmail's visibility values and #rrggbb colours from its palette."
            ),
            "mail_label_exists" => Invalid(
                api,
                "A Gmail label with this name already exists. Use mail_labels_list to find it."
            ),
            "invalid_page" => Invalid(
                api,
                "Use an offset of 0 or more and a limit from 1 to 100 (1 to 50 for Gmail), and a pageToken from Gmail."
            ),
            "invalid_mcp" or "invalid_input" => Invalid(
                api,
                "The request was malformed or too large. Send one JSON-RPC message of at most the documented size."
            ),
            "invalid_arguments" => Invalid(
                api,
                "An argument is unknown, null or misspelled. Check the input schema from tools/list."
            ),
            "invalid_detail" => Invalid(
                api,
                "Supply a detail of 1–2,000 characters that explains the request and holds no credentials."
            ),
            "invalid_idempotency_key" => Invalid(
                api,
                "Use an idempotencyKey of 1–128 visible ASCII characters."
            ),
            "invalid_batch" => Invalid(api, "A batch needs between 1 and 100 items."),
            "invalid_zone" => Invalid(api, "Use an IANA time zone such as America/Toronto."),
            "invalid_cursor" => new(
                CursorExpired,
                "The cursor was not issued by changes_since or is not usable. Call it again without a cursor to restart.",
                api.Details
            ),
            "invalid_filter" => Invalid(api, "A filter was rejected. Check the field named in details."),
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
            "google_task_missing" => new(TaskNotFound, "Task not found.", api.Details),
            "task_list_not_empty" => new(
                TaskListNotEmpty,
                "The list still holds tasks. Send moveToListId to move them or deleteTasks true to delete them. details.taskCount says how many.",
                api.Details
            ),
            "invalid_task_list" => Invalid(
                api,
                "The list request was rejected. Check details.field and details.reason."
            ),
            "invalid_sync_resolution" => Invalid(
                api,
                "Use kind task or event, the record ID from sync_conflicts and keep mine or google."
            ),
            "sync_conflict_missing" => new(
                NotFound,
                "This record has no open conflict. Call sync_conflicts to list the current ones.",
                api.Details
            ),
            "gmail_missing" => new(
                NotFound,
                "Gmail could not find this message, conversation, draft, label or attachment.",
                With(api, ("provider", "gmail"))
            ),
            "gmail_denied" => Provider(
                "Gmail refused the request. Check that the action is allowed for this item.",
                "denied"
            ),
            "gmail_busy" => Provider("Gmail is busy. Wait before trying again.", "busy"),
            "gmail_unavailable" => Provider(
                "Gmail did not answer. Check the current state in Gmail before trying again.",
                "unavailable"
            ),
            "interaction_not_found" => new(NotFound, "Interaction not found.", api.Details),
            _ => api.Status switch
            {
                409 => new(conflict, "The record changed. Refresh before retrying.", api.Details),
                404 => new(NotFound, "Record not found.", api.Details),
                400 or 422 => Invalid(
                    api,
                    "The request was rejected. Check the tool arguments and permissions."
                ),
                _ when IsProvider(api.Message) => Provider(DefaultMessage, Reason(api)),
                _ => new(InternalError, DefaultMessage, api.Details),
            },
        };
    }

    private static ApiErrorBody Invalid(ApiErrorException api, string message) =>
        new(ValidationError, message, api.Details);

    private static bool IsProvider(string code) =>
        code.StartsWith("google_", StringComparison.Ordinal)
        || code.StartsWith("gmail_", StringComparison.Ordinal)
        || code.StartsWith("openai_", StringComparison.Ordinal)
        || code.StartsWith("chatgpt_", StringComparison.Ordinal);

    private static string ProviderOf(string code) =>
        code.StartsWith("gmail_", StringComparison.Ordinal) ? "gmail"
        : code.StartsWith("google_tasks", StringComparison.Ordinal)
        || code.StartsWith("google_task_", StringComparison.Ordinal)
            ? "google_tasks"
        : code.StartsWith("google_calendar", StringComparison.Ordinal) ? "google_calendar"
        : code.StartsWith("google_", StringComparison.Ordinal) ? "google"
        : "openai";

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
