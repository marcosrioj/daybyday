namespace DayByDay.Common.Infrastructure.ApiErrorHandling;

// An API error plus the stable code, readable message and details that automated clients branch on.
// ErrorCode, MessageError and Data match ApiErrorResult so existing clients keep working.
public sealed record StructuredErrorResult(
    string ErrorCode,
    string MessageError,
    ApiErrorData Data,
    string Code,
    string Message,
    IReadOnlyDictionary<string, object?>? Details = null
);
