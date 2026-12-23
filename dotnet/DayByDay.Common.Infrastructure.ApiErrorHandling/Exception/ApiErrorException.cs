namespace DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

public sealed class ApiErrorException(string code, int status = 422) : System.Exception(code)
{
    public int Status => status;

    // Bounded, non-sensitive values such as a field name or a limit. The MCP adapter returns them to the caller.
    public IReadOnlyDictionary<string, object?>? Details { get; init; }

    // A value that broke a rule. Name the field and state the rule, and never repeat what the caller sent.
    public static ApiErrorException Rejected(string code, string field, string reason) =>
        new(code)
        {
            Details = new Dictionary<string, object?> { ["field"] = field, ["reason"] = reason },
        };

    // An MCP connection without the permission that the call needs. The user can grant it by connecting again.
    public static ApiErrorException MissingScope(string scope) =>
        new("insufficient_scope", 403)
        {
            Details = new Dictionary<string, object?> { ["requiredScope"] = scope },
        };

    public static ApiErrorException Denied => new("access_denied", 401);
    public static ApiErrorException Conflict => new("revision_conflict", 409);
}
