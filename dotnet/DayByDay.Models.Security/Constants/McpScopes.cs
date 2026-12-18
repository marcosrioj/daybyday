namespace DayByDay.Models.Security.Constants;

public static class McpScopes
{
    public const string TodayRead = "today:read";
    public const string PlanningRead = "planning:read";
    public const string PlanningWrite = "planning:write";
    public const string AutomationRead = "automation:read";
    public const string AutomationWrite = "automation:write";

    public static bool IsValid(string[]? scopes) =>
        scopes is { Length: > 0 and <= 5 }
        && scopes.All(scope =>
            scope is TodayRead or PlanningRead or PlanningWrite or AutomationRead or AutomationWrite
        )
        && scopes.Distinct(StringComparer.Ordinal).Count() == scopes.Length;
}
