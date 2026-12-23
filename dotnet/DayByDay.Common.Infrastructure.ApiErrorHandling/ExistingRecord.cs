namespace DayByDay.Common.Infrastructure.ApiErrorHandling;

// A create answers only an ID, so the fact that its record was already there travels beside the answer: MCP reads the
// request's item and the browser reads the response header.
public static class ExistingRecord
{
    public const string Key = "dayByDay.existing";
    public const string Header = "DayByDay-Existing";
}
