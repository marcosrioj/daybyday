using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.Users;

// Whoever signs in with a verified email gets an account unless ENV_SIGNUP is 0. ENV_MAX_USERS caps the accounts the
// installation holds and ENV_SIGNUPS_PER_HOUR caps how many may be created in any hour. Both are off (0) by default. A
// user who is already in is never affected by them. An admin changes the three, they are read every time, and a test can
// set a value directly.
public sealed class UserOptions(IVariables? variables = null)
{
    private readonly IVariables source = variables ?? EnvironmentVariables.Default;
    private readonly bool? signupOpen;
    private readonly int? maxUsers;
    private readonly int? signupsPerHour;

    public bool SignupOpen
    {
        get => signupOpen ?? source.Flag(Variables.Signup);
        init => signupOpen = value;
    }

    public int MaxUsers
    {
        get => maxUsers ?? source.Count(Variables.MaxUsers);
        init => maxUsers = value;
    }

    public int SignupsPerHour
    {
        get => signupsPerHour ?? source.Count(Variables.SignupsPerHour);
        init => signupsPerHour = value;
    }

    public static UserOptions From(Func<string, string?> read) => new(new EnvironmentVariables(read));
}
