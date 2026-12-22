using Microsoft.AspNetCore.Http;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// The channel of a write, taken from the request and never from the payload. A machine client carries an
// Authorization header. A browser session does not. Work outside a request (an import) is system.
public static class WriteSource
{
    public const string ItemKey = "dayByDay.source";
    public const string Mail = "mail";

    public static string Of(IHttpContextAccessor http)
    {
        var context = http.HttpContext;
        if (context == null)
        {
            return "system";
        }
        if (context.Items[ItemKey] is string named && named.Length is > 0 and <= 8)
        {
            return named;
        }
        return context.Request.Headers.ContainsKey("Authorization") ? "mcp" : "web";
    }
}
