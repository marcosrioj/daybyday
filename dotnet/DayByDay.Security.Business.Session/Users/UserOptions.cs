using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.Users;

// Any Google account with a verified email may create a member unless DAY_SIGNUP is 0. Open sign-up is bounded:
// DAY_MAX_MEMBERS caps the members the installation holds and DAY_SIGNUPS_PER_HOUR caps how many accounts may be
// created in any hour. 0 removes either limit. A member who is already in is never affected by them. The owner changes
// the three in Admin, they are read every time, and a test can set a value directly.
public sealed class UserOptions(IVariables? variables = null)
{
    public const int DefaultMaxMembers = 25;
    public const int DefaultSignupsPerHour = 10;

    private readonly IVariables source = variables ?? EnvironmentVariables.Default;
    private bool? signupOpen;
    private int? maxMembers;
    private int? signupsPerHour;

    public bool SignupOpen
    {
        get => signupOpen ?? source.Flag(Variables.Signup);
        init => signupOpen = value;
    }

    public int MaxMembers
    {
        get => maxMembers ?? source.Count(Variables.MaxMembers);
        init => maxMembers = value;
    }

    public int SignupsPerHour
    {
        get => signupsPerHour ?? source.Count(Variables.SignupsPerHour);
        init => signupsPerHour = value;
    }

    public static UserOptions FromEnvironment() => new();

    public static UserOptions From(Func<string, string?> read) => new(new EnvironmentVariables(read));
}
