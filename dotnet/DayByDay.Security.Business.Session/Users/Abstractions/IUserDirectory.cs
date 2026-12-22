namespace DayByDay.Security.Business.Session.Users.Abstractions;

public sealed record UserProfile(string Email, string Role);

// Who may sign in, and as what.
public interface IUserDirectory
{
    // An active user, or null.
    Task<UserProfile?> Find(Guid userId, CancellationToken ct);

    // Records a sign-in with a verified account and returns the user ID. An account seen for the first time creates a
    // user. Throws access_denied for a disabled user, for a newcomer while sign-up is closed and for an email that
    // belongs to someone else.
    Task<Guid> SignIn(string provider, string subject, string email, CancellationToken ct);
}
