namespace DayByDay.Security.Business.Session.Users;

// Any Google account with a verified email may create a member unless DAY_SIGNUP=0. Open sign-up is bounded:
// DAY_MAX_MEMBERS caps the members the installation holds and DAY_SIGNUPS_PER_HOUR caps how many accounts may be
// created in any hour. 0 removes either limit. A member who is already in is never affected by them.
public sealed class UserOptions
{
    public const int DefaultMaxMembers = 25;
    public const int DefaultSignupsPerHour = 10;

    public bool SignupOpen { get; init; }

    public int MaxMembers { get; init; } = DefaultMaxMembers;

    public int SignupsPerHour { get; init; } = DefaultSignupsPerHour;

    public static UserOptions FromEnvironment() => From(Environment.GetEnvironmentVariable);

    public static UserOptions From(Func<string, string?> read) =>
        new()
        {
            SignupOpen = read("DAY_SIGNUP") is not ("0" or "false" or "False"),
            MaxMembers = Count(read("DAY_MAX_MEMBERS"), DefaultMaxMembers),
            SignupsPerHour = Count(read("DAY_SIGNUPS_PER_HOUR"), DefaultSignupsPerHour),
        };

    // A missing, malformed or negative value keeps the default, so a typo never removes a limit.
    private static int Count(string? text, int fallback) =>
        int.TryParse(text, out var value) && value is >= 0 and <= 100_000 ? value : fallback;
}
