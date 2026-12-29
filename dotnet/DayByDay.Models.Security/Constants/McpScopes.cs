namespace DayByDay.Models.Security.Constants;

public static class McpScopes
{
    public const string ActivityRead = "activity:read";
    public const string ActivityWrite = "activity:write";
    public const string PlanningRead = "planning:read";
    public const string PlanningWrite = "planning:write";
    public const string KnowledgeRead = "knowledge:read";
    public const string KnowledgeWrite = "knowledge:write";
    public const string MailRead = "mail:read";
    public const string MailSend = "mail:send";
    public const string MailWrite = "mail:write";
    public const string SmsRead = "sms:read";
    public const string SmsWrite = "sms:write";
    public const string SmsSend = "sms:send";

    public static bool IsValid(string[]? scopes) =>
        scopes is { Length: > 0 and <= 12 }
        && scopes.All(scope =>
            scope
                is ActivityRead
                    or ActivityWrite
                    or PlanningRead
                    or PlanningWrite
                    or KnowledgeRead
                    or KnowledgeWrite
                    or MailRead
                    or MailSend
                    or MailWrite
                    or SmsRead
                    or SmsWrite
                    or SmsSend
        )
        && scopes.Distinct(StringComparer.Ordinal).Count() == scopes.Length;
}
