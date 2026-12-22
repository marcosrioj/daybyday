using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.OAuth;

internal static class OAuthAddress
{
    // Whether the user may answer a request made for this resource: the user the address names, or for the owner's
    // legacy address the owner.
    public static bool Belongs(OAuthOptions options, string? resource, Guid user) =>
        options.TryAddress(resource, out var named) && (named ?? OwnerUser.OwnerId) == user;
}
