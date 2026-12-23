namespace DayByDay.Security.Business.Session.OAuth;

// The names under which the audit keeps a question about the central memory and its answers. The channel says where an
// answer came from, because a program can fill in a form and only a person can use the browser session.
internal static class CentralMemory
{
    public const string Asked = "memory_asked";

    public const string ByApproval = "approval";
    public const string BySettings = "settings";
    public const string ByForm = "form";
    public const string ByChat = "chat";

    public static string Answered(bool confirmed) => confirmed ? "memory_confirmed" : "memory_declined";
}
