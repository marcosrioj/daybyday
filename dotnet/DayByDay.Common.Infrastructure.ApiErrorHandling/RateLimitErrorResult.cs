namespace DayByDay.Common.Infrastructure.ApiErrorHandling;

// The 429 body. ErrorCode, MessageError and Data match every other API error so existing clients keep working.
// Code, RetryAfterSeconds, Limit and Window are the structured contract for automated clients.
public sealed record RateLimitErrorResult(
    string ErrorCode,
    string MessageError,
    ApiErrorData Data,
    string Code,
    int RetryAfterSeconds,
    int Limit,
    string Window
);
