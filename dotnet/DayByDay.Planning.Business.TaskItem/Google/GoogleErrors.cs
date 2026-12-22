using System.Net;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Planning.Business.TaskItem.Google;

// Google failures in the codes every provider shares. The details name the provider, and never its reply.
internal static class GoogleErrors
{
    private static readonly Dictionary<string, object?> Provider = new()
    {
        ["provider"] = GooglePlanningProvider.ProviderId,
    };

    public static ApiErrorException Disconnected() => Of("provider_disconnected");

    public static ApiErrorException Reconnect() => Of("provider_reconnect", 503);

    public static ApiErrorException Limit() => Of("provider_limit");

    public static ApiErrorException Unavailable() => Of("provider_unavailable", 502);

    // What Google Tasks and Calendar answer in the same way. The caller names its own invalid and missing codes.
    public static ApiErrorException From(HttpStatusCode status, string invalid, string missing) =>
        status switch
        {
            HttpStatusCode.Unauthorized => Reconnect(),
            HttpStatusCode.Forbidden => Of("provider_denied"),
            HttpStatusCode.TooManyRequests => Of("provider_busy", 503),
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => new(invalid),
            HttpStatusCode.NotFound or HttpStatusCode.Gone => new(missing, 404),
            HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict => ApiErrorException.Conflict,
            _ => Unavailable(),
        };

    private static ApiErrorException Of(string code, int status = 422) =>
        new(code, status) { Details = Provider };
}
