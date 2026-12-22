namespace DayByDay.Security.Common.Domain;

// Every user has the same features. An admin also manages the installation. A new account is a user, an admin can make
// another one an admin, and the first admin is set in the database (see docs/setup.md).
public static class UserRoles
{
    public const string Admin = "admin";
    public const string User = "user";

    public static bool Valid(string? role) => role is Admin or User;
}
