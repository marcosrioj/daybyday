namespace DayByDay.Security.Business.Session.Users.Abstractions;

public sealed record UserProfile(string Email, string Role);

// Who may use the app now, and as what. Every request to an administrative route asks this.
public interface IUserDirectory
{
    // An active user, or null.
    Task<UserProfile?> Find(Guid userId, CancellationToken ct);
}
