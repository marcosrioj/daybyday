using System.Security.Claims;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Security.Business.Session.Users;

// The user a request acts for, read from the browser session or the assistant's connection. Background work names its
// user through ActingUser. Anything else has no user and is refused.
public sealed class RequestUser(IHttpContextAccessor http, ActingUser acting) : ICurrentUser
{
    public const string Claim = "uid";
    public const string AgentClaim = "agent";
    public const string ScopeClaim = "scope";

    public Guid UserId => acting.Id ?? Of(http.HttpContext?.User) ?? throw ApiErrorException.Denied;

    public string? Agent => acting.Id == null ? http.HttpContext?.User.FindFirstValue(AgentClaim) : null;

    public string? Source => acting.Id == null ? null : acting.Source;

    public bool Allows(string scope) => Agent == null || http.HttpContext!.User.HasClaim(ScopeClaim, scope);

    // The user a signed-in principal names, or null.
    public static Guid? Of(ClaimsPrincipal? principal) =>
        principal?.Identity?.IsAuthenticated == true
        && Guid.TryParse(principal.FindFirstValue(Claim), out var id)
        && id != Guid.Empty
            ? id
            : null;
}
