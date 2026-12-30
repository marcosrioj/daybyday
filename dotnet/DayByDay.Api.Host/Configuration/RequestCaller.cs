using DayByDay.Api.Host.Middleware;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using DayByDay.Models.Security.Constants;

namespace DayByDay.Api.Host.Configuration;

// What the present request says about the person who makes it. Work outside a request has neither.
internal sealed class RequestCaller(IHttpContextAccessor http, BrowserSessions sessions) : ISmsCaller
{
    public string? Address =>
        http.HttpContext is { } context ? ClientLimitsMiddleware.Address(context) : null;

    // A session has a fixed length from the sign-in on, so its end says when that was.
    public DateTimeOffset? SignedInUtc =>
        http.HttpContext?.Request is { } request
        && sessions.Lookup(request.Host.Value ?? "", request.Cookies[SessionCookies.Session]) is { } session
            ? session.Expiry - BrowserSessions.Lifetime
            : null;
}
