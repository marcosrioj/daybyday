namespace DayByDay.Security.Business.Session.Users.Abstractions;

// Who may sign in. The sign-in flow asks it once Google has verified the person.
public interface IUserDirectory
{
    // True when new Google accounts may create a member (DAY_SIGNUP=1).
    bool SignupOpen { get; }

    // True when this Google subject is the one the user signed in with.
    Task<bool> OwnsSubject(Guid userId, string subject, CancellationToken ct);

    // Records a sign-in and returns the user ID. Throws access_denied for a disabled user, or for an
    // unknown member while sign-up is closed. The owner row is created on first sign-in.
    Task<Guid> SignIn(string subject, string email, bool owner, CancellationToken ct);
}
