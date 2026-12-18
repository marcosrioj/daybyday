namespace DayByDay.Common.Infrastructure.ApiErrorHandling;

public sealed record ApiErrorResult(string ErrorCode, string MessageError, ApiErrorData Data)
{
    public static ApiErrorResult Create(string code, Guid correlation) => new(code, code, new(correlation));
}
