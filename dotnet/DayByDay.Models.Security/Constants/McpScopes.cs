namespace DayByDay.Models.Security.Constants;

public static class McpScopes
{
    public const string ActivityRead = "activity:read";
    public const string ActivityWrite = "activity:write";
    public const string PlanningRead = "planning:read";
    public const string PlanningWrite = "planning:write";

    // The memory: questions, answers and tags.
    public const string MemoryRead = "memory:read";
    public const string MemoryWrite = "memory:write";

    // Messages have permissions of their own for each channel, so that one channel never opens another one. Read covers the
    // history here and the mailbox, write drafts and the order of a mailbox, and send what other people get and what is
    // thrown away.
    public const string Reprocess = "messages:reprocess";
    public const string EmailRead = "messages:email:read";
    public const string EmailWrite = "messages:email:write";
    public const string EmailSend = "messages:email:send";
    public const string SmsRead = "messages:sms:read";
    public const string SmsWrite = "messages:sms:write";
    public const string SmsSend = "messages:sms:send";

    public static string Messages(string channel, string right) => $"messages:{channel}:{right}";

    public static bool IsValid(string[]? scopes) =>
        scopes is { Length: > 0 and <= 13 }
        && scopes.All(scope =>
            scope
                is ActivityRead
                    or ActivityWrite
                    or PlanningRead
                    or PlanningWrite
                    or MemoryRead
                    or MemoryWrite
                    or Reprocess
                    or EmailRead
                    or EmailWrite
                    or EmailSend
                    or SmsRead
                    or SmsWrite
                    or SmsSend
        )
        && scopes.Distinct(StringComparer.Ordinal).Count() == scopes.Length;
}
