namespace DayByDay.Models.Security.Constants;

public static class McpScopes
{
    public const string ActivityRead = "activity:read";
    public const string ActivityWrite = "activity:write";
    public const string PlanningRead = "planning:read";
    public const string PlanningWrite = "planning:write";
    public const string AutomationRead = "automation:read";
    public const string AutomationWrite = "automation:write";
    public const string KnowledgeRead = "knowledge:read";
    public const string KnowledgeWrite = "knowledge:write";

    public static bool IsValid(string[]? scopes) =>
        scopes is { Length: > 0 and <= 8 }
        && scopes.All(scope =>
            scope
                is ActivityRead
                    or ActivityWrite
                    or PlanningRead
                    or PlanningWrite
                    or AutomationRead
                    or AutomationWrite
                    or KnowledgeRead
                    or KnowledgeWrite
        )
        && scopes.Distinct(StringComparer.Ordinal).Count() == scopes.Length;
}
