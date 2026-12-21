namespace DayByDay.Security.Common.Domain;

public static class UserRoles
{
    public const string Owner = "owner";
    public const string Member = "member";

    public static bool IsOwner(Guid userId) => userId == OwnerUser.OwnerId;
}
