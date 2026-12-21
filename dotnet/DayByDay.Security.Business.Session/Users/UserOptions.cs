namespace DayByDay.Security.Business.Session.Users;

// Any Google account with a verified email may create a member. DAY_SIGNUP=0 closes sign-up.
public sealed class UserOptions
{
    public bool SignupOpen { get; init; }

    public static UserOptions FromEnvironment() =>
        new()
        {
            SignupOpen = Environment.GetEnvironmentVariable("DAY_SIGNUP") is not ("0" or "false" or "False"),
        };
}
