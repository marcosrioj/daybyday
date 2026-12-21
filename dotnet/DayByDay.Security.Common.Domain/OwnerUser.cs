namespace DayByDay.Security.Common.Domain;

// The installation's single owner until a request can resolve another user.
public sealed class OwnerUser : ICurrentUser
{
    public static readonly Guid OwnerId = new("00000000-0000-4000-8000-0000000d4b01");

    public Guid UserId => OwnerId;
}
