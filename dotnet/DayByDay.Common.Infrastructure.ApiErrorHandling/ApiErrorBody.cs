namespace DayByDay.Common.Infrastructure.ApiErrorHandling;

// The structured error that automated clients branch on. Code is stable. Message is for people.
public sealed record ApiErrorBody(
    string Code,
    string Message,
    IReadOnlyDictionary<string, object?>? Details = null
);
